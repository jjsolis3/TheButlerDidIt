using System.Security.Claims;
using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Api.Ai;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Plans;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Decks;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Parlor;

/// <summary>A deck on its host's shelf.</summary>
/// <param name="Cards">How many cards each game gets, by the game's id.</param>
public sealed record ParlorDeckSummary(Guid Id, string Title, ContentRating Rating, IReadOnlyDictionary<string, int> Cards, DateTimeOffset UpdatedAt);

/// <param name="Seen">How many of our own cards this host's parties have had.</param>
/// <param name="InAll">How many there are.</param>
public sealed record ParlorShelf(IReadOnlyList<ParlorDeckSummary> Decks, int Seen, int InAll);

public sealed record ParlorDeckDetail(Guid Id, PersonalDeck Deck);

/// <param name="About">What the evening is about, in the host's words.</param>
public sealed record WriteParlorDeckRequest(string? About, ContentRating Rating);

/// <summary>The decks hosts have made (#164), and what their parties have already been dealt.</summary>
public static class ParlorDecksOfHosts
{
    /// <summary>Plenty for anyone, and a limit on what one account can store.</summary>
    public const int MaxDecks = 50;

    /// <summary>One of this host's own decks, or null: another host's reads the same as one that doesn't exist.</summary>
    public static async Task<PersonalDeck?> FindAsync(AppDbContext db, string? hostUserId, Guid id, CancellationToken ct) =>
        await db.ParlorDecks.AsNoTracking().Where(d => d.Id == id && d.OwnerUserId == hostUserId).Select(d => d.Document).FirstOrDefaultAsync(ct) is { } document
            ? GameJson.Deserialize<PersonalDeck>(document)
            : null;

    /// <summary>What this host's parties have been dealt of <paramref name="cards"/>, the longest ago first.</summary>
    public static async Task<List<string>> SeenAsync(AppDbContext db, string hostUserId, IEnumerable<string> cards, CancellationToken ct)
    {
        // A card has a row for every time it was dealt, so a round only ever adds rows. The last time is the one that counts.
        var seen = await db.SeenCards.AsNoTracking().Where(c => c.HostUserId == hostUserId)
            .GroupBy(c => c.Text).Select(g => new { Text = g.Key, Last = g.Max(c => c.Id) }).OrderBy(x => x.Last).Select(x => x.Text).ToListAsync(ct);
        // Cards we've since reworded or dropped mean nothing to the engine.
        var ours = cards.ToHashSet();
        return seen.Where(ours.Contains).ToList();
    }

    public static ParlorDeckEntity NewRow(string hostUserId, PersonalDeck deck, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), OwnerUserId = hostUserId, Title = deck.Title, Rating = deck.Rating, Document = GameJson.Serialize(deck), CreatedAt = now, UpdatedAt = now,
    };
}

public static class ParlorDeckEndpoints
{
    public static void MapParlorDeckEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parlor-decks").RequireAuthorization(AuthPolicies.Host);

        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, ParlorCatalog catalog, CancellationToken ct) =>
        {
            var hostId = Id(user);
            var rows = await db.ParlorDecks.AsNoTracking().Where(d => d.OwnerUserId == hostId).OrderByDescending(d => d.UpdatedAt).ToListAsync(ct);
            var all = catalog.Decks.CardsFor(ContentRating.Family).Union(catalog.Decks.CardsFor(ContentRating.Mature)).ToList();
            return Results.Ok(new ParlorShelf(rows.Select(Summary).ToList(), (await ParlorDecksOfHosts.SeenAsync(db, hostId, all, ct)).Count, all.Count));
        });

        // Write a deck about the host's evening. In the background like the other AI writers: GET /api/generation/{id}
        // follows it, and ends with the new deck's id.
        group.MapPost("/write", async (WriteParlorDeckRequest req, ClaimsPrincipal user, AppDbContext db, AiGateway ai, TimeProvider clock, CancellationToken ct) =>
        {
            if (!await ai.IsConfiguredAsync(AiRole.Storyteller, ct))
                return Results.Problem("No Storyteller AI is set up yet. An admin can configure one under Admin → AI.", statusCode: 400);
            var about = req.About?.Trim() ?? "";
            if (about.Length is 0 or > ParlorDeckWriter.MaxAbout) return Results.Problem($"Say what the evening is about in 1–{ParlorDeckWriter.MaxAbout} characters.", statusCode: 400);
            if (!Enum.IsDefined(req.Rating)) return Results.Problem("Choose Adults or Family.", statusCode: 400);

            var hostId = Id(user);
            if (await IsFullAsync(db, hostId, ct)) return Full();
            // One job at a time per host keeps costs predictable, whatever is being written.
            if (await db.GenerationJobs.AnyAsync(j => j.HostUserId == hostId && (j.Status == GenerationStatus.Queued || j.Status == GenerationStatus.Running), ct))
                return Results.Problem("You already have something being written. Please wait for it to finish.", statusCode: 409);

            var now = clock.GetUtcNow();
            var job = new GenerationJobEntity
            {
                Id = Guid.NewGuid(), HostUserId = hostId, ThemeSlug = "parlor", Kind = GenerationKind.ParlorDeck,
                Request = GameJson.Serialize(new ParlorDeckRequest(about, req.Rating)),
                Status = GenerationStatus.Queued, Progress = "Waiting to start…", CreatedAt = now, UpdatedAt = now,
            };
            db.GenerationJobs.Add(job);
            await db.SaveChangesAsync(ct);
            return Results.Ok(GenerationEndpoints.ToView(job));
        }).AddEndpointFilter(ButlerDidIt.Api.Endpoints.AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.Parlor));

        // A deck written by hand: no AI needed.
        group.MapPost("/", async (PersonalDeck req, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var deck = req.Trimmed();
            if (Problem(deck) is { } problem) return problem;
            var hostId = Id(user);
            if (await IsFullAsync(db, hostId, ct)) return Full();
            var row = ParlorDecksOfHosts.NewRow(hostId, deck, clock.GetUtcNow());
            db.ParlorDecks.Add(row);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ParlorDeckDetail(row.Id, deck));
        }).AddEndpointFilter(ButlerDidIt.Api.Endpoints.AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.Parlor));

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
            await ParlorDecksOfHosts.FindAsync(db, Id(user), id, ct) is { } deck ? Results.Ok(new ParlorDeckDetail(id, deck)) : Results.NotFound());

        group.MapPut("/{id:guid}", async (Guid id, PersonalDeck req, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            var hostId = Id(user);
            var row = await db.ParlorDecks.FirstOrDefaultAsync(d => d.Id == id && d.OwnerUserId == hostId, ct);
            if (row is null) return Results.NotFound();
            var deck = req.Trimmed();
            if (Problem(deck) is { } problem) return problem;
            (row.Title, row.Rating, row.Document, row.UpdatedAt) = (deck.Title, deck.Rating, GameJson.Serialize(deck), clock.GetUtcNow());
            await db.SaveChangesAsync(ct);
            return Results.Ok(new ParlorDeckDetail(id, deck));
        });

        // A party that's playing it keeps its own copy.
        group.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var hostId = Id(user);
            return await db.ParlorDecks.Where(d => d.Id == id && d.OwnerUserId == hostId).ExecuteDeleteAsync(ct) == 0 ? Results.NotFound() : Results.NoContent();
        });

        // "Deal them all again": a new group of friends hasn't seen what the last one has.
        group.MapDelete("/seen", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var hostId = Id(user);
            await db.SeenCards.Where(c => c.HostUserId == hostId).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });
    }

    private static string Id(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static async Task<bool> IsFullAsync(AppDbContext db, string hostId, CancellationToken ct) =>
        await db.ParlorDecks.CountAsync(d => d.OwnerUserId == hostId, ct) >= ParlorDecksOfHosts.MaxDecks;

    private static IResult Full() => Results.Problem($"You have {ParlorDecksOfHosts.MaxDecks} decks already. Delete one you no longer play first.", statusCode: 409);

    private static IResult? Problem(PersonalDeck deck)
    {
        if (!Enum.IsDefined(deck.Rating)) return Results.Problem("Choose Adults or Family.", statusCode: 400);
        var problems = deck.Problems().ToList();
        if (problems.Count == 0) return null;
        var more = problems.Count > 5 ? $" (and {problems.Count - 5} more)" : "";
        return Results.Problem($"This deck can't be saved yet: {string.Join("; ", problems.Take(5))}{more}.", statusCode: 400);
    }

    private static ParlorDeckSummary Summary(ParlorDeckEntity row)
    {
        var deck = GameJson.Deserialize<PersonalDeck>(row.Document);
        return new(row.Id, row.Title, row.Rating, new Dictionary<string, int>
        {
            [ParlorGames.DoodleRelay.Id] = deck.DoodleRelay.Count, [ParlorGames.FlockTogether.Id] = deck.FlockTogether.Count,
            [ParlorGames.BlendIn.Id] = deck.BlendIn.Count, [ParlorGames.SlipUp.Id] = deck.SlipUp.Count,
            [ParlorGames.MindTheButler.Id] = deck.MindTheButler.Count, [ParlorGames.RingForService.Id] = deck.RingForService.Count, [ParlorGames.BestServedWitty.Id] = deck.BestServedWitty.Count,
            [ParlorGames.NobodyLeaves.Id] = deck.NobodyLeaves.Count,
            [ParlorGames.PinchOfTruth.Id] = deck.PinchOfTruth.Count,
            [ParlorGames.SomewhereBetween.Id] = deck.SomewhereBetween.Count,
        }, row.UpdatedAt);
    }
}
