using ButlerDidIt.Api.Content;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Games;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ButlerDidIt.Api.Parlor;

/// <summary>Every parlor game's prompts, read once from content/parlor. A broken deck stops the app starting, like a broken mystery or room.</summary>
public sealed class ParlorCatalog(IOptions<ContentOptions> options, IWebHostEnvironment env)
{
    private readonly Lazy<ParlorDecks> _decks = new(() =>
    {
        var decks = ParlorDecks.Load(Path.Combine(env.ContentRootPath, options.Value.Root, "parlor"));
        var problems = decks.Problems();
        if (problems.Count > 0) throw new InvalidOperationException("Invalid parlor decks:\n" + string.Join("\n", problems));
        return decks;
    });

    public ParlorDecks Decks => _decks.Value;
}

/// <summary>An evening of parlor games as a game module: the parlor engine behind the platform's interface.</summary>
public sealed class ParlorModule(ParlorCatalog catalog) : IGameModule
{
    /// <summary>What a parlor party "plays" (Party.ScenarioId). An evening can go through several games, so it isn't one of them.</summary>
    public const string ContentId = "parlor";

    public GameKind Kind => GameKind.Parlor;

    public async Task<GameSession> LoadAsync(AppDbContext db, Party party, CancellationToken ct)
    {
        var state = GameJson.Deserialize<ParlorState>(party.State);
        // Read every time, and not kept with the party: another evening may have ended since, or the host put a name right.
        var season = state.SeasonId is { } id ? await ParlorSeasons.BeforeAsync(db, id, party, ct) : null;
        return new ParlorSession(state, catalog.Decks, season);
    }
}

public sealed class ParlorSession(ParlorState state, ParlorDecks decks, SeasonSoFar? season) : GameSession
{
    public ParlorState State { get; } = state;

    /// <summary>The session after a command. The same instance when the engine changed nothing (an idle tick, a tap that came too late).</summary>
    public ParlorSession Apply(ParlorCommand command)
    {
        var next = ParlorEngine.Apply(State, decks, command);
        return ReferenceEquals(next, State) ? this : new ParlorSession(next, decks, season);
    }

    /// <summary>Counts the evening for another season, or for none. With its standings, since this session has the old one's.</summary>
    public ParlorSession ForSeason(DateTimeOffset now, Guid? id, SeasonSoFar? standings)
    {
        var next = ParlorEngine.Apply(State, decks, new UseSeason(now, id));
        return ReferenceEquals(next, State) ? this : new ParlorSession(next, decks, standings);
    }

    public override IReadOnlyList<Guid> SeatIds => State.Players.Select(p => p.SeatId).ToList();

    public override PartyStatus Status => State.Phase switch
    {
        ParlorPhase.Lobby => PartyStatus.Lobby,
        ParlorPhase.Playing => PartyStatus.InProgress,
        _ => PartyStatus.Finished,
    };

    /// <summary>People arrive all evening: whoever comes late plays from the next round.</summary>
    public override bool OpenToLatecomers => State.Phase != ParlorPhase.Finished;

    public override DateTimeOffset? NextDueAt => ParlorEngine.NextDueAt(State);
    public override int Moments => State.CuesMade;
    public override string ContentId => ParlorModule.ContentId;
    public override string Serialize() => GameJson.Serialize(State);
    public override object StageView(DateTimeOffset now) => ParlorProjector.Stage(State, now, season);
    public override object PlayerView(Guid seatId, DateTimeOffset now) => ParlorProjector.Player(State, seatId, now, season);
    public override GameSummary Describe(bool isHost) => new(ContentId, ParlorGames.Title, ParlorModule.ContentId, State.Players.Count, ParlorGames.MaxPlayers);
    public override string? PhotoUrl(Guid seatId) => State.FindPlayer(seatId)?.PhotoUrl;

    /// <summary>
    /// Records a round that has just been played (#194), adds the evening's scores to its season when it ends (#167), and
    /// remembers which of our cards this change dealt (#164), so the host's next evening starts with others. Only ours: a
    /// host's own deck is theirs to play as often as they like. All in the same save as the change itself, so they can't
    /// disagree with it.
    /// </summary>
    public override void OnSaving(AppDbContext db, Party party, GameSession previous)
    {
        var before = ((ParlorSession)previous).State;
        db.PlayRecords.AddRange(State.Notes.Skip(before.Notes.Count).Select(round => ButlerDidIt.Api.Insights.PlayRecords.ForParlor(round, party)));
        // The evening is over, or it was and the host has just said which season it's for. An evening where nothing was
        // played doesn't count as one.
        if (State is { Phase: ParlorPhase.Finished, SeasonId: { } seasonId, Round: > 0 } && season is not null && (before.Phase != ParlorPhase.Finished || before.SeasonId != seasonId))
            db.SeasonResults.AddRange(ParlorSeasons.ResultsOf(party, State, seasonId, season.Number));

        var dealt = State.Dealt - before.Dealt;
        if (dealt <= 0) return;
        var ours = decks.CardsFor(State.Rating).ToHashSet();
        foreach (var card in State.UsedPrompts.TakeLast(dealt).Where(ours.Contains)) db.SeenCards.Add(new SeenCardEntity { HostUserId = party.HostUserId, Text = card });
    }

    public override GameSession AddPlayer(DateTimeOffset now, Guid seatId, string name, bool isHost, bool isLocal) =>
        Apply(new AddParlorPlayer(now, seatId, name, isHost, isLocal));
    public override GameSession RemovePlayer(DateTimeOffset now, Guid seatId) => Apply(new RemoveParlorPlayer(now, seatId));
    public override GameSession SetPlayerPhoto(DateTimeOffset now, Guid seatId, string? url) => Apply(new SetParlorPlayerPhoto(now, seatId, url));
    public override GameSession Tick(DateTimeOffset now) => Apply(new ParlorTick(now));
    public override GameSession Forget(DateTimeOffset now, bool recapShared) => Apply(new ForgetKeepsakes(now, All: !recapShared));
}

/// <summary>Runs parlor commands through the platform's <see cref="PartyRuntime"/>, refusing parties of another kind.</summary>
public sealed class ParlorService(PartyRuntime runtime, AppDbContext db)
{
    /// <summary>Counts the evening for one of its host's seasons, or for none (null). Also afterwards: then its scores move with it.</summary>
    public Task UseSeasonAsync(Guid partyId, Guid? seasonId, CancellationToken ct = default) =>
        runtime.ChangeAsync(partyId, async (party, s, now) =>
        {
            if (s is not ParlorSession parlor) throw NotParlor();
            if (parlor.State.SeasonId == seasonId) return s;
            var standings = seasonId is not { } id ? null : await ParlorSeasons.BeforeAsync(db, id, party, ct) ?? throw new GameRuleException("Pick one of your own groups.");
            // Under the party's lock, and deleted by the same save that adds the new ones.
            db.SeasonResults.RemoveRange(await db.SeasonResults.Where(r => r.PartyId == partyId).ToListAsync(ct));
            return parlor.ForSeason(now, seasonId, standings);
        }, ct: ct);

    public Task ExecuteAsync(Guid partyId, Func<DateTimeOffset, ParlorCommand> command, CancellationToken ct = default) =>
        runtime.ExecuteAsync(partyId, (s, now) => s is ParlorSession parlor
            ? parlor.Apply(command(now))
            : throw NotParlor(), ct: ct);

    /// <summary>Only looks, so it doesn't take the party's lock: working out a hint shouldn't hold up anyone's move.</summary>
    public async Task<CardHint?> HintAsync(Guid partyId, Guid seatId, CancellationToken ct = default) =>
        (await runtime.LoadAsync(partyId, ct)).Session is ParlorSession parlor ? CardHints.For(parlor.State, seatId) : throw NotParlor();

    private static GameRuleException NotParlor() => new("That isn't part of this party's game.");
}

/// <summary>A game on the create page, the parlor games' own page (#194) and the settings. Everything in it is for everybody.</summary>
/// <param name="Aim">What winning looks like, and <paramref name="Steps"/>: what you do (<see cref="HowItGoes"/>).</param>
public sealed record ParlorGameSummary(string Id, string Title, string Icon, string Summary, int MinPlayers, int MaxPlayers, bool AdultsOnly, bool HasBots, bool HasNights, string Aim, IReadOnlyList<string> Steps)
{
    public static ParlorGameSummary Of(ParlorGame g)
    {
        var how = HowItGoes.ForThePage(g);
        return new(g.Id, g.Title, g.Icon, g.Summary, g.MinPlayers, g.MaxPlayers, g.AdultsOnly, g.HasBots, g.HasNights, how.Aim, how.Steps);
    }
}

public static class ParlorEndpoints
{
    public static void MapParlorEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/parlor-games", () => ParlorGames.All.Select(ParlorGameSummary.Of));
}
