using System.Security.Claims;
using ButlerDidIt.Ai;
using ButlerDidIt.Api.Ai;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Content;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Games;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Api.Plans;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ButlerDidIt.Api.Endpoints;

/// <param name="Version">For stories with several versions: "surprise" to deal one when the evening begins (one this
/// host hasn't played, whose killer is a guest if possible), a version's id to choose it, or null for the original.</param>
/// <param name="Tone">How the AI game master plays it. The content level itself isn't asked for: it's the mystery's own rating.</param>
/// <param name="TailorWithAi">With "surprise": if no version's killer is a guest, let the AI write one.</param>
public sealed record CreatePartyRequest(string ScenarioId, PartyMode Mode, DateTimeOffset? ScheduledFor,
    bool UseAi = true, bool DrinkingPrompts = false, string? Version = null, Tone Tone = Tone.Standard, bool TailorWithAi = false);
/// <summary>Create an escape-room party: which room, and how people will play.</summary>
public sealed record CreateEscapePartyRequest(string RoomId, PartyMode Mode, DateTimeOffset? ScheduledFor = null,
    ButlerDidIt.Api.Escape.PuzzleChoice Puzzles = ButlerDidIt.Api.Escape.PuzzleChoice.Fresh, long? PuzzleSet = null, bool UseAi = true,
    /// <summary>The game's length, one of the room's lengths; null plays the room's own time limit.</summary>
    int? Minutes = null,
    /// <summary>Easy, Normal or Hard; each has its own leaderboard.</summary>
    ButlerDidIt.Escape.Rooms.EscapeDifficulty Difficulty = ButlerDidIt.Escape.Rooms.EscapeDifficulty.Normal,
    /// <summary>Who may answer a puzzle (#132): anyone, whoever takes it, or whoever it was dealt to.</summary>
    ButlerDidIt.Escape.Engine.AnswerRule Answering = ButlerDidIt.Escape.Engine.AnswerRule.Anyone,
    /// <summary>The host will print the escape kit (#153): handouts come in envelopes. Ignored on video calls, where nobody shares the paper.</summary>
    bool PrintHandouts = false);
/// <summary>Create an evening of parlor games (#156). The host picks each round's game from the TV, so there's only the deck to choose.</summary>
/// <param name="DeckId">One of the host's own decks (#164), dealt before ours.</param>
/// <param name="UseAi">The butler hosts (#168), if there's an AI for it to speak with. Without one, the evening goes ahead without.</param>
public sealed record CreateParlorPartyRequest(ContentRating Rating, PartyMode Mode, DateTimeOffset? ScheduledFor = null, Guid? DeckId = null, bool UseAi = false);
public sealed record JoinRequest(string Name);
public sealed record AddSeatRequest(string Name, bool IsLocal);
public sealed record SeatResponse(Guid SeatId, string Token, string Code);

public sealed record PartyInfo(
    string Code,
    string ScenarioId,
    string Title,
    string ThemeSlug,
    PartyMode Mode,
    ContentRating ContentLevel,
    PartyStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ScheduledFor,
    int PlayerCount,
    int MaxPlayers,
    bool IsHost,
    // "Surprise me": the version is dealt when the evening begins. Told to the host only.
    bool DealAtStart,
    // Which game the party plays, so the pages can show the right screens.
    GameKind Kind,
    // Whether people can watch the TV on their own devices (#112).
    bool AllowSpectators,
    // Whether guests can add a costume selfie (#150): off at first for a Family party, until the host says the parents are OK.
    bool SelfiesAllowed,
    // Whether people can still join now: in the lobby, or later for a game that has a place for latecomers (#156).
    bool CanJoin);

public static class PartyEndpoints
{
    public const string JoinRateLimit = "join";
    public const string LookRateLimit = "look";

    /// <summary>What a page looks for in a refused join: that name is at the party already, so it asks "is that you?" (#188).</summary>
    public const string NameTaken = "nameTaken";

    public static void MapPartyEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/parties");

        // ---- Host: list and create parties
        group.MapGet("/", async (ClaimsPrincipal user, AppDbContext db, GameModules modules, CancellationToken ct) =>
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            var parties = await db.Parties.AsNoTracking()
                .Where(p => p.HostUserId == userId && p.HiddenAt == null)
                .OrderByDescending(p => p.CreatedAt)
                .Take(50)
                .ToListAsync(ct);
            var result = new List<PartyInfo>();
            foreach (var p in parties) result.Add(await ToInfo(p, db, modules, isHost: true, ct));
            return result;
        }).RequireAuthorization(AuthPolicies.Host);

        group.MapPost("/", async (CreatePartyRequest req, ClaimsPrincipal user, AppDbContext db, ContentCatalog catalog, GameModules modules, PartyService parties,
            AiGateway ai, ButlerDidIt.Ai.Media.MediaGateway media, IOptions<AiOptions> aiOptions, TimeProvider clock, CancellationToken ct) =>
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            // AI-generated mysteries and copies belong to their host, unless the admin shared one with everyone.
            var row = await db.Scenarios.AsNoTracking().Where(x => x.Id == req.ScenarioId)
                .Select(x => new { x.OwnerUserId, x.ArchivedAt, x.Shared, x.VariantOf }).FirstOrDefaultAsync(ct);
            if (row is not null && ((row.OwnerUserId is not null && row.OwnerUserId != userId && !row.Shared) || row.ArchivedAt is not null))
                return Results.Problem("Pick a mystery to play.", statusCode: 400);
            // A hand-written mystery the admin took off the shelf takes no new parties (the admin can still try it out).
            if (row is { OwnerUserId: null } && await ContentVisibility.IsHiddenAsync(db, GameKind.Mystery, row.VariantOf ?? req.ScenarioId, ct)
                && !await ContentVisibility.IsAdminAsync(db, userId, ct))
                return Results.Problem("That mystery is no longer on the shelf.", statusCode: 400);

            // Which version of the story to play (same place and cast, different killer). With
            // "Surprise me" the party starts on the original and the version is dealt when the
            // evening begins, once everyone has a character (see PartyDealer).
            var scenarioId = req.ScenarioId;
            var dealAtStart = req.Version == VersionPicker.Surprise;
            if (req.Version is not null && !dealAtStart)
            {
                var versions = await StoryVersions.ForHostAsync(db, catalog, req.ScenarioId, userId, ct);
                if (!versions.Any(v => v.Id == req.Version)) return Results.Problem("That version doesn't belong to this mystery.", statusCode: 400);
                scenarioId = req.Version;
            }

            Scenario scenario;
            try { scenario = await catalog.GetScenarioAsync(db, scenarioId, ct); }
            catch (KeyNotFoundException) { return Results.Problem("Pick a mystery to play.", statusCode: 400); }

            var party = new Party
            {
                Id = Guid.NewGuid(),
                Code = await UniqueCodeAsync(db, ct),
                HostUserId = userId,
                Kind = GameKind.Mystery,
                ScenarioId = scenario.Id,
                Mode = req.Mode,
                // The level is the mystery's own rating, so a party can never be played "above" or "below" its story.
                ContentLevel = scenario.ContentRating,
                Status = PartyStatus.Lobby,
                CreatedAt = parties.Now,
                UpdatedAt = parties.Now,
                ScheduledFor = req.ScheduledFor,
                DealAtStart = dealAtStart,
                TailorWithAi = dealAtStart && req.TailorWithAi,
                SelfiesAllowed = scenario.ContentRating != ContentRating.Family,
                State = GameJson.Serialize(new GameState
                {
                    Ai = await AiFeaturesFor(req.UseAi, ai, media, aiOptions.Value, ct),
                    // Drinking games are never offered at Family parties.
                    Options = new PartyOptions
                    {
                        DrinkingPrompts = req.DrinkingPrompts && scenario.ContentRating != ContentRating.Family,
                        Tone = req.Tone,
                    },
                }),
            };
            db.Parties.Add(party);
            await db.SaveChangesAsync(ct);

            // Start preparing voices and pictures for the mystery right away, so they're
            // ready by the time guests arrive. Already-made files are reused.
            if (req.UseAi && (await media.VoicesConfiguredAsync(ct) || await media.ImagesConfiguredAsync(ct)))
                await ButlerDidIt.Api.Media.MediaWorker.EnqueueAsync(db, scenario.Id, userId, clock, ct);
            return Results.Ok(await ToInfo(party, db, modules, isHost: true, ct));
        }).RequireAuthorization(AuthPolicies.Host).AddEndpointFilter(AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.Mystery));

        // ---- Host: start an escape-room party. The room is checked, the clock doesn't start until the host says so.
        group.MapPost("/escape", async (CreateEscapePartyRequest req, ClaimsPrincipal user, AppDbContext db, GameModules modules,
            ButlerDidIt.Api.Escape.EscapeCatalog rooms, PartyService parties, AiGateway ai, ButlerDidIt.Ai.Media.MediaGateway media, TimeProvider clock, CancellationToken ct) =>
        {
            // A hand-written room still on the shelf, one written for this host, or one the admin shared: nobody else can
            // start a party with another host's room.
            var hostId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            if (await rooms.FindForHostAsync(db, req.RoomId, hostId, await ContentVisibility.IsAdminAsync(db, hostId, ct), ct) is not { } room)
                return Results.Problem("Pick an escape room to play.", statusCode: 400);
            if (req.Minutes is { } minutes && !room.PlayableLengths.Contains(minutes))
                return Results.Problem($"This room can be played in {string.Join(", ", room.PlayableLengths)} minutes.", statusCode: 400);
            if (!Enum.IsDefined(req.Difficulty)) return Results.Problem("Choose easy, normal or hard.", statusCode: 400);
            if (!Enum.IsDefined(req.Answering)) return Results.Problem("Choose who answers the puzzles.", statusCode: 400);
            var (seed, daily) = ButlerDidIt.Api.Escape.PuzzleSets.For(req.Puzzles, req.PuzzleSet, parties.Now);
            var party = new Party
            {
                Id = Guid.NewGuid(),
                Code = await UniqueCodeAsync(db, ct),
                HostUserId = hostId,
                Kind = GameKind.EscapeRoom,
                ScenarioId = room.Id,
                Mode = req.Mode,
                ContentLevel = room.ContentRating,
                SelfiesAllowed = room.ContentRating != ContentRating.Family,
                Status = PartyStatus.Lobby,
                CreatedAt = parties.Now,
                UpdatedAt = parties.Now,
                ScheduledFor = req.ScheduledFor,
                State = GameJson.Serialize(ButlerDidIt.Escape.Engine.EscapeEngine.NewGame(seed, daily, await EscapeAiFor(req.UseAi, ai, media, ct), req.Minutes, req.Difficulty, req.Answering,
                    printedHandouts: req.PrintHandouts && req.Mode != PartyMode.Remote && room.Puzzles.Any(p => p.Handout is not null))),
            };
            db.Parties.Add(party);
            await db.SaveChangesAsync(ct);
            // Paint the room's cover and stages, and record the game master reading the intro and each stage, now, so
            // they're ready by the time the clock starts. Made once per room.
            if (req.UseAi && (await media.ImagesConfiguredAsync(ct) || await media.VoicesConfiguredAsync(ct)))
                await ButlerDidIt.Api.Media.MediaWorker.EnqueueAsync(db, ButlerDidIt.Api.Escape.EscapeMedia.JobId(room.Id), party.HostUserId, clock, ct);
            return Results.Ok(await ToInfo(party, db, modules, isHost: true, ct));
        }).RequireAuthorization(AuthPolicies.Host).AddEndpointFilter(AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.EscapeRoom));

        // ---- Host: start an evening of parlor games.
        group.MapPost("/parlor", async (CreateParlorPartyRequest req, ClaimsPrincipal user, AppDbContext db, GameModules modules, PartyService parties,
            ButlerDidIt.Api.Parlor.ParlorCatalog catalog, AiGateway ai, ButlerDidIt.Ai.Media.MediaGateway media, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(req.Rating)) return Results.Problem("Choose Adults or Family.", statusCode: 400);
            // Everyone draws and guesses at once, so one shared device can't play.
            if (req.Mode is not (PartyMode.SharedScreen or PartyMode.Remote)) return Results.Problem("Parlor games are played together or on a video call.", statusCode: 400);
            var hostId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
            ButlerDidIt.Parlor.Decks.PersonalDeck? deck = null;
            if (req.DeckId is { } deckId)
            {
                deck = await ButlerDidIt.Api.Parlor.ParlorDecksOfHosts.FindAsync(db, hostId, deckId, ct);
                if (deck is null) return Results.Problem("Pick one of your own decks.", statusCode: 400);
            }
            var seen = await ButlerDidIt.Api.Parlor.ParlorDecksOfHosts.SeenAsync(db, hostId, catalog.Decks.CardsFor(req.Rating), ct);
            // All 64 bits of the seed: with fewer, somebody could try every one of them against the cards they've seen
            // and know everyone else's.
            var evening = ButlerDidIt.Parlor.Engine.ParlorEngine.NewEvening(
                BitConverter.ToInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(sizeof(long))), req.Rating, deck, seen);
            if (req.UseAi) evening.AiHost = await ButlerDidIt.Api.Parlor.ParlorButler.AvailableAsync(ai, media, ct);
            // Who usually picks what's next (#196), from the host's settings. They can change it on the TV at any time.
            var usual = await db.Users.AsNoTracking().FirstAsync(u => u.Id == hostId, ct);
            evening = ButlerDidIt.Parlor.Engine.ParlorEngine.Apply(evening, catalog.Decks, new ButlerDidIt.Parlor.Engine.PickNextBy(parties.Now, HostPreferences.For(usual).Parlor.NextBy));
            var party = new Party
            {
                Id = Guid.NewGuid(),
                Code = await UniqueCodeAsync(db, ct),
                HostUserId = hostId,
                Kind = GameKind.Parlor,
                ScenarioId = ButlerDidIt.Api.Parlor.ParlorModule.ContentId,
                Mode = req.Mode,
                ContentLevel = req.Rating,
                SelfiesAllowed = req.Rating != ContentRating.Family,
                Status = PartyStatus.Lobby,
                CreatedAt = parties.Now,
                UpdatedAt = parties.Now,
                ScheduledFor = req.ScheduledFor,
                State = GameJson.Serialize(evening),
            };
            db.Parties.Add(party);
            await db.SaveChangesAsync(ct);
            return Results.Ok(await ToInfo(party, db, modules, isHost: true, ct));
        }).RequireAuthorization(AuthPolicies.Host).AddEndpointFilter(AuthEndpoints.RequireConfirmedHost).AddEndpointFilter(Access.RequireGame(GameKind.Parlor));

        // ---- Host: remove a party from their list.
        // An unfinished party (never started, or abandoned halfway) is deleted outright: its code
        // stops working and any phones still open are told their seat is gone. A finished party
        // is only hidden, so its recap link keeps working and "Surprise me" remembers the version.
        group.MapDelete("/{code}", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, HttpContext http, CancellationToken ct) =>
        {
            var party = await parties.FindByCodeAsync(code, ct);
            if (party is null) return Results.NotFound();
            if (party.HostUserId != user.FindFirstValue(ClaimTypes.NameIdentifier)) return Results.Forbid();

            if (party.Status == PartyStatus.Finished)
                await db.Parties.Where(p => p.Id == party.Id).ExecuteUpdateAsync(u => u.SetProperty(p => p.HiddenAt, parties.Now), ct);
            else
                await RetentionWorker.DeletePartyAsync(http.RequestServices, party.Id, ct);
            return Results.NoContent();
        }).RequireAuthorization(AuthPolicies.Host);

        // ---- Public: what a guest sees on the join page
        group.MapGet("/{code}", async (string code, ClaimsPrincipal user, AppDbContext db, GameModules modules, PartyService parties, CancellationToken ct) =>
        {
            var party = await parties.FindByCodeAsync(code, ct);
            if (party is null) return Results.NotFound();
            var isHost = user.FindFirstValue(ClaimTypes.NameIdentifier) == party.HostUserId;
            return Results.Ok(await ToInfo(party, db, modules, isHost, ct));
        });

        // ---- Guest: take a seat. Rate-limited so nobody can guess codes by brute force.
        group.MapPost("/{code}/join", async (string code, JoinRequest req, PartyService parties, PartyRuntime runtime, People people, AppDbContext db, CancellationToken ct) =>
        {
            var party = await parties.FindByCodeAsync(code, ct);
            if (party is null) return Results.Problem("No party with that code.", statusCode: 404);
            // Before anything else: most people who give a name that's taken are that person, on a phone that lost its seat.
            // That's fine after the game has begun as well, when nobody new could join.
            if (await people.FindAsync(db, party.Id, req.Name, ct) is { } taken)
                return Results.Problem($"{taken.DisplayName} is already at this party. If that isn't you, add an initial, so everyone knows who's who.", statusCode: 409,
                    extensions: new Dictionary<string, object?> { ["reason"] = NameTaken, ["name"] = taken.DisplayName });
            if (party.Status != PartyStatus.Lobby && !(await runtime.LoadAsync(party.Id, ct)).Session.OpenToLatecomers)
                return Results.Problem("This party has already started, and there's no seat left to take.", statusCode: 409);
            return Results.Ok(await AddSeatAsync(party, req.Name, isHost: false, isLocal: false, runtime, people, db, ct));
        }).RequireRateLimiting(JoinRateLimit);

        // ---- Host: add themselves as a player, or a pass-and-play seat that lives on this device
        group.MapPost("/{code}/seats", async (string code, AddSeatRequest req, ClaimsPrincipal user, PartyService parties, PartyRuntime runtime, People people, AppDbContext db, CancellationToken ct) =>
        {
            var party = await parties.FindByCodeAsync(code, ct);
            if (party is null) return Results.NotFound();
            if (party.HostUserId != user.FindFirstValue(ClaimTypes.NameIdentifier)) return Results.Forbid();
            var isHostSeat = !req.IsLocal;
            // The host, who was playing already, on another of their own devices: the same seat (#188).
            if (isHostSeat && await people.FindAsync(db, party.Id, req.Name, ct) is { IsHost: true } mine)
            {
                var token = SeatTokens.NewToken();
                await people.TakeBackAsync(db, party, mine, SeatTokens.Hash(token), isHost: true, ct);
                return Results.Ok(new SeatResponse(mine.Id, token, party.Code));
            }
            return Results.Ok(await AddSeatAsync(party, req.Name, isHostSeat, req.IsLocal, runtime, people, db, ct));
        }).RequireAuthorization(AuthPolicies.Host);
    }

    /// <summary>Switch on whichever AI features have a model assigned. With no AI configured, the party plays exactly as before.</summary>
    private static async Task<AiFeatures> AiFeaturesFor(bool useAi, AiGateway ai, ButlerDidIt.Ai.Media.MediaGateway media, AiOptions options, CancellationToken ct)
    {
        if (!useAi) return new AiFeatures();
        var actor = await ai.IsConfiguredAsync(AiRole.Actor, ct);
        var inspector = await ai.IsConfiguredAsync(AiRole.Inspector, ct);
        return new AiFeatures
        {
            NpcQuestions = actor, QuestionsPerAct = Math.Clamp(options.QuestionsPerAct, 1, 20),
            Hints = inspector, HintsPerAct = Math.Clamp(options.HintsPerAct, 1, 10),
            Verdicts = inspector,
            Voices = actor && await media.VoicesConfiguredAsync(ct),
        };
    }

    /// <summary>The escape room's game master: it speaks with the Actor role and writes hints with the Inspector, whichever are set up.</summary>
    private static async Task<ButlerDidIt.Escape.Engine.EscapeAiFeatures> EscapeAiFor(bool useAi, AiGateway ai, ButlerDidIt.Ai.Media.MediaGateway media, CancellationToken ct)
    {
        if (!useAi) return new();
        var actor = await ai.IsConfiguredAsync(AiRole.Actor, ct);
        return new()
        {
            GameMaster = actor,
            Hints = await ai.IsConfiguredAsync(AiRole.Inspector, ct),
            Voice = actor && await media.VoicesConfiguredAsync(ct),
        };
    }

    private static async Task<SeatResponse> AddSeatAsync(Party party, string name, bool isHost, bool isLocal, PartyRuntime runtime, People people, AppDbContext db, CancellationToken ct)
    {
        var token = SeatTokens.NewToken();
        var seatId = Guid.NewGuid();

        // The Seat row (authentication) and the engine's player entry (gameplay)
        // are saved in one SaveChanges, so they can never get out of step.
        await runtime.ExecuteAsync(party.Id,
            (s, now) => s.AddPlayer(now, seatId, name, isHost, isLocal),
            beforeSave: (_, _) => db.Seats.Add(new Seat
            {
                Id = seatId,
                PartyId = party.Id,
                DisplayName = name.Trim(),
                TokenHash = SeatTokens.Hash(token),
                IsHost = isHost,
                IsLocal = isLocal,
                CreatedAt = runtime.Now,
                LastSeenAt = runtime.Now,
                // Until their phone is on the line. If this answer gets lost on the way to it, they can have the seat again.
                AwaySince = isLocal ? null : runtime.Now,
            }),
            ct: ct);
        await people.ChangedAsync(party.Id);

        return new SeatResponse(seatId, token, party.Code);
    }

    private static async Task<string> UniqueCodeAsync(AppDbContext db, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = JoinCodes.New();
            if (!await db.Parties.AnyAsync(p => p.Code == code, ct)) return code;
        }
        throw new InvalidOperationException("Could not generate a unique party code.");
    }

    private static async Task<PartyInfo> ToInfo(Party p, AppDbContext db, GameModules modules, bool isHost, CancellationToken ct)
    {
        var session = await modules.For(p.Kind).LoadAsync(db, p, ct);
        var game = session.Describe(isHost);
        return new PartyInfo(p.Code, game.ContentId, game.Title, game.ThemeSlug, p.Mode, p.ContentLevel, p.Status,
            p.CreatedAt, p.ScheduledFor, game.PlayerCount, game.MaxPlayers, isHost, isHost && p.DealAtStart, p.Kind, p.AllowSpectators, p.SelfiesAllowed,
            CanJoin: p.Status == PartyStatus.Lobby || session.OpenToLatecomers);
    }
}
