using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Scale;
using ButlerDidIt.Api.Media;
using ButlerDidIt.Game.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ButlerDidIt.Api.Parties;

public sealed class RetentionOptions
{
    /// <summary>A lobby or unfinished game with no activity for this long is deleted entirely. 0 = never.</summary>
    public int IdlePartyDays { get; set; } = 14;

    /// <summary>A finished party's seats, notes and selfies are removed this long after its last activity. 0 = never.</summary>
    public int FinishedPartyDays { get; set; } = 30;

    /// <summary>How often the job runs.</summary>
    public double IntervalHours { get; set; } = 6;
}

/// <summary>
/// Cleans up old parties so the database doesn't grow forever and guests' data
/// isn't kept longer than needed:
/// <list type="bullet">
/// <item>Abandoned lobbies and games are deleted, which also frees their join codes.</item>
/// <item>Finished parties lose their seats (so old seat tokens stop working), private
/// notes, costume selfies and the recordings of what an AI narrator said to them, and what guests drew and wrote that isn't on a shared recap. The party row stays so its
/// recap page keeps working.</item>
/// <item>Selfies and recordings that no longer belong to any party are deleted.</item>
/// </list>
/// </summary>
public sealed class RetentionWorker(IServiceScopeFactory scopes, IOptions<RetentionOptions> options, ClusterLock cluster, TimeProvider clock, ILogger<RetentionWorker> log)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(Math.Max(0.01, options.Value.IntervalHours));
        using var timer = new PeriodicTimer(interval);
        do
        {
            try
            {
                var result = await RunOnceAsync(stoppingToken);
                if (result.Total > 0) log.LogInformation("Retention: {Result}", result);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Retention job failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public sealed record Result(int DeletedParties, int PrunedParties, int DeletedPhotos)
    {
        public int Total => DeletedParties + PrunedParties + DeletedPhotos;
    }

    /// <param name="now">Overridable so tests can "fast-forward" time.</param>
    public async Task<Result> RunOnceAsync(CancellationToken ct, DateTimeOffset? now = null)
    {
        // With several servers, one clean-up at a time is enough.
        await using var turn = await cluster.TryAcquireAsync("retention", ct);
        if (turn is null) return new Result(0, 0, 0);

        var at = now ?? clock.GetUtcNow();
        var o = options.Value;
        var deleted = o.IdlePartyDays > 0 ? await DeleteIdlePartiesAsync(at.AddDays(-o.IdlePartyDays), ct) : 0;
        var pruned = o.FinishedPartyDays > 0 ? await PruneFinishedPartiesAsync(at.AddDays(-o.FinishedPartyDays), ct) : 0;
        var photos = await DeleteOrphanMediaAsync(ct);
        // Handled payment webhooks (#101) are kept to spot repeats, which Stripe stops sending after three days.
        // Ninety days leaves the admin plenty to look back on.
        using (var scope = scopes.CreateScope())
        {
            var cutoff = at.AddDays(-90);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.BillingEvents.Where(e => e.ReceivedAt < cutoff).ExecuteDeleteAsync(ct);
            // The admin's alerts (#103), for the same reason.
            await db.Alerts.Where(a => a.RaisedAt < cutoff).ExecuteDeleteAsync(ct);
            // When games began (#147) matters for refunds: a year's subscription and its refund days, with room to spare.
            var startsCutoff = at.AddDays(-400);
            await db.GameStarts.Where(s => s.At < startsCutoff).ExecuteDeleteAsync(ct);
        }
        return new Result(deleted, pruned, photos);
    }

    private async Task<int> DeleteIdlePartiesAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        List<Guid> ids;
        using (var scope = scopes.CreateScope())
        {
            ids = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.AsNoTracking()
                .Where(p => p.Status != PartyStatus.Finished && p.UpdatedAt < cutoff).Select(p => p.Id).ToListAsync(ct);
        }

        foreach (var id in ids)
        {
            using var scope = scopes.CreateScope();
            await DeletePartyAsync(scope.ServiceProvider, id, ct);
        }
        return ids.Count;
    }

    /// <summary>
    /// Deletes a party and everything that belongs to it: seats, watchers, notes, selfies and recordings. Used by this
    /// job for abandoned parties and by the host's "Remove" button for unfinished ones.
    /// </summary>
    public static async Task DeletePartyAsync(IServiceProvider sp, Guid id, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        // Take the party's lock so we never delete it halfway through someone's command.
        await using (await sp.GetRequiredService<PartyLocks>().AcquireAsync(id, ct))
        {
            var seatIds = await db.Seats.Where(s => s.PartyId == id).Select(s => s.Id).ToListAsync(ct);
            var watcherIds = await db.Spectators.Where(s => s.PartyId == id).Select(s => s.Id).ToListAsync(ct);
            await db.PlayerNotes.Where(n => seatIds.Contains(n.SeatId)).ExecuteDeleteAsync(ct);
            await db.Parties.Where(p => p.Id == id).ExecuteDeleteAsync(ct); // seats and watchers go with it (cascade)
            await DeletePartyMediaAsync(sp, id, ct);
            await NotifyRemovedAsync(sp, seatIds);
            await sp.GetRequiredService<Audience>().RemovedAsync(watcherIds);
        }
    }

    private async Task<int> PruneFinishedPartiesAsync(DateTimeOffset cutoff, CancellationToken ct)
    {
        List<Guid> ids;
        using (var scope = scopes.CreateScope())
        {
            ids = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.AsNoTracking()
                .Where(p => p.Status == PartyStatus.Finished && p.PrunedAt == null && p.UpdatedAt < cutoff).Select(p => p.Id).ToListAsync(ct);
        }

        foreach (var id in ids)
        {
            using var scope = scopes.CreateScope();
            var sp = scope.ServiceProvider;
            var db = sp.GetRequiredService<AppDbContext>();
            var runtime = sp.GetRequiredService<PartyRuntime>();

            // Clear the photo URLs through the engine, like any other change to the game,
            // so the saved state never points at deleted files.
            var (party, session) = await runtime.LoadAsync(id, ct);
            foreach (var seatId in session.SeatIds.Where(seat => session.PhotoUrl(seat) is not null))
                await runtime.ExecuteAsync(id, (s, t) => s.SetPlayerPhoto(t, seatId, null), ct: ct);
            // And the drawings and answers a parlor evening kept for its recap (#167).
            await runtime.ExecuteAsync(id, (s, t) => s.Forget(t, party.RecapSlug is not null), ct: ct);

            await using (await sp.GetRequiredService<PartyLocks>().AcquireAsync(id, ct))
            {
                var seatIds = await db.Seats.Where(s => s.PartyId == id).Select(s => s.Id).ToListAsync(ct);
                await db.PlayerNotes.Where(n => seatIds.Contains(n.SeatId)).ExecuteDeleteAsync(ct);
                await db.Seats.Where(s => s.PartyId == id).ExecuteDeleteAsync(ct);
                await db.Parties.Where(p => p.Id == id).ExecuteUpdateAsync(u => u.SetProperty(p => p.PrunedAt, clock.GetUtcNow()), ct);
                await DeletePartyMediaAsync(sp, id, ct);
                await NotifyRemovedAsync(sp, seatIds);
                // Watchers' tokens stop working with the seats' (#112).
                await sp.GetRequiredService<Audience>().RemoveAsync(db, id, null, ct);
            }
        }
        return ids.Count;
    }

    /// <summary>
    /// Selfies and recordings whose party no longer exists (deleted, or a selfie uploaded before they were linked to parties).
    /// </summary>
    private async Task<int> DeleteOrphanMediaAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Give brand-new uploads an hour: the row is saved a moment before the game state points at it.
        var settled = clock.GetUtcNow().AddHours(-1);
        var orphans = await db.MediaAssets.AsNoTracking()
            .Where(a => a.CreatedAt < settled && (a.PartyId == null ? a.Kind == MediaKind.Photo : !db.Parties.Any(p => p.Id == a.PartyId)))
            .Select(a => a.Id).ToListAsync(ct);
        await scope.ServiceProvider.GetRequiredService<MediaService>().DeleteUploadsAsync(orphans, ct);
        return orphans.Count;
    }

    private static async Task DeletePartyMediaAsync(IServiceProvider sp, Guid partyId, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var files = await db.MediaAssets.AsNoTracking().Where(a => a.PartyId == partyId).Select(a => a.Id).ToListAsync(ct);
        await sp.GetRequiredService<MediaService>().DeleteUploadsAsync(files, ct);
    }

    /// <summary>Phones still on the page are told their seat is gone, instead of silently failing.</summary>
    private static async Task NotifyRemovedAsync(IServiceProvider sp, List<Guid> seatIds)
    {
        var parties = sp.GetRequiredService<PartyService>();
        foreach (var seatId in seatIds) await parties.NotifySeatRemovedAsync(seatId);
    }
}
