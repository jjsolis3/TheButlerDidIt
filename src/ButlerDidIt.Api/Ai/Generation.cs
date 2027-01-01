using System.Security.Claims;
using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Content;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Hubs;
using ButlerDidIt.Api.Scale;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Ai;

public sealed record GenerateRequest(string ThemeSlug, int Players, ContentRating ContentRating, MysteryLength Length, string? Twist);

public sealed record GenerationJobView(
    Guid Id, string ThemeSlug, GenerationStatus Status, string Progress, string? ScenarioId, string? Error,
    IReadOnlyList<string> Warnings, DateTimeOffset CreatedAt);

public static class GenerationEndpoints
{
    public static void MapGenerationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/generation").RequireAuthorization(AuthPolicies.Host);

        group.MapPost("/", async (GenerateRequest req, ClaimsPrincipal user, AppDbContext db, AiGateway ai, TimeProvider clock, CancellationToken ct) =>
        {
            if (!await ai.IsConfiguredAsync(AiRole.Storyteller, ct))
                return Results.Problem("No Storyteller AI is set up yet. An admin can configure one under Admin → AI.", statusCode: 400);
            if (req.Players is < 3 or > 8) return Results.Problem("Choose 3 to 8 players.", statusCode: 400);
            if (req.Twist is { Length: > 300 }) return Results.Problem("Keep the twist under 300 characters.", statusCode: 400);
            if (!await db.Themes.AnyAsync(t => t.Slug == req.ThemeSlug, ct)) return Results.Problem("Unknown theme.", statusCode: 400);

            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            // One job at a time per host keeps costs predictable.
            if (await db.GenerationJobs.AnyAsync(j => j.HostUserId == userId && (j.Status == GenerationStatus.Queued || j.Status == GenerationStatus.Running), ct))
                return Results.Problem("You already have a mystery being written. Please wait for it to finish.", statusCode: 409);

            var now = clock.GetUtcNow();
            var job = new GenerationJobEntity
            {
                Id = Guid.NewGuid(), HostUserId = userId, ThemeSlug = req.ThemeSlug, Request = GameJson.Serialize(req),
                Status = GenerationStatus.Queued, Progress = "Waiting to start…", CreatedAt = now, UpdatedAt = now,
            };
            db.GenerationJobs.Add(job);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ToView(job));
        }).AddEndpointFilter(ButlerDidIt.Api.Endpoints.AuthEndpoints.RequireConfirmedHost)
          .AddEndpointFilter(ButlerDidIt.Api.Plans.Access.RequireGame(GameKind.Mystery));

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var job = await db.GenerationJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == id && j.HostUserId == userId, ct);
            return job is null ? Results.NotFound() : Results.Ok(ToView(job));
        });
    }

    public static GenerationJobView ToView(GenerationJobEntity j) => new(
        j.Id, j.ThemeSlug, j.Status, j.Progress, j.ScenarioId, j.Error, GameJson.Deserialize<List<string>>(j.Warnings), j.CreatedAt);
}

/// <summary>
/// Writes queued mysteries in the background. Generation can take a minute or
/// more, far longer than a web request should stay open, so the page follows the
/// job instead: each change sends a "jobs" signal (see <see cref="JobEvents"/>).
/// </summary>
public sealed class GenerationWorker(IServiceScopeFactory scopes, TimeProvider clock, JobEvents events, ClusterLock cluster, ILogger<GenerationWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await MarkInterruptedJobsAsync(stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunNextAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogError(ex, "Generation worker loop failed");
            }
        }
    }

    /// <summary>
    /// A job left "Running" when the server stopped will never finish, so fail it with an honest
    /// message. A party that was waiting for a remix starts with a hand-written version instead.
    ///
    /// With several servers, a "Running" job may belong to another server that is busy with it,
    /// so only jobs with no progress for <see cref="ScaleDefaults.StaleJobAfter"/> count as interrupted.
    /// </summary>
    private async Task MarkInterruptedJobsAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var interrupted = db.GenerationJobs.Where(j => j.Status == GenerationStatus.Running);
        if (cluster.Enabled)
        {
            var staleBefore = clock.GetUtcNow() - ScaleDefaults.StaleJobAfter;
            interrupted = interrupted.Where(j => j.UpdatedAt < staleBefore);
        }
        var waiting = await interrupted.Where(j => j.PartyId != null).Select(j => j.PartyId!.Value).ToListAsync(ct);
        await interrupted
            .ExecuteUpdateAsync(u => u
                .SetProperty(j => j.Status, GenerationStatus.Failed)
                .SetProperty(j => j.Error, "The server restarted while this was being written. Please try again."), ct);
        foreach (var partyId in waiting) await StartWithoutRemixAsync(partyId, ct);
    }

    private async Task StartWithoutRemixAsync(Guid partyId, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<PartyDealer>().StartWithoutTailoringAsync(partyId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The party may have been deleted meanwhile; nothing else to do.
            log.LogWarning(ex, "Could not start party {PartyId} after its remix ended", partyId);
        }
    }

    public async Task RunNextAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var job = await db.GenerationJobs.OrderBy(j => j.CreatedAt).FirstOrDefaultAsync(j => j.Status == GenerationStatus.Queued, ct);
        if (job is null) return;

        // Claim the job atomically so two workers (or a test and the background loop) never both run it.
        var claimed = await db.GenerationJobs.Where(j => j.Id == job.Id && j.Status == GenerationStatus.Queued)
            .ExecuteUpdateAsync(u => u.SetProperty(j => j.Status, GenerationStatus.Running), ct);
        if (claimed == 0) return;
        await db.Entry(job).ReloadAsync(ct);

        job.Status = GenerationStatus.Running;
        job.Progress = "Starting…";
        job.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await events.ChangedAsync(job.HostUserId);

        if (job.Kind == GenerationKind.Remix)
        {
            await RunRemixAsync(scope.ServiceProvider, db, job, ct);
            return;
        }
        if (job.Kind == GenerationKind.EscapeRoom)
        {
            await RunEscapeRoomAsync(scope.ServiceProvider, db, job, ct);
            return;
        }
        if (job.Kind == GenerationKind.ParlorDeck)
        {
            await RunParlorDeckAsync(scope.ServiceProvider, db, job, ct);
            return;
        }

        try
        {
            var req = GameJson.Deserialize<GenerateRequest>(job.Request);
            var themeRow = await db.Themes.AsNoTracking().FirstAsync(t => t.Slug == job.ThemeSlug, ct);
            var theme = GameJson.Deserialize<ThemeDefinition>(themeRow.Document);
            var generator = scope.ServiceProvider.GetRequiredService<MysteryGenerator>();
            var progress = new JobProgress(scopes, job, clock, events);

            var result = await generator.GenerateAsync(
                new GenerationRequest(theme, req.Players, req.ContentRating, req.Length, req.Twist),
                new AiCallContext(job.HostUserId, JobId: job.Id), progress, ct);

            var s = result.Scenario;
            db.Scenarios.Add(new ScenarioEntity
            {
                Id = s.Id, ThemeSlug = s.ThemeSlug, Title = s.Title, MinPlayers = s.MinPlayers, MaxPlayers = s.MaxPlayers,
                ContentRating = s.ContentRating, Source = ScenarioSource.AiGenerated, OwnerUserId = job.HostUserId,
                Document = GameJson.Serialize(s), UpdatedAt = clock.GetUtcNow(),
            });
            job.Status = GenerationStatus.Succeeded;
            job.ScenarioId = s.Id;
            job.Progress = $"\"{s.Title}\" is ready.";
            job.Warnings = GameJson.Serialize(result.Warnings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Generation job {JobId} failed", job.Id);
            job.Status = GenerationStatus.Failed;
            job.Error = ex is AiException ? ex.Message : "Something went wrong while writing the mystery. Please try again.";
        }

        job.UpdatedAt = clock.GetUtcNow();
        if (job.Status == GenerationStatus.Failed)
        {
            // Don't save a half-built scenario row alongside a failed job.
            foreach (var added in db.ChangeTracker.Entries<ScenarioEntity>().Where(e => e.State == EntityState.Added).ToList())
                added.State = EntityState.Detached;
        }
        // EF only writes the columns we changed, so progress updates made meanwhile
        // (via ExecuteUpdate) don't conflict; the final message simply replaces them.
        await db.SaveChangesAsync(ct);
        await events.ChangedAsync(job.HostUserId);
    }

    /// <summary>
    /// Writes a version of a story in which a guest's character is the killer, saves it as one of
    /// the host's versions of that story, and starts the waiting party with it. If anything fails,
    /// the party starts with a hand-written version instead, so it is never left waiting.
    /// </summary>
    private async Task RunRemixAsync(IServiceProvider sp, AppDbContext db, GenerationJobEntity job, CancellationToken ct)
    {
        string? versionId = null;
        try
        {
            var catalog = sp.GetRequiredService<ContentCatalog>();
            var original = await catalog.GetBaseScenarioAsync(db, job.SourceScenarioId!, ct);
            var variant = "ai" + Guid.NewGuid().ToString("N")[..6];
            var result = await sp.GetRequiredService<VersionRemixer>().RemixAsync(original, job.TargetCharacterId!, variant,
                new AiCallContext(job.HostUserId, job.PartyId, JobId: job.Id), new JobProgress(scopes, job, clock, events), ct);

            var s = result.Scenario;
            db.Scenarios.Add(new ScenarioEntity
            {
                Id = s.Id, ThemeSlug = s.ThemeSlug, Title = s.Title, MinPlayers = s.MinPlayers, MaxPlayers = s.MaxPlayers,
                ContentRating = s.ContentRating, Source = ScenarioSource.AiGenerated, OwnerUserId = job.HostUserId,
                VariantOf = original.Id, Document = GameJson.Serialize(s), UpdatedAt = clock.GetUtcNow(),
            });
            job.Status = GenerationStatus.Succeeded;
            job.ScenarioId = s.Id;
            job.Progress = "Tonight's version is ready.";
            job.Warnings = GameJson.Serialize(result.Warnings);
            versionId = s.Id;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Remix job {JobId} failed", job.Id);
            job.Status = GenerationStatus.Failed;
            job.Error = ex is AiException ? ex.Message : "Something went wrong while rewriting the mystery.";
            foreach (var added in db.ChangeTracker.Entries<ScenarioEntity>().Where(e => e.State == EntityState.Added).ToList())
                added.State = EntityState.Detached;
        }
        job.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await events.ChangedAsync(job.HostUserId);

        if (job.PartyId is not { } partyId) return;
        if (versionId is null)
        {
            await StartWithoutRemixAsync(partyId, ct);
            return;
        }
        try
        {
            await sp.GetRequiredService<PartyDealer>().StartTailoredAsync(partyId, versionId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not start party {PartyId} with its remix", partyId);
            await StartWithoutRemixAsync(partyId, ct);
        }
    }

    /// <summary>Writes an escape room from the host's theme and puts it on their shelf. Nothing is saved unless it passed the validator.</summary>
    private async Task RunEscapeRoomAsync(IServiceProvider sp, AppDbContext db, GenerationJobEntity job, CancellationToken ct)
    {
        try
        {
            var req = GameJson.Deserialize<EscapeRoomRequest>(job.Request);
            var result = await sp.GetRequiredService<EscapeRoomGenerator>().GenerateAsync(req,
                new AiCallContext(job.HostUserId, JobId: job.Id), new JobProgress(scopes, job, clock, events), ct);

            var room = result.Room;
            var now = clock.GetUtcNow();
            db.EscapeRooms.Add(new EscapeRoomEntity
            {
                Id = room.Id, OwnerUserId = job.HostUserId, Title = room.Title, ContentRating = room.ContentRating,
                Document = GameJson.Serialize(room), CreatedAt = now, UpdatedAt = now,
            });
            job.Status = GenerationStatus.Succeeded;
            job.ScenarioId = room.Id;
            job.Progress = $"\"{room.Title}\" is ready.";
            job.Warnings = GameJson.Serialize(result.Warnings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Escape-room job {JobId} failed", job.Id);
            job.Status = GenerationStatus.Failed;
            job.Error = ex is AiException ? ex.Message : "Something went wrong while building the escape room. Please try again.";
            foreach (var added in db.ChangeTracker.Entries<EscapeRoomEntity>().Where(e => e.State == EntityState.Added).ToList())
                added.State = EntityState.Detached;
        }
        job.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await events.ChangedAsync(job.HostUserId);
    }

    /// <summary>Writes a host's own parlor deck (#164) and puts it on their shelf.</summary>
    private async Task RunParlorDeckAsync(IServiceProvider sp, AppDbContext db, GenerationJobEntity job, CancellationToken ct)
    {
        ParlorDeckEntity? row = null;
        try
        {
            var (deck, warnings) = await sp.GetRequiredService<ParlorDeckWriter>().WriteAsync(GameJson.Deserialize<ParlorDeckRequest>(job.Request),
                new AiCallContext(job.HostUserId, JobId: job.Id), new JobProgress(scopes, job, clock, events), ct);
            row = ButlerDidIt.Api.Parlor.ParlorDecksOfHosts.NewRow(job.HostUserId, deck, clock.GetUtcNow());
            job.Status = GenerationStatus.Succeeded;
            job.ScenarioId = row.Id.ToString();
            job.Progress = $"\"{deck.Title}\" is ready.";
            job.Warnings = GameJson.Serialize(warnings);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Parlor-deck job {JobId} failed", job.Id);
            job.Status = GenerationStatus.Failed;
            job.Error = ex is AiException ? ex.Message : "Something went wrong while writing the deck. Please try again.";
        }
        // Added only here, so a failed job can't leave a deck behind, and both are saved together.
        if (row is not null) db.ParlorDecks.Add(row);
        job.UpdatedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(ct);
        await events.ChangedAsync(job.HostUserId);
    }

    private sealed class JobProgress(IServiceScopeFactory scopes, GenerationJobEntity job, TimeProvider clock, JobEvents events) : IProgress<string>
    {
        private readonly Guid _jobId = job.Id;
        private readonly string _hostUserId = job.HostUserId;

        public void Report(string value)
        {
            // Fire-and-forget: progress text is cosmetic and must never slow down generation.
            _ = Task.Run(async () =>
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.GenerationJobs.Where(j => j.Id == _jobId && j.Status == GenerationStatus.Running)
                    .ExecuteUpdateAsync(u => u.SetProperty(j => j.Progress, value).SetProperty(j => j.UpdatedAt, clock.GetUtcNow()));
                await events.ChangedAsync(_hostUserId);
            });
        }
    }
}
