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

    public Task<GameSession> LoadAsync(AppDbContext db, Party party, CancellationToken ct) =>
        Task.FromResult<GameSession>(new ParlorSession(GameJson.Deserialize<ParlorState>(party.State), catalog.Decks));
}

public sealed class ParlorSession(ParlorState state, ParlorDecks decks) : GameSession
{
    public ParlorState State { get; } = state;

    /// <summary>The session after a command. The same instance when the engine changed nothing (an idle tick, a tap that came too late).</summary>
    public ParlorSession Apply(ParlorCommand command)
    {
        var next = ParlorEngine.Apply(State, decks, command);
        return ReferenceEquals(next, State) ? this : new ParlorSession(next, decks);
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
    public override string ContentId => ParlorModule.ContentId;
    public override string Serialize() => GameJson.Serialize(State);
    public override object StageView(DateTimeOffset now) => ParlorProjector.Stage(State, now);
    public override object PlayerView(Guid seatId, DateTimeOffset now) => ParlorProjector.Player(State, seatId, now);
    public override GameSummary Describe(bool isHost) => new(ContentId, ParlorGames.Title, ParlorModule.ContentId, State.Players.Count, ParlorGames.MaxPlayers);
    public override string? PhotoUrl(Guid seatId) => State.FindPlayer(seatId)?.PhotoUrl;

    /// <summary>
    /// Remembers which of our cards this change dealt (#164), in the same save, so the host's next evening starts with
    /// others. Only ours: a host's own deck is theirs to play as often as they like.
    /// </summary>
    public override void OnSaving(AppDbContext db, Party party, GameSession previous)
    {
        var dealt = State.Dealt - ((ParlorSession)previous).State.Dealt;
        if (dealt <= 0) return;
        var ours = decks.CardsFor(State.Rating).ToHashSet();
        foreach (var card in State.UsedPrompts.TakeLast(dealt).Where(ours.Contains)) db.SeenCards.Add(new SeenCardEntity { HostUserId = party.HostUserId, Text = card });
    }

    public override GameSession AddPlayer(DateTimeOffset now, Guid seatId, string name, bool isHost, bool isLocal) =>
        Apply(new AddParlorPlayer(now, seatId, name, isHost, isLocal));
    public override GameSession RemovePlayer(DateTimeOffset now, Guid seatId) => Apply(new RemoveParlorPlayer(now, seatId));
    public override GameSession SetPlayerPhoto(DateTimeOffset now, Guid seatId, string? url) => Apply(new SetParlorPlayerPhoto(now, seatId, url));
    public override GameSession Tick(DateTimeOffset now) => Apply(new ParlorTick(now));
}

/// <summary>Runs parlor commands through the platform's <see cref="PartyRuntime"/>, refusing parties of another kind.</summary>
public sealed class ParlorService(PartyRuntime runtime)
{
    public Task ExecuteAsync(Guid partyId, Func<DateTimeOffset, ParlorCommand> command, CancellationToken ct = default) =>
        runtime.ExecuteAsync(partyId, (s, now) => s is ParlorSession parlor
            ? parlor.Apply(command(now))
            : throw new GameRuleException("That isn't part of this party's game."), ct: ct);
}

/// <summary>A game on the create page.</summary>
public sealed record ParlorGameSummary(string Id, string Title, string Icon, string Summary, int MinPlayers, int MaxPlayers, bool AdultsOnly);

public static class ParlorEndpoints
{
    public static void MapParlorEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/parlor-games", () => ParlorGames.All.Select(g => new ParlorGameSummary(g.Id, g.Title, g.Icon, g.Summary, g.MinPlayers, g.MaxPlayers, g.AdultsOnly)));
}
