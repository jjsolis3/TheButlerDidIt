using System.Text.Json.Serialization;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

public enum BetweenStage
{
    /// <summary>Everyone writes clues for their own hidden points, in secret.</summary>
    Writing,

    /// <summary>A clue is on the TV, and the others put a marker where they think the point is.</summary>
    Placing,

    /// <summary>Where the point really was, and everybody's markers.</summary>
    Shown,

    Scores,
}

/// <summary>A round of Somewhere Between: a turn per clue, all written before the first one is shown.</summary>
public sealed class BetweenRound : IParlorRound
{
    public BetweenStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>In the order they're shown.</summary>
    public List<BetweenTurn> Turns { get; set; } = [];

    /// <summary>The turn on the TV, from 0. -1 while everyone is writing.</summary>
    public int Index { get; set; } = -1;

    /// <summary>Null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>It started with two, who work together: what counts is how close they get, and not who gets closer.</summary>
    public bool Together { get; set; }

    /// <summary>What everyone has collected, from their markers and for their clues.</summary>
    public Dictionary<Guid, int> Marks { get; set; } = [];

    /// <summary>It stopped before the last turn, because there weren't two people left.</summary>
    public bool CutShort { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != BetweenStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == BetweenStage.Scores;

    /// <summary>Phones hand in the clue or the marker they have when the time runs out. A result waits for nothing.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage == BetweenStage.Shown ? TimeSpan.Zero : ParlorEngine.Grace;

    [JsonIgnore]
    public BetweenTurn? Now => Index >= 0 && Index < Turns.Count ? Turns[Index] : null;
}

public sealed class BetweenTurn
{
    public Guid SeatId { get; set; }
    public Scale Scale { get; set; } = new("", "");

    /// <summary>Where it is, from 0 (all the way to the left) to 100.</summary>
    public int Point { get; set; }

    /// <summary>They've handed it in, even if it's empty.</summary>
    public bool In { get; set; }

    /// <summary>Null when they had nothing to say. Then the turn isn't played.</summary>
    public string? Clue { get; set; }
    public bool Hidden { get; set; }

    /// <summary>Where the others think it is.</summary>
    public Dictionary<Guid, int> Markers { get; set; } = [];

    /// <summary>Once it's shown: what the clue was worth to whoever gave it.</summary>
    public int ForClue { get; set; }
}
