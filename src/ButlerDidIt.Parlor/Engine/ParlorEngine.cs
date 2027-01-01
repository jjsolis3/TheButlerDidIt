using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// The evening's rules as one pure function, like the other engines: (state, decks, command) → new state. No database,
/// clock or randomness. A command that breaks a rule throws <see cref="GameRuleException"/> with a message players can
/// read, and one that changes nothing returns the same instance.
///
/// This class has what every parlor game shares: who's here, starting a round and ending the evening. Each game's own
/// rules are in their own class (<see cref="DoodleRelay"/>), working on that game's round.
/// </summary>
public static class ParlorEngine
{
    /// <summary>
    /// A step stays open this long after its time is up. Phones hand in what they have when they see the time run out,
    /// and that has to get here first.
    /// </summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(4);

    public static ParlorState NewEvening(long seed, ContentRating rating) => new() { Seed = seed, Rating = rating };

    /// <summary>When the ticker should look again, or null while nothing is on the clock.</summary>
    public static DateTimeOffset? NextDueAt(ParlorState s) =>
        s.Phase == ParlorPhase.Playing && s.Relay is { Stage: RelayStage.Passing, Deadline: { } deadline } ? deadline + Grace : null;

    public static ParlorState Apply(ParlorState state, ParlorDecks decks, ParlorCommand command)
    {
        if (ChangesNothing(state, command)) return state;
        var s = GameJson.Deserialize<ParlorState>(GameJson.Serialize(state)); // a copy: the state passed in is never touched
        switch (command)
        {
            case AddParlorPlayer c: AddPlayer(s, c); break;
            case RemoveParlorPlayer c: RemovePlayer(s, c); break;
            case SetParlorPlayerPhoto c: (s.FindPlayer(c.SeatId) ?? throw new GameRuleException("You're not at this party.")).PhotoUrl = c.PhotoUrl; break;
            case StartRound c: Start(s, decks, c); break;
            case EndEvening: End(s); break;
            case ParlorTick c: DoodleRelay.CloseStep(s.Relay!, s, c.Now); break;
            case HandInPage c: DoodleRelay.HandIn(Round(s), s, c); break;
            case CallTime c: Round(s).Deadline = c.Now; break;
            case TurnPage c: DoodleRelay.Turn(Round(s), c); break;
            case PickFavorite c: DoodleRelay.Pick(Round(s), s, c); break;
            case HidePage c: DoodleRelay.Hide(Round(s), c); break;
            default: throw new GameRuleException($"Unknown command {command.GetType().Name}.");
        }
        s.Version++;
        return s;
    }

    /// <summary>
    /// Ticks with nothing due, and taps that arrive too late to mean anything: a page for a step that's closed, a page
    /// already handed in or already turned. Phones and the clock race each other all the time, so these aren't mistakes.
    /// </summary>
    private static bool ChangesNothing(ParlorState s, ParlorCommand command) => command switch
    {
        ParlorTick c => NextDueAt(s) is not { } due || c.Now < due,
        HandInPage c => s.Relay is not { Stage: RelayStage.Passing } r || c.Round != s.Round || c.Step != r.Step || DoodleRelay.HasHandedIn(r, c.SeatId),
        CallTime c => s.Relay is not { Stage: RelayStage.Passing } r || r.Deadline <= c.Now,
        TurnPage c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Pad != r.OpenPad || c.Shown != r.Shown,
        PickFavorite c => s.Relay is not { Stage: RelayStage.Reveal } r || c.Pad != r.OpenPad || r.Pads[c.Pad].Favorite is not null,
        _ => false,
    };

    private static RelayRound Round(ParlorState s) => s.Relay ?? throw new GameRuleException("There's no round going.");

    /// <summary>Welcome at any time: someone who comes late plays from the next round.</summary>
    private static void AddPlayer(ParlorState s, AddParlorPlayer c)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is over.");
        if (c.IsLocal) throw new GameRuleException("Parlor games need everyone on their own phone.");
        if (s.Players.Count >= ParlorGames.MaxPlayers) throw new GameRuleException($"Parlor games are for at most {ParlorGames.MaxPlayers} players.");
        var name = c.Name.Trim();
        if (name.Length is 0 or > 40) throw new GameRuleException("Pick a name of 1–40 characters.");
        s.Players.Add(new ParlorPlayer { SeatId = c.SeatId, Name = name, IsHost = c.IsHost });
    }

    private static void RemovePlayer(ParlorState s, RemoveParlorPlayer c)
    {
        s.Players.RemoveAll(p => p.SeatId == c.SeatId);
        // The others shouldn't wait for someone who's gone.
        if (s.Relay is { Stage: RelayStage.Passing } round) DoodleRelay.SkipTheGone(round, s, c.Now);
    }

    private static void Start(ParlorState s, ParlorDecks decks, StartRound c)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is over.");
        if (!s.BetweenRounds) throw new GameRuleException("Finish this round first.");
        var game = ParlorGames.Find(c.GameId) ?? throw new GameRuleException("Pick a game to play.");
        if (!Enum.IsDefined(c.Pace)) throw new GameRuleException("Pick how long everyone gets.");
        if (s.Players.Count < game.MinPlayers) throw new GameRuleException($"{game.Title} needs at least {game.MinPlayers} players.");

        s.Phase = ParlorPhase.Playing;
        s.GameId = game.Id;
        s.Pace = c.Pace;
        s.Round++;
        // Each round deals its own way, and always the same way for the same party: a reloaded game can't change its prompts.
        s.Relay = DoodleRelay.Deal(s, decks, new SeededRandom(s.Seed + 7919L * s.Round), c.Now);
    }

    private static void End(ParlorState s)
    {
        if (s.Phase == ParlorPhase.Finished) throw new GameRuleException("This evening is already over.");
        s.Phase = ParlorPhase.Finished;
        s.Relay = null; // the drawings have done their job, and nothing shows them any more
    }
}
