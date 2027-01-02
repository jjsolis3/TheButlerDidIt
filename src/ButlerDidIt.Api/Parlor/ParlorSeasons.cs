using System.Security.Claims;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Plans;
using ButlerDidIt.Game;
using ButlerDidIt.Parlor.Engine;
using Microsoft.EntityFrameworkCore;

namespace ButlerDidIt.Api.Parlor;

/// <summary>A group that meets again, on its host's page.</summary>
/// <param name="Number">Which season is going on, from 1.</param>
/// <param name="Evenings">How many evenings this season has had.</param>
/// <param name="Players">This season's standings, best first.</param>
/// <param name="Past">The seasons before, the latest first.</param>
/// <param name="Records">The best anybody in the group has done (#196), in all of its seasons.</param>
public sealed record ParlorSeason(Guid Id, string Title, int Number, int Evenings, IReadOnlyList<SeasonStanding> Players, IReadOnlyList<PastSeason> Past, IReadOnlyList<RecordView> Records);

/// <param name="Wins">Evenings they won, shared wins included.</param>
public sealed record SeasonStanding(string Name, int Points, int Evenings, int Wins);

public sealed record PastSeason(int Number, int Evenings, IReadOnlyList<string> Winners, int Points);

public sealed record SeasonTitleRequest(string? Title);

/// <param name="From">A name in the standings.</param>
/// <param name="To">What it should be. If that's somebody in them already, the two become one.</param>
public sealed record SeasonRenameRequest(string? From, string? To);

/// <summary>The standings from one evening to the next (#167). Everything here is about one host's own seasons.</summary>
public static class ParlorSeasons
{
    public const int MaxTitle = 40;

    /// <summary>More groups than anyone meets, and a limit on what one account can store.</summary>
    public const int MaxSeasons = 20;

    /// <summary>
    /// The standings of this party's season and the group's records, both without this party, or null when there's no such
    /// season (any more). Another host's season reads the same as one that doesn't exist.
    /// </summary>
    public static async Task<SeasonSoFar?> BeforeAsync(AppDbContext db, Guid seasonId, Party party, CancellationToken ct)
    {
        var season = await db.ParlorSeasons.AsNoTracking().FirstOrDefaultAsync(s => s.Id == seasonId && s.HostUserId == party.HostUserId, ct);
        if (season is null) return null;
        // An evening that's over stays in the season it was played in, also once the next one has begun.
        var number = await db.SeasonResults.Where(r => r.SeasonId == seasonId && r.PartyId == party.Id).Select(r => (int?)r.Number).FirstOrDefaultAsync(ct) ?? season.Number;
        var players = await db.SeasonResults.Where(r => r.SeasonId == seasonId && r.Number == number && r.PartyId != party.Id)
            .GroupBy(r => r.Key).Select(g => new SeasonPlayer(g.Max(r => r.Name)!, g.Sum(r => r.Points))).ToListAsync(ct);
        var evenings = await db.SeasonResults.AsNoTracking().Where(r => r.SeasonId == seasonId && r.PartyId != party.Id && r.Feats != "{}")
            .Select(r => new { r.Name, r.At, r.Feats }).ToListAsync(ct);
        return new(season.Id, season.Title, number, players, Records.SoFar(evenings.Select(r => Evening(r.Name, r.At, r.Feats))));
    }

    private static PastEvening Evening(string name, DateTimeOffset at, string feats) => new(name, at, GameJson.Deserialize<Dictionary<string, int>>(feats));

    /// <summary>One row for each player of an evening that's over.</summary>
    public static IEnumerable<SeasonResultEntity> ResultsOf(Party party, ParlorState s, Guid seasonId, int number)
    {
        var best = s.Players.Select(p => p.Score).DefaultIfEmpty().Max();
        var tonight = Awards.Evening(s.Notes).Counts;
        return s.Players.Select(p => new SeasonResultEntity
        {
            SeasonId = seasonId, Number = number, PartyId = party.Id, Name = p.Name, Key = Season.Key(p.Name), Points = p.Score, Won = best > 0 && p.Score == best,
            At = party.UpdatedAt, Feats = GameJson.Serialize(tonight.GetValueOrDefault(p.SeatId) ?? []),
        });
    }

    public static ParlorSeason ToView(ParlorSeasonEntity season, IReadOnlyList<SeasonResultEntity> results)
    {
        var now = results.Where(r => r.Number == season.Number).ToList();
        return new(season.Id, season.Title, season.Number, Evenings(now), Standings(now),
            results.Where(r => r.Number < season.Number).GroupBy(r => r.Number).OrderByDescending(g => g.Key).Select(g =>
            {
                var table = Standings(g.ToList());
                return new PastSeason(g.Key, Evenings(g), table.TakeWhile(p => p.Points == table[0].Points && p.Points > 0).Select(p => p.Name).ToList(), table[0].Points);
            }).ToList(),
            Records.Of(Records.SoFar(results.Select(r => Evening(r.Name, r.At, r.Feats)))).Select(ParlorProjector.Record).ToList());
    }

    private static int Evenings(IEnumerable<SeasonResultEntity> results) => results.Select(r => r.PartyId).Distinct().Count();

    public static List<SeasonStanding> Standings(IEnumerable<SeasonResultEntity> results) =>
        results.GroupBy(r => r.Key).Select(g => new SeasonStanding(g.OrderBy(r => r.Id).Last().Name, g.Sum(r => r.Points), Evenings(g), g.Where(r => r.Won).Select(r => r.PartyId).Distinct().Count()))
            .OrderByDescending(p => p.Points).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
}

public static class ParlorSeasonEndpoints
{
    public static void MapParlorSeasonEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parlor-seasons").RequireAuthorization(AuthPolicies.Host);

        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var hostId = Id(user);
            var seasons = await db.ParlorSeasons.AsNoTracking().Where(s => s.HostUserId == hostId).OrderBy(s => s.Title).ThenBy(s => s.CreatedAt).ToListAsync(ct);
            var ids = seasons.Select(s => s.Id).ToList();
            var results = (await db.SeasonResults.AsNoTracking().Where(r => ids.Contains(r.SeasonId)).ToListAsync(ct)).ToLookup(r => r.SeasonId);
            return Results.Ok(seasons.Select(s => ParlorSeasons.ToView(s, results[s.Id].ToList())));
        });

        group.MapPost("/", async (SeasonTitleRequest req, ClaimsPrincipal user, AppDbContext db, TimeProvider clock, CancellationToken ct) =>
        {
            if (Title(req.Title) is not { } title) return BadTitle();
            var hostId = Id(user);
            if (await db.ParlorSeasons.CountAsync(s => s.HostUserId == hostId, ct) >= ParlorSeasons.MaxSeasons)
                return Results.Problem($"You have {ParlorSeasons.MaxSeasons} groups already. Delete one that no longer meets first.", statusCode: 409);
            var season = new ParlorSeasonEntity { Id = Guid.NewGuid(), HostUserId = hostId, Title = title, Number = 1, CreatedAt = clock.GetUtcNow() };
            db.ParlorSeasons.Add(season);
            await db.SaveChangesAsync(ct);
            return Results.Ok(ParlorSeasons.ToView(season, []));
        }).AddEndpointFilter(ButlerDidIt.Api.Endpoints.AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.Parlor));

        group.MapPut("/{id:guid}", async (Guid id, SeasonTitleRequest req, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (await MineAsync(db, user, id, ct) is not { } season) return Results.NotFound();
            if (Title(req.Title) is not { } title) return BadTitle();
            season.Title = title;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // Everyone starts from nothing again. Parties only know the group, so an evening that's going on counts for the new season.
        group.MapPost("/{id:guid}/next", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (await MineAsync(db, user, id, ct) is not { } season) return Results.NotFound();
            if (!await db.SeasonResults.AnyAsync(r => r.SeasonId == id && r.Number == season.Number, ct))
                return Results.Problem("This season hasn't had an evening yet.", statusCode: 409);
            season.Number++;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // "Ben" and "Benny" are the same person, and only the host knows. In every season of the group: they always were.
        group.MapPut("/{id:guid}/players", async (Guid id, SeasonRenameRequest req, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (await MineAsync(db, user, id, ct) is null) return Results.NotFound();
            var name = req.To?.Trim() ?? "";
            if (name.Length is 0 or > 40) return Results.Problem("Pick a name of 1–40 characters.", statusCode: 400);
            var (from, to) = (Season.Key(req.From ?? ""), Season.Key(name));
            // "ben" typed in a hurry, and there's a Ben in it already: the spelling they have is the one that stays.
            if (from != to) name = await db.SeasonResults.Where(r => r.SeasonId == id && r.Key == to).OrderByDescending(r => r.Id).Select(r => r.Name).FirstOrDefaultAsync(ct) ?? name;
            var changed = await db.SeasonResults.Where(r => r.SeasonId == id && r.Key == from).ExecuteUpdateAsync(u => u.SetProperty(r => r.Key, to), ct);
            if (changed == 0) return Results.NotFound();
            await db.SeasonResults.Where(r => r.SeasonId == id && r.Key == to).ExecuteUpdateAsync(u => u.SetProperty(r => r.Name, name), ct);
            return Results.NoContent();
        });

        // Someone who'd rather not be in it.
        group.MapDelete("/{id:guid}/players", async (Guid id, string name, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            if (await MineAsync(db, user, id, ct) is null) return Results.NotFound();
            var key = Season.Key(name);
            return await db.SeasonResults.Where(r => r.SeasonId == id && r.Key == key).ExecuteDeleteAsync(ct) == 0 ? Results.NotFound() : Results.NoContent();
        });

        // Its results go with it (cascade). An evening that counted for it just has no season any more.
        group.MapDelete("/{id:guid}", async (Guid id, ClaimsPrincipal user, AppDbContext db, CancellationToken ct) =>
        {
            var hostId = Id(user);
            return await db.ParlorSeasons.Where(s => s.Id == id && s.HostUserId == hostId).ExecuteDeleteAsync(ct) == 0 ? Results.NotFound() : Results.NoContent();
        });
    }

    private static string Id(ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static Task<ParlorSeasonEntity?> MineAsync(AppDbContext db, ClaimsPrincipal user, Guid id, CancellationToken ct)
    {
        var hostId = Id(user);
        return db.ParlorSeasons.FirstOrDefaultAsync(s => s.Id == id && s.HostUserId == hostId, ct);
    }

    private static string? Title(string? title) => title?.Trim() is { Length: > 0 and <= ParlorSeasons.MaxTitle } ok ? ok : null;
    private static IResult BadTitle() => Results.Problem($"Give it a name of 1–{ParlorSeasons.MaxTitle} characters.", statusCode: 400);
}
