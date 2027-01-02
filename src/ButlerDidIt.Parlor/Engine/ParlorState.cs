using System.Text.Json.Serialization;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

public enum ParlorPhase
{
    /// <summary>Nobody has played a round yet.</summary>
    Lobby,

    /// <summary>The evening is on: a round is being played, or one has just ended.</summary>
    Playing,

    /// <summary>The host ended the evening.</summary>
    Finished,
}

/// <summary>How long people get.</summary>
public enum Pace
{
    Normal,
    Quick,
    Relaxed,

    /// <summary>No clock at all, for younger players: a round moves on when everyone's done, or when the host says so.</summary>
    NoClock,
}

/// <summary>
/// One evening of parlor games. Players join once; each round is one game, and scores add up across them.
/// Each game keeps its current round in its own property (only one is set at a time), so a new game adds a
/// property and its rules, and nothing that's already here changes.
/// </summary>
public sealed class ParlorState
{
    public int Version { get; set; }
    public ParlorPhase Phase { get; set; }

    /// <summary>Which of our decks the prompts come from.</summary>
    public ContentRating Rating { get; set; }

    /// <summary>
    /// The host's own deck (#164), dealt before ours, or null. A copy: changing or deleting the deck later can't change
    /// an evening that's under way.
    /// </summary>
    public PersonalDeck? Deck { get; set; }

    /// <summary>Everything dealt comes from this and the round's number. Picked by the server when the party is made.</summary>
    public long Seed { get; set; }

    public List<ParlorPlayer> Players { get; set; } = [];

    /// <summary>Rounds started this evening, whichever game.</summary>
    public int Round { get; set; }

    /// <summary>When the round was dealt.</summary>
    public DateTimeOffset? BeganAt { get; set; }

    /// <summary>The game being played, or the last one. Null before the first round.</summary>
    public string? GameId { get; set; }
    public Pace Pace { get; set; }

    /// <summary>
    /// Prompts this host's parties have had, the longest ago first: what earlier evenings saw (#164), then tonight's. A
    /// prompt comes up again only when there's nothing newer.
    /// </summary>
    public List<string> UsedPrompts { get; set; } = [];

    /// <summary>How many have been dealt tonight. They're the last ones in <see cref="UsedPrompts"/>.</summary>
    public int Dealt { get; set; }

    /// <summary>
    /// The game the host has picked, while everybody reads how it goes (#191). It isn't dealt yet: there's no clock, and
    /// nobody has a secret. The round before it stays as it was, in case the host picks something else after all.
    /// </summary>
    public RulesUp? Rules { get; set; }

    /// <summary>What has been explained or played tonight (<see cref="HowItGoes.Key"/>): nobody reads that again.</summary>
    public List<string> Explained { get; set; } = [];

    /// <summary>Doodle Relay's round.</summary>
    public RelayRound? Relay { get; set; }

    /// <summary>Flock Together's round.</summary>
    public FlockRound? Flock { get; set; }

    /// <summary>Blend In's round.</summary>
    public BlendRound? Blend { get; set; }

    /// <summary>Slip-Up's round.</summary>
    public SlipRound? Slip { get; set; }

    /// <summary>Mind the Butler's round.</summary>
    public ButlerRound? Butler { get; set; }

    /// <summary>Everyone who has given the clues in it tonight, once for each time, so that it gets round.</summary>
    public List<Guid> GaveClues { get; set; } = [];

    /// <summary>Blackjack's game.</summary>
    public BlackjackRound? Blackjack { get; set; }

    /// <summary>Poker's game.</summary>
    public PokerRound? Poker { get; set; }

    /// <summary>Ring for Service's round.</summary>
    public RingRound? Ring { get; set; }

    /// <summary>Best Served Witty's round.</summary>
    public WitRound? Wit { get; set; }

    /// <summary>Nobody Leaves This House's game.</summary>
    public HouseRound? House { get; set; }

    /// <summary>A Pinch of Truth's questions.</summary>
    public PinchRound? Pinch { get; set; }

    /// <summary>Somewhere Between's lines and clues.</summary>
    public BetweenRound? Between { get; set; }

    /// <summary>Crazy Eights' game.</summary>
    public EightsRound? Eights { get; set; }

    /// <summary>Cheat's game.</summary>
    public CheatRound? Cheat { get; set; }

    /// <summary>Who decides what comes next (#196), with the vote that's on or has just been counted, and the line-up.</summary>
    public NextBy NextBy { get; set; }
    public GameVote? Vote { get; set; }
    public int VotesHeld { get; set; }
    public EveningPlan? Plan { get; set; }

    /// <summary>What people have done so far in the round that's going (#196).</summary>
    public Tally Tally { get; set; } = new();

    /// <summary>What everybody went home with, once the evening is over.</summary>
    public List<EveningTitle> Titles { get; set; } = [];

    /// <summary>The rounds played so far, for the recap (#167).</summary>
    public List<RoundNote> Notes { get; set; } = [];

    /// <summary>Drawings and answers worth keeping, for the recap. The oldest first.</summary>
    public List<Keepsake> Keepsakes { get; set; } = [];
    public int KeepsakesMade { get; set; }

    /// <summary>
    /// Which of the host's seasons tonight's scores count for, or null. The standings themselves aren't the engine's: they
    /// go on from one evening to the next, and this is only one evening.
    /// </summary>
    public Guid? SeasonId { get; set; }

    /// <summary>The butler (#168), the moments it was given, and what it said.</summary>
    public AiHost AiHost { get; set; } = new();
    public List<HostCue> Cues { get; set; } = [];
    public int CuesMade { get; set; }

    /// <summary>The round being played or just finished, whichever game it is.</summary>
    [JsonIgnore]
    public IParlorRound? Current => new IParlorRound?[] { Relay, Flock, Blend, Slip, Butler, Blackjack, Poker, Ring, Wit, House, Pinch, Between, Eights, Cheat }.FirstOrDefault(r => r is not null);

    /// <summary>Puts the last round away. What people drew, wrote and voted has done its job, and nothing shows it any more.</summary>
    public void ClearRound()
    {
        (Relay, Flock, Blend, Slip, Butler) = (null, null, null, null, null);
        (Blackjack, Poker, Ring, Wit, House, Pinch, Between) = (null, null, null, null, null, null, null);
        (Eights, Cheat) = (null, null);
    }

    /// <summary>The same evening without its last round, for the screens: while people read about the next game, the old one is out of the way.</summary>
    internal ParlorState WithoutRound()
    {
        var copy = (ParlorState)MemberwiseClone();
        copy.ClearRound(); // only the copy's: the rounds themselves aren't touched
        return copy;
    }

    public ParlorPlayer? FindPlayer(Guid seatId) => Players.FirstOrDefault(p => p.SeatId == seatId);

    /// <summary>Everyone to deal this round to: all the players, but for anyone the host is going on without.</summary>
    [JsonIgnore]
    public IEnumerable<ParlorPlayer> ToDeal => Players.Where(p => p.SatOut != Round);

    /// <summary>
    /// Somebody the round can still count on: they haven't left the party, and the host isn't going on without them.
    /// Otherwise null, and then nothing waits for them, and the round gives them nothing.
    /// </summary>
    public ParlorPlayer? FindPlaying(Guid seatId) => FindPlayer(seatId) is { } p && p.SatOut != Round ? p : null;

    /// <summary>A new round can start: in the lobby, or once the last one is scored. Not while people read about the next.</summary>
    [JsonIgnore]
    public bool BetweenRounds => Phase != ParlorPhase.Finished && Rules is null && Current is null or { IsOver: true };
}

/// <summary>A round that's about to begin: what the host chose for it, and who has read how it goes.</summary>
public sealed class RulesUp
{
    public string GameId { get; set; } = "";
    public Pace Pace { get; set; }
    public CardTable? Table { get; set; }
    public RingStyle Bells { get; set; }

    /// <summary>Who sits it out because their phone is away. Somebody who comes back in time to read along is in again.</summary>
    public List<Guid> Without { get; set; } = [];
    public List<Guid> Ready { get; set; } = [];
}

public sealed class ParlorPlayer
{
    public Guid SeatId { get; set; }
    public string Name { get; set; } = "";
    public bool IsHost { get; set; }
    public string? PhotoUrl { get; set; }

    /// <summary>Points so far this evening.</summary>
    public int Score { get; set; }

    /// <summary>What they had when this round began, so the round's winners can be told.</summary>
    public int ScoreBefore { get; set; }

    /// <summary>
    /// The last round that was played without them, because their phone was away. They keep their seat and their points,
    /// and they're in again from the next one.
    /// </summary>
    public int SatOut { get; set; }
}

/// <summary>Someone playing a round. The name is kept, so what they did still has it if they leave.</summary>
public sealed record RoundSeat(Guid SeatId, string Name)
{
    /// <summary>Nobody sits here: the app plays for this chair (<see cref="Bots"/>). Only in the card games.</summary>
    public bool IsBot { get; init; }
}

/// <summary>What the evening needs to know about any game's round: who's in it, its clock, and whether it's over.</summary>
public interface IParlorRound
{
    List<RoundSeat> Seats { get; }

    /// <summary>People are working on something on their phones, until the clock runs out or everyone's done.</summary>
    bool IsOpen { get; }

    /// <summary>When their time is up, or null without a clock.</summary>
    DateTimeOffset? Deadline { get; set; }

    bool IsOver { get; }

    /// <summary>How long after the deadline it still waits: by default, long enough for phones to hand in what they have.</summary>
    TimeSpan Grace => ParlorEngine.Grace;
}

/// <summary>
/// What the card games share: they're played in hands, somebody decides when it's been enough (#173), and the app can play
/// for empty chairs (#181).
/// </summary>
public interface ICardGame : IParlorRound
{
    int Hand { get; }

    /// <summary>This hand has been played, and everyone is looking at how it went.</summary>
    bool HandIsOver { get; }

    /// <summary>How many hands the host picked, or null to keep playing until they say so.</summary>
    int? Hands { get; }

    /// <summary>The host has said that this hand is the last.</summary>
    bool LastCalled { get; set; }

    /// <summary>The scores come after this one.</summary>
    bool IsLastHand { get; }

    /// <summary>Players can ask for help with their next move (#175).</summary>
    bool Hints { get; }

    /// <summary>It ends here, without scores: there's nobody left at the table.</summary>
    void CallOff();

    /// <summary>A break, asked for or going on (#196). No clock runs during one.</summary>
    TableBreak? Break { get; set; }

    /// <summary>A night of it (#196), where people come and go: nobody who steps away loses their chair.</summary>
    bool IsNight => false;

    /// <summary>At a night: who has stepped away, and isn't waited for.</summary>
    bool IsResting(Guid seatId) => false;
}

// ---------------------------------------------------------------- Doodle Relay

public enum RelayStage
{
    /// <summary>Everyone draws or guesses at once, each on a different pad.</summary>
    Passing,

    /// <summary>The pads are opened on the TV, one page at a time.</summary>
    Reveal,

    /// <summary>Every pad has been opened.</summary>
    Scores,
}

/// <summary>
/// One round of Doodle Relay. There's a pad per player, and pad <c>i</c> starts with player <c>i</c>. In step 1
/// everyone works on their own; then every pad moves one player along, so in step <c>s</c> pad <c>i</c> is with
/// player <c>i + s − 1</c>, and nobody ever gets the same pad twice.
/// </summary>
public sealed class RelayRound : IParlorRound
{
    public RelayStage Stage { get; set; }

    /// <summary>The players in this round, in passing order.</summary>
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>One per seat, in the same order.</summary>
    public List<RelayPad> Pads { get; set; } = [];

    /// <summary>The step being played, from 1.</summary>
    public int Step { get; set; } = 1;
    public int Steps { get; set; }

    /// <summary>When this step's time is up, or null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>In the reveal: the pad on the TV, and how many of its pages have been turned.</summary>
    public int OpenPad { get; set; }
    public int Shown { get; set; }

    /// <summary>What everyone's stars were worth to the evening, once it's over.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage == RelayStage.Passing;

    [JsonIgnore]
    public bool IsOver => Stage == RelayStage.Scores;
}

public sealed class RelayPad
{
    /// <summary>The secret phrase it started with.</summary>
    public string Phrase { get; set; } = "";

    public List<RelayPage> Pages { get; set; } = [];

    /// <summary>The page its first player liked best, once they've picked.</summary>
    public int? Favorite { get; set; }

    /// <summary>Who has voted on the guesses (#174), and which ones they let count. Nobody's vote is shown to anyone else.</summary>
    public Dictionary<Guid, List<int>> Votes { get; set; } = [];

    /// <summary>The votes are in, and each guess says whether it was right.</summary>
    public bool Counted { get; set; }
}

public enum PageKind
{
    Drawing,
    Guess,

    /// <summary>Nothing handed in: time ran out, or the player had left. The next player works from the page before.</summary>
    Blank,
}

public sealed class RelayPage
{
    public Guid SeatId { get; set; }
    public PageKind Kind { get; set; }
    public Drawing? Drawing { get; set; }
    public string? Text { get; set; }

    /// <summary>A guess: whether it was right, once the votes are counted.</summary>
    public bool? Right { get; set; }

    /// <summary>The host hid it from the screens: a picture that isn't right for this party.</summary>
    public bool Hidden { get; set; }
}

// ---------------------------------------------------------------- Flock Together

public enum FlockStage
{
    /// <summary>Everyone answers the question on their phone.</summary>
    Answering,

    /// <summary>The answers are on the TV in flocks, and the host puts together the ones that mean the same.</summary>
    Sorting,

    /// <summary>The flocks are counted: who earned a feather, and who has the Odd Duck.</summary>
    Counted,

    /// <summary>Every question has been played.</summary>
    Scores,
}

/// <summary>One round of Flock Together: a few questions, a feather for everyone in the biggest flock each time, and one Odd Duck.</summary>
public sealed class FlockRound : IParlorRound
{
    public FlockStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];
    public List<string> Questions { get; set; } = [];

    /// <summary>The question being played, from 0.</summary>
    public int Index { get; set; }
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What everyone said to this question. Nobody sees another's until it closes.</summary>
    public List<FlockAnswer> Answers { get; set; } = [];

    /// <summary>Feathers so far this round, by seat.</summary>
    public Dictionary<Guid, int> Feathers { get; set; } = [];

    /// <summary>Who has the Odd Duck. They can't win the round while they do.</summary>
    public Guid? Duck { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    /// <summary>The answers that earned the Odd Duck, for the recap. Each was on the TV, with its name.</summary>
    public List<OddAnswer> Odd { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage == FlockStage.Answering;

    [JsonIgnore]
    public bool IsOver => Stage == FlockStage.Scores;
}

public sealed record OddAnswer(string Question, string By, string Text);

public sealed class FlockAnswer
{
    public Guid SeatId { get; set; }

    /// <summary>As they typed it.</summary>
    public string Text { get; set; } = "";

    /// <summary>Which flock it's in, once the question has closed. Answers with the same number count as the same.</summary>
    public int Flock { get; set; }

    /// <summary>The host hid it from the screens.</summary>
    public bool Hidden { get; set; }
}
