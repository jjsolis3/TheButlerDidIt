using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum EightsStage
{
    /// <summary>Somebody is up: lay a card, or draw one.</summary>
    Playing,

    /// <summary>Somebody is out of cards, or nobody can go on. What everyone has left is on the table.</summary>
    HandOver,

    /// <summary>The last hand is done.</summary>
    Scores,
}

public enum EightsMove { Laid, Drew, Passed }

/// <summary>A game of Crazy Eights (#181): a few hands, and the fewest points against you wins.</summary>
public sealed class EightsRound : ICardGame
{
    public EightsStage Stage { get; set; }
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

    /// <summary>The cards that have been laid, the one that counts last.</summary>
    public List<string> Pile { get; set; } = [];

    /// <summary>The cards to draw from, the next one last. A secret, except for how many there are.</summary>
    public List<string> Stock { get; set; } = [];

    /// <summary>What whoever laid the eight on top asked for, or null when there's no eight on top.</summary>
    public char? Asked { get; set; }

    /// <summary>Who's up, or null once the hand is over.</summary>
    public Guid? Up { get; set; }

    /// <summary>Goes up with every move. Every tap says which one it's for, so a double tap counts once.</summary>
    public int Turn { get; set; }

    /// <summary>What whoever is up has just drawn. They can still lay a card, and not draw another.</summary>
    public string? Drawn { get; set; }

    /// <summary>What happened last, for the TV.</summary>
    public EightsPlay? Last { get; set; }

    /// <summary>How many in a row could neither lay nor draw. When that's everybody, the hand is over.</summary>
    public int Stuck { get; set; }

    /// <summary>How often the pile has become the stock again.</summary>
    public int Shuffles { get; set; }

    /// <summary>Who got rid of everything in this hand, once it's over. Null when nobody could go on.</summary>
    public Guid? WentOut { get; set; }

    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What the game was worth to the evening, once it's over.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != EightsStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == EightsStage.Scores;

    [JsonIgnore]
    public bool IsLastHand => LastCalled || Hand >= Hands || Players.Count < 2;

    [JsonIgnore]
    public bool HandIsOver => Stage == EightsStage.HandOver;

    public void CallOff() => (Stage, Up, Deadline) = (EightsStage.Scores, null, null);

    [JsonIgnore]
    public TimeSpan Grace => Bots.IsBot(this, Up) ? TimeSpan.Zero : TimeSpan.FromSeconds(1);
}

/// <param name="Card">What they laid. Never what they drew: that's their own business.</param>
public sealed record EightsPlay(Guid SeatId, EightsMove Move, string? Card = null);
