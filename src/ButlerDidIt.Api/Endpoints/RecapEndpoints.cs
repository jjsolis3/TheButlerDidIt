using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Content;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Parlor.Engine;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ButlerDidIt.Api.Endpoints;

public sealed record RecapPage(RecapView Recap, string HostName, DateTimeOffset PlayedAt);
public sealed record RecapSharing(bool Shared, string? Url, RecapPage Page);

/// <param name="Rank">Where the escape placed on its leaderboard (the same room, length, difficulty and edition, and the
/// same day for a daily challenge), counted when the page is opened. Null when the group didn't escape.</param>
public sealed record EscapeRecapPage(EscapeRecapView Recap, string HostName, int? Rank);
public sealed record EscapeRecapSharing(bool Shared, string? Url, EscapeRecapPage Page);

/// <param name="Season">How the evening's players stood in their season after it (#167); null without one.</param>
public sealed record ParlorRecapPage(ParlorRecapView Recap, string HostName, DateTimeOffset PlayedAt, RecapSeason? Season);
public sealed record ParlorRecapSharing(bool Shared, string? Url, ParlorRecapPage Page);

/// <param name="Players">Only who was there that evening. The others in the group didn't choose to be on this page.</param>
public sealed record RecapSeason(string Title, int Number, IReadOnlyList<RecapSeasonPlayer> Players);
public sealed record RecapSeasonPlayer(string Name, int Points, int Place);

/// <param name="Shown">On the recap, for anyone with its link.</param>
public sealed record KeepsakeRequest(bool Shown);

/// <summary>
/// The after-party recap, for every game. Private by default: the host can preview it, and chooses
/// whether to share it. A shared recap is reachable only through a link with 128 random bits in it,
/// so nobody can find it by guessing. Sharing works the same for every game (it only sets
/// <see cref="Party.RecapSlug"/>); each game has its own page: /recap/… for a mystery, /escape/recap/…
/// for an escape room (#111), /parlor/recap/… for an evening of parlor games (#167).
/// </summary>
public static class RecapEndpoints
{
    private const string NotOver = "The recap appears once the party has ended.";

    public static void MapRecapEndpoints(this IEndpointRouteBuilder app)
    {
        var host = app.MapGroup("/api/parties/{code}/recap").RequireAuthorization(AuthPolicies.Host);

        host.MapGet("/", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, ContentCatalog catalog, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { Kind: GameKind.Mystery } party) return Results.NotFound();
            if (party.Status != PartyStatus.Finished) return Results.Problem(NotOver, statusCode: 409);
            return Results.Ok(new RecapSharing(party.RecapSlug is not null, Url(party.Kind, party.RecapSlug), await PageAsync(party, db, catalog, parties, ct)));
        });

        // Sharing is the same for every game: it only sets or clears the party's random link.
        host.MapPost("/share", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { } party) return Results.NotFound();
            if (party.Status != PartyStatus.Finished) return Results.Problem(NotOver, statusCode: 409);
            var slug = party.RecapSlug ?? NewSlug();
            await db.Parties.Where(p => p.Id == party.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.RecapSlug, slug), ct);
            return Results.Ok(new { Url = Url(party.Kind, slug) });
        });

        host.MapDelete("/share", async (string code, ClaimsPrincipal user, PartyService parties, PartyRuntime runtime, AppDbContext db, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { } party) return Results.NotFound();
            await db.Parties.Where(p => p.Id == party.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.RecapSlug, (string?)null), ct);
            // The clean-up job has been by already, and left what the shared page showed. Nothing shows it any more.
            if (party.PrunedAt is not null) await runtime.ExecuteAsync(party.Id, (s, now) => s.Forget(now, recapShared: false), ct: ct);
            return Results.NoContent();
        });

        // The host's preview of an evening of parlor games (#167), with what isn't on the page yet.
        app.MapGet("/api/parties/{code}/parlor-recap", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { Kind: GameKind.Parlor } party) return Results.NotFound();
            if (party.Status != PartyStatus.Finished) return Results.Problem(NotOver, statusCode: 409);
            return Results.Ok(new ParlorRecapSharing(party.RecapSlug is not null, Url(party.Kind, party.RecapSlug), await ParlorPageAsync(party, db, forHost: true, ct)));
        }).RequireAuthorization(AuthPolicies.Host);

        // Puts one drawing or answer on the page, or takes it off.
        app.MapPut("/api/parties/{code}/parlor-recap/keepsakes/{id:int}", async (string code, int id, KeepsakeRequest req, ClaimsPrincipal user, PartyService parties, ParlorService parlor, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { Kind: GameKind.Parlor } party) return Results.NotFound();
            try
            {
                await parlor.ExecuteAsync(party.Id, now => new KeepOnRecap(now, id, req.Shown), ct);
            }
            catch (GameRuleException ex)
            {
                return Results.Problem(ex.Message, statusCode: 409);
            }
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.Host);

        // The host's preview of an escape room's recap, before (or after) sharing it.
        app.MapGet("/api/parties/{code}/escape-recap", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, EscapeCatalog rooms, CancellationToken ct) =>
        {
            if (await HostsPartyAsync(code, user, parties, ct) is not { Kind: GameKind.EscapeRoom } party) return Results.NotFound();
            if (party.Status != PartyStatus.Finished) return Results.Problem(NotOver, statusCode: 409);
            if (await EscapePageAsync(party, db, rooms, parties.Now, ct) is not { } page) return Results.Problem(RoomGone, statusCode: 404);
            return Results.Ok(new EscapeRecapSharing(party.RecapSlug is not null, Url(party.Kind, party.RecapSlug), page));
        }).RequireAuthorization(AuthPolicies.Host);

        // ---- Public: anyone with the link. No sign-in, no seat token.
        app.MapGet("/api/recap/{slug}", async (string slug, AppDbContext db, ContentCatalog catalog, PartyService parties, HttpContext http, CancellationToken ct) =>
        {
            if (await SharedAsync(db, slug, GameKind.Mystery, ct) is not { } party) return Results.NotFound();
            // Keep shared recaps out of search engines, even if a link gets posted somewhere public.
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            return Results.Ok(await PageAsync(party, db, catalog, parties, ct));
        });

        app.MapGet("/api/escape-recap/{slug}", async (string slug, AppDbContext db, EscapeCatalog rooms, PartyService parties, HttpContext http, CancellationToken ct) =>
        {
            if (await SharedAsync(db, slug, GameKind.EscapeRoom, ct) is not { } party) return Results.NotFound();
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            return await EscapePageAsync(party, db, rooms, parties.Now, ct) is { } page ? Results.Ok(page) : Results.Problem(RoomGone, statusCode: 404);
        });

        app.MapGet("/api/parlor-recap/{slug}", async (string slug, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            if (await SharedAsync(db, slug, GameKind.Parlor, ct) is not { } party) return Results.NotFound();
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            return Results.Ok(await ParlorPageAsync(party, db, forHost: false, ct));
        });

        // The escape recap's page itself, with a preview card for chat apps. WhatsApp, Messages and the like read
        // the page's Open Graph tags and never run its JavaScript, so the server writes the tags into index.html.
        app.MapGet("/escape/recap/{slug}", async (string slug, AppDbContext db, EscapeCatalog rooms, PartyService parties, IWebHostEnvironment env,
            IOptions<AppOptions> appOptions, HttpContext http, CancellationToken ct) =>
        {
            var html = await IndexHtmlAsync(env, ct);
            var page = await SharedAsync(db, slug, GameKind.EscapeRoom, ct) is { } party ? await EscapePageAsync(party, db, rooms, parties.Now, ct) : null;
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            // An unknown or unshared link still gets the app, which says "this recap isn't available".
            if (page is not null)
            {
                var origin = Origin(appOptions.Value, http.Request);
                html = WithPreview(html, page.Recap, $"{origin}/escape/recap/{slug}", page.Recap.CoverUrl is { } cover ? origin + cover : null);
            }
            return Results.Content(html, "text/html; charset=utf-8");
        });

        // The same for an evening of parlor games. Who won, and nothing anyone drew or wrote: a preview is copied to wherever
        // the link is pasted, and stays there when the host takes a drawing off the page.
        app.MapGet("/parlor/recap/{slug}", async (string slug, AppDbContext db, IWebHostEnvironment env, IOptions<AppOptions> appOptions, HttpContext http, CancellationToken ct) =>
        {
            var html = await IndexHtmlAsync(env, ct);
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            if (await SharedAsync(db, slug, GameKind.Parlor, ct) is { } party)
            {
                var (title, description) = PreviewOf(ParlorProjector.Recap(GameJson.Deserialize<ParlorState>(party.State)));
                html = WithPreview(html, title, description, $"{Origin(appOptions.Value, http.Request)}/parlor/recap/{slug}", null);
            }
            return Results.Content(html, "text/html; charset=utf-8");
        });
    }

    private static string Origin(AppOptions options, HttpRequest request) =>
        options.PublicUrl?.TrimEnd('/') is { Length: > 0 } configured ? configured : $"{request.Scheme}://{request.Host}";

    private static async Task<ParlorRecapPage> ParlorPageAsync(Party party, AppDbContext db, bool forHost, CancellationToken ct)
    {
        var state = GameJson.Deserialize<ParlorState>(party.State);
        var hostName = await db.Users.AsNoTracking().Where(u => u.Id == party.HostUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
        return new(ParlorProjector.Recap(state, forHost), hostName ?? "The host", party.ScheduledFor ?? party.CreatedAt, await SeasonAfterAsync(party, db, ct));
    }

    /// <summary>The standings as they were after this evening, from the results: the page tells the same story next month, whoever has won since.</summary>
    private static async Task<RecapSeason?> SeasonAfterAsync(Party party, AppDbContext db, CancellationToken ct)
    {
        var mine = await db.SeasonResults.AsNoTracking().Where(r => r.PartyId == party.Id).ToListAsync(ct);
        if (mine.Count == 0) return null;
        var (seasonId, number, last) = (mine[0].SeasonId, mine[0].Number, mine.Max(r => r.Id));
        if (await db.ParlorSeasons.Where(s => s.Id == seasonId).Select(s => s.Title).FirstOrDefaultAsync(ct) is not { } title) return null;
        var table = ParlorSeasons.Standings(await db.SeasonResults.AsNoTracking().Where(r => r.SeasonId == seasonId && r.Number == number && r.Id <= last).ToListAsync(ct));
        var here = mine.Select(r => r.Key).ToHashSet();
        return new(title, number, table.Where(p => here.Contains(Season.Key(p.Name))).Select(p => new RecapSeasonPlayer(p.Name, p.Points, 1 + table.Count(x => x.Points > p.Points))).ToList());
    }

    private static (string Title, string Description) PreviewOf(ParlorRecapView recap)
    {
        var winners = recap.Players.Where(p => p.Place == 1 && p.Score > 0).Select(p => p.Name).ToList();
        var games = string.Join(", ", recap.Rounds.Select(r => r.Game).Distinct());
        return (winners.Count switch { 0 => "An evening of parlor games", 1 => $"{winners[0]} won the evening", _ => $"{string.Join(", ", winners[..^1])} and {winners[^1]} won the evening" },
            $"{string.Join(", ", recap.Players.Select(p => p.Name))}{(games.Length > 0 ? $" · {games}" : "")}. Party games from The Butler Did It.");
    }

    private const string RoomGone = "This escape room is no longer available, so its recap can't be shown.";

    /// <summary>A party the signed-in user hosts, of any game. Someone else's party looks the same as no party (404).</summary>
    private static async Task<Party?> HostsPartyAsync(string code, ClaimsPrincipal user, PartyService parties, CancellationToken ct)
    {
        var party = await parties.FindByCodeAsync(code, ct);
        return party is not null && party.HostUserId == user.FindFirstValue(ClaimTypes.NameIdentifier) ? party : null;
    }

    /// <summary>A finished party of this game whose host shared its recap under this link.</summary>
    private static Task<Party?> SharedAsync(AppDbContext db, string slug, GameKind kind, CancellationToken ct) =>
        db.Parties.AsNoTracking().FirstOrDefaultAsync(p => p.RecapSlug == slug && p.Status == PartyStatus.Finished && p.Kind == kind, ct);

    /// <summary>
    /// The escape recap, built from the saved game and the room (the projector leaves out anything that would spoil it).
    /// Null if the room has since been deleted: the state alone doesn't hold the room's text. A Family party's recap has
    /// no selfies (#150): its guests may be children, and a recap link can travel far beyond the party.
    /// </summary>
    private static async Task<EscapeRecapPage?> EscapePageAsync(Party party, AppDbContext db, EscapeCatalog rooms, DateTimeOffset now, CancellationToken ct)
    {
        if (await rooms.FindAsync(db, party.ScenarioId, ct) is not { } room) return null;
        var state = GameJson.Deserialize<EscapeState>(party.State);
        var art = await rooms.ArtAsync(db, room.Id, now, ct);
        var hostName = await db.Users.AsNoTracking().Where(u => u.Id == party.HostUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
        var recap = EscapeProjector.Recap(state, room, art);
        if (party.ContentLevel == ContentRating.Family) recap = recap with { Team = [.. recap.Team.Select(p => p with { PhotoUrl = null })] };
        return new EscapeRecapPage(recap, hostName ?? "The host", await EscapeResults.RankOfPartyAsync(db, room, party.Id, ct));
    }

    /// <summary>The built app's index.html; a bare page when the front end hasn't been built (some test runs).</summary>
    private static async Task<string> IndexHtmlAsync(IWebHostEnvironment env, CancellationToken ct)
    {
        var file = env.WebRootFileProvider.GetFileInfo("index.html");
        if (!file.Exists || file.PhysicalPath is null)
            return "<!doctype html><html lang=\"en\"><head><meta charset=\"UTF-8\" /><title>The Butler Did It</title></head><body><div id=\"root\"></div></body></html>";
        return await File.ReadAllTextAsync(file.PhysicalPath, ct);
    }

    /// <summary>
    /// Adds the preview card's tags to the page: the result as its title, the team as its description and the
    /// room's cover as its picture. Every value is HTML-encoded, since team names are typed by guests.
    /// </summary>
    internal static string WithPreview(string html, EscapeRecapView recap, string url, string? imageUrl)
    {
        var title = recap.Escaped
            ? $"Escaped {recap.RoomTitle} in {recap.ElapsedSeconds / 60}:{recap.ElapsedSeconds % 60:00}"
            : $"Trapped in {recap.RoomTitle}";
        var team = string.Join(", ", recap.Team.Select(p => p.Name));
        var hints = recap.HintsUsed == 1 ? "1 hint" : $"{recap.HintsUsed} hints";
        var description = $"{(team.Length > 0 ? team + " · " : "")}{recap.SolvedCount} of {recap.PuzzleCount} puzzles · {hints}. An escape room from The Butler Did It.";
        return WithPreview(html, title, description, url, imageUrl);
    }

    internal static string WithPreview(string html, string title, string description, string url, string? imageUrl)
    {
        string Meta(string property, string content) => $"<meta property=\"{property}\" content=\"{WebUtility.HtmlEncode(content)}\" />";

        var tags = string.Join("\n    ", new[]
        {
            Meta("og:type", "website"),
            Meta("og:site_name", "The Butler Did It"),
            Meta("og:title", title),
            Meta("og:description", description),
            Meta("og:url", url),
            imageUrl is null ? null : Meta("og:image", imageUrl),
            $"<meta name=\"twitter:card\" content=\"{(imageUrl is null ? "summary" : "summary_large_image")}\" />",
            "<meta name=\"robots\" content=\"noindex\" />",
        }.Where(x => x is not null));

        var at = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        html = at < 0 ? tags + html : html[..at] + "    " + tags + "\n  " + html[at..];
        // An evaluator rather than a replacement string, so a "$" in a room's title is never read as "$1".
        var heading = $"<title>{WebUtility.HtmlEncode(title)} · The Butler Did It</title>";
        return System.Text.RegularExpressions.Regex.Replace(html, "<title>.*?</title>", _ => heading);
    }

    /// <summary>The mystery's recap. As for escapes, a Family party's has no selfies (#150).</summary>
    private static async Task<RecapPage> PageAsync(Party party, AppDbContext db, ContentCatalog catalog, PartyService parties, CancellationToken ct)
    {
        var state = GameJson.Deserialize<GameState>(party.State);
        var scenario = await catalog.GetScenarioAsync(db, party.ScenarioId, ct);
        var hostName = await db.Users.AsNoTracking().Where(u => u.Id == party.HostUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
        var recap = ViewProjector.Recap(state, scenario, parties.Now);
        if (party.ContentLevel == ContentRating.Family) recap = recap with { Cast = [.. recap.Cast.Select(c => c with { PhotoUrl = null })] };
        return new RecapPage(recap, hostName ?? "The host", party.ScheduledFor ?? party.CreatedAt);
    }

    /// <summary>16 random bytes (128 bits) from the cryptographic generator, as URL-safe text.</summary>
    private static string NewSlug() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string? Url(GameKind kind, string? slug) => slug is null ? null : kind switch
    {
        GameKind.EscapeRoom => $"/escape/recap/{slug}",
        GameKind.Parlor => $"/parlor/recap/{slug}",
        _ => $"/recap/{slug}",
    };
}
