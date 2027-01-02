using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum CheatStage
{
    /// <summary>Somebody is up: put cards down, and say what they are.</summary>
    Playing,

    /// <summary>The cards are down. Does anybody doubt it?</summary>
    Doubting,

    /// <summary>Somebody did, and the cards have been turned over.</summary>
    Turned,

    /// <summary>Somebody is out of cards, or it has been long enough. What everyone has left is counted.</summary>
    HandOver,

    /// <summary>The last hand is done.</summary>
    Scores,
}

/// <summary>A game of Cheat (#181): get rid of your cards, whatever you say they are.</summary>
public sealed class CheatRound : ICardGame
{
    public CheatStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>Which hand this is, from 1.</summary>
    public int Hand { get; set; }
    public int? Hands { get; set; }
    public bool LastCalled { get; set; }
    public TableBreak? Break { get; set; }
    public bool Hints { get; set; } = true;

    /// <summary>Everyone at the table, in the order they sit, clockwise.</summary>
    public List<CardHolder> Players { get; set; } = [];

    /// <summary>Who began this hand. The next begins with their neighbor.</summary>
    public Guid Began { get; set; }

    public int Packs { get; set; } = 1;

    /// <summary>What the cards are supposed to be: aces (14), then twos, and after the kings aces again.</summary>
    public int Rank { get; set; }

    /// <summary>The cards on the table, face down, with who put them there. A secret, except for how many there are.</summary>
    public List<CheatCard> Pile { get; set; } = [];

    /// <summary>What was put down last and hasn't joined the pile yet: it can still be doubted.</summary>
    public CheatClaim? Claim { get; set; }

    /// <summary>Who's up, or whose cards it's about. Null once the hand is over.</summary>
    public Guid? Up { get; set; }

    /// <summary>Goes up with every player who's up. Every tap says which one it's for, so a late one can't count for the next.</summary>
    public int Turn { get; set; }

    /// <summary>How many have had their turn in this hand.</summary>
    public int Turns { get; set; }

    /// <summary>Who got rid of everything in this hand, once it's over. Null when it had gone on for long enough.</summary>
    public Guid? WentOut { get; set; }

    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What the game was worth to the evening, once it's over.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    /// <summary>
    /// How often each has been caught, and has caught somebody else, in the whole game. Everybody has seen it. For the recap,
    /// and for whether to believe them the next time.
    /// </summary>
    public Dictionary<Guid, int> Caught { get; set; } = [];
    public Dictionary<Guid, int> Catches { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != CheatStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == CheatStage.Scores;

    [JsonIgnore]
    public bool IsLastHand => LastCalled || Hand >= Hands || Players.Count < 2;

    [JsonIgnore]
    public bool HandIsOver => Stage == CheatStage.HandOver;

    public void CallOff() => (Stage, Up, Claim, Deadline) = (CheatStage.Scores, null, null, null);

    [JsonIgnore]
    public TimeSpan Grace => Stage == CheatStage.Playing && Bots.IsBot(this, Up) ? TimeSpan.Zero : TimeSpan.FromSeconds(1);
}

public sealed record CheatCard(Guid SeatId, string Card);

public sealed class CheatClaim
{
    public Guid SeatId { get; set; }

    /// <summary>What they say they are.</summary>
    public int Rank { get; set; }

    /// <summary>What they really are. Nobody else's business, unless somebody doubts it.</summary>
    public List<string> Cards { get; set; } = [];

    /// <summary>Who let it go. Whoever doubts it needs no list: the first one ends it.</summary>
    public List<Guid> Believed { get; set; } = [];

    /// <summary>Who doubted it, once somebody has.</summary>
    public Guid? By { get; set; }

    /// <summary>Who took the pile then, and how many cards that was.</summary>
    public Guid? Took { get; set; }
    public int TookCards { get; set; }

    [JsonIgnore]
    public bool IsTrue => Cards.All(c => Engine.Cards.Rank(c) == Rank);
}
