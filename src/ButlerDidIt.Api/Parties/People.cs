using System.Collections.Concurrent;
using System.Security.Claims;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Hubs;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Parties;

/// <summary>
/// Which seats have a phone on the line with this server (#188). In memory, because a connection only exists in the
/// process that holds it. What the host sees comes from the database (<see cref="Seat.AwaySince"/>,
/// <see cref="Seat.LastSeenAt"/>), which <see cref="People"/> keeps up to date from every server.
/// </summary>
public sealed class SeatPresence
{
    private sealed record Line(Guid SeatId, Guid PartyId, string TokenHash, HubCallerContext Context);

    private readonly ConcurrentDictionary<string, Line> _lines = new();

    public void Here(HubCallerContext context, Guid seatId, Guid partyId) =>
        _lines[context.ConnectionId] = new(seatId, partyId, context.User?.FindFirstValue(SeatTokens.TokenHashClaim) ?? "", context);

    /// <summary>A connection closed. Returns whose it was, or null when that seat has another one open here (a reload, or a second tab).</summary>
    public (Guid SeatId, Guid PartyId)? Gone(string connectionId) =>
        _lines.TryRemove(connectionId, out var line) && !_lines.Values.Any(x => x.SeatId == line.SeatId) ? (line.SeatId, line.PartyId) : null;

    /// <summary>The seats that are connected here.</summary>
    public List<(Guid SeatId, Guid PartyId)> Seats => _lines.Values.Select(x => (x.SeatId, x.PartyId)).Distinct().ToList();

    /// <summary>
    /// Hangs up on phones whose token has stopped working while they were connected: their seat was removed, or is being
    /// played from another phone now. They've been told so already; this is for the ones that didn't listen.
    /// </summary>
    public void HangUpUnless(IReadOnlyDictionary<Guid, string> tokenHashes)
    {
        foreach (var line in _lines.Values.Where(x => tokenHashes.GetValueOrDefault(x.SeatId) != x.TokenHash)) line.Context.Abort();
    }
}

/// <param name="Online">Their phone is connected, or they play on the host's own device.</param>
/// <param name="AwaySeconds">How long ago it dropped out. Not the moment itself: a TV's clock can be minutes off.</param>
/// <param name="WantsBack">Somebody on another phone says this seat is theirs, and is waiting for the host.</param>
public sealed record PersonView(Guid SeatId, string Name, bool IsHost, bool IsLocal, bool Online, int? AwaySeconds, bool WantsBack);

/// <summary>
/// Who's at the party, whose phone has dropped out, and getting back into your own seat (#188): the same for every kind of
/// game. Like <see cref="Audience"/>, its "people" signal carries no data: the host's page fetches the list through its
/// access-checked endpoint.
/// </summary>
public sealed class People(IHubContext<PartyHub> hub, TimeProvider clock, ILogger<People> log)
{
    /// <summary>
    /// A seat nobody has heard from for this long is away, whatever the row says: its server may have stopped without
    /// saying goodbye. Three rounds of <see cref="PresenceWorker"/>.
    /// </summary>
    public static readonly TimeSpan NotHeardFrom = TimeSpan.FromSeconds(45);

    /// <summary>The host never answered. By then whoever asked has put their phone away, or asked again.</summary>
    public static readonly TimeSpan StopsAsking = TimeSpan.FromMinutes(10);

    public bool IsOnline(Seat seat) => seat.IsLocal || seat.AwaySince is null && clock.GetUtcNow() - seat.LastSeenAt < NotHeardFrom;

    public bool IsAsking(Seat seat) => seat.AskedAt is { } at && clock.GetUtcNow() - at < StopsAsking;

    /// <summary>
    /// The seat of somebody with this name, however they spell it: "ana" is Ana. Not one on the host's own device, which has
    /// no phone to lose. With two of the same name, the one whose phone is away is the one that's coming back.
    /// </summary>
    public async Task<Seat?> FindAsync(AppDbContext db, Guid partyId, string? name, CancellationToken ct)
    {
        var key = Season.Key(name ?? "");
        var seats = await db.Seats.AsNoTracking().Where(s => s.PartyId == partyId && !s.IsLocal).OrderBy(s => s.CreatedAt).ToListAsync(ct);
        return seats.Where(s => Season.Key(s.DisplayName) == key).OrderBy(IsOnline).FirstOrDefault();
    }

    public async Task<List<PersonView>> ListAsync(AppDbContext db, Guid partyId, CancellationToken ct) =>
        (await db.Seats.AsNoTracking().Where(s => s.PartyId == partyId).OrderBy(s => s.CreatedAt).ToListAsync(ct))
            .Select(s => new PersonView(s.Id, s.DisplayName, s.IsHost, s.IsLocal, IsOnline(s),
                IsOnline(s) ? null : (int)Math.Max(0, (clock.GetUtcNow() - (s.AwaySince ?? s.LastSeenAt)).TotalSeconds), IsAsking(s))).ToList();

    /// <summary>These phones are connected right now. Hosts hear about the ones that were away.</summary>
    public async Task HereAsync(AppDbContext db, IReadOnlyCollection<(Guid SeatId, Guid PartyId)> seats, CancellationToken ct)
    {
        if (seats.Count == 0) return;
        var (ids, now) = (seats.Select(x => x.SeatId).ToList(), clock.GetUtcNow());
        var back = await db.Seats.Where(s => ids.Contains(s.Id) && (s.AwaySince != null || s.LastSeenAt < now - NotHeardFrom)).Select(s => s.PartyId).Distinct().ToListAsync(ct);
        await db.Seats.Where(s => ids.Contains(s.Id)).ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, now).SetProperty(s => s.AwaySince, (DateTimeOffset?)null), ct);
        foreach (var party in back) await ChangedAsync(party);
    }

    public async Task AwayAsync(AppDbContext db, Guid seatId, Guid partyId)
    {
        var now = clock.GetUtcNow();
        if (await db.Seats.Where(s => s.Id == seatId && s.AwaySince == null).ExecuteUpdateAsync(u => u.SetProperty(s => s.AwaySince, now)) > 0)
            await ChangedAsync(partyId);
    }

    /// <summary>
    /// A new phone for somebody who was already playing. When theirs is away they're straight back in. Whenever it could be
    /// somebody else looking at what isn't theirs, the host has the last word: while the first phone is still connected, or
    /// once a mystery has begun, when a seat has its character's secrets in it.
    /// </summary>
    /// <returns>Whether they're in. Otherwise they wait for the host.</returns>
    public async Task<bool> TakeBackAsync(AppDbContext db, Party party, Seat seat, string tokenHash, bool isHost, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var straightIn = seat.IsHost ? isHost : !IsOnline(seat) && (party.Kind != GameKind.Mystery || party.Status == PartyStatus.Lobby);
        if (straightIn) await HandOverAsync(db, seat.Id, tokenHash, ct);
        else
            await db.Seats.Where(s => s.Id == seat.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.AskedTokenHash, tokenHash).SetProperty(s => s.AskedAt, now), ct);
        await ChangedAsync(party.Id);
        return straightIn;
    }

    /// <summary>The host's answer. Too late, or a second time: nothing happens.</summary>
    public async Task AnswerAsync(AppDbContext db, Guid partyId, Guid seatId, bool yes, CancellationToken ct)
    {
        var asked = await db.Seats.Where(s => s.Id == seatId && s.PartyId == partyId).Select(s => s.AskedTokenHash).FirstOrDefaultAsync(ct);
        if (asked is null) return;
        if (yes) await HandOverAsync(db, seatId, asked, ct);
        else
            await db.Seats.Where(s => s.Id == seatId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.AskedTokenHash, (string?)null).SetProperty(s => s.AskedAt, (DateTimeOffset?)null), ct);
        await ChangedAsync(partyId);
    }

    /// <summary>The seat, with everything in it, belongs to the new token from here on. The old one is worth nothing.</summary>
    private async Task HandOverAsync(AppDbContext db, Guid seatId, string tokenHash, CancellationToken ct)
    {
        await db.Seats.Where(s => s.Id == seatId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.TokenHash, tokenHash)
            .SetProperty(s => s.AskedTokenHash, (string?)null)
            .SetProperty(s => s.AskedAt, (DateTimeOffset?)null), ct);
        // Only the old phone can hear this: the new one doesn't have its answer yet.
        await SendAsync(PartyHub.SeatGroup(seatId), "moved");
    }

    /// <summary>Somebody came, went, or is asking: the host's page gets the list again.</summary>
    public Task ChangedAsync(Guid partyId) => SendAsync(PartyHub.StageGroup(partyId), "people");

    private async Task SendAsync(string group, string message)
    {
        try
        {
            await hub.Clients.Group(group).SendAsync(message);
        }
        catch (Exception ex)
        {
            // The next signal, or the next time the page connects, brings the same list.
            log.LogDebug(ex, "Could not send {Message}", message);
        }
    }
}

/// <summary>
/// Writes down which seats are connected to this server, every fifteen seconds (#188). A phone that drops out is noticed
/// at once (PartyHub.OnDisconnectedAsync); this is what makes it right again after anything else: a server that stopped
/// in the middle of a party, or a phone that has one connection here and another one on the next server.
/// </summary>
public sealed class PresenceWorker(SeatPresence presence, People people, IServiceScopeFactory scopes, ILogger<PresenceWorker> log) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Could not write down who's connected");
            }
        }
    }

    public async Task RunOnceAsync(CancellationToken ct)
    {
        var seats = presence.Seats;
        if (seats.Count == 0) return;
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ids = seats.Select(x => x.SeatId).ToList();
        presence.HangUpUnless(await db.Seats.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.TokenHash, ct));
        await people.HereAsync(db, seats, ct);
    }
}
