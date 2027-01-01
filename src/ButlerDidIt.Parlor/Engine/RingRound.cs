using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum RingStage
{
    /// <summary>Before the first question: everyone finds their bell.</summary>
    Ready,

    /// <summary>The question is going up on the TV, or all there, and the bells are open.</summary>
    Asking,

    /// <summary>Somebody rang, and has the answers on their phone.</summary>
    Answering,

    /// <summary>The answer is on the TV.</summary>
    Told,

    Scores,
}

/// <summary>A round of Ring for Service: its questions, the one that's on the TV, and everyone's tips.</summary>
public sealed class RingRound : IParlorRound
{
    public RingStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];
    public List<RingQuestion> Questions { get; set; } = [];

    /// <summary>The question on the TV, from 0. -1 before the first.</summary>
    public int Index { get; set; } = -1;

    /// <summary>When its first word went up. Every screen works out from this how far it has got.</summary>
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>Who has the answers on their phone.</summary>
    public Guid? RangBy { get; set; }

    /// <summary>How many of its words were up when they rang.</summary>
    public int Heard { get; set; }

    /// <summary>Wrong answers to this question, the first one first.</summary>
    public List<RingTry> Tries { get; set; } = [];

    /// <summary>Who said they don't know it.</summary>
    public List<Guid> Passed { get; set; } = [];

    /// <summary>Who got it, once it has been told. Null when nobody did.</summary>
    public Guid? GotBy { get; set; }

    /// <summary>Null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    public Dictionary<Guid, int> Tips { get; set; } = [];

    /// <summary>The right answer that needed the smallest part of its question, for the recap. Null when everyone waited for the end.</summary>
    public RingQuick? Quickest { get; set; }

    /// <summary>It stopped before the last question, because too few people were left.</summary>
    public bool CutShort { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != RingStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == RingStage.Scores;

    /// <summary>A ring or an answer made in time may still be on its way. Before and after a question there's nothing to wait for.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage is RingStage.Asking or RingStage.Answering ? TimeSpan.FromSeconds(1) : TimeSpan.Zero;

    [JsonIgnore]
    public RingQuestion? Now => Index >= 0 && Index < Questions.Count ? Questions[Index] : null;
}

public sealed class RingQuestion
{
    public string Text { get; set; } = "";

    /// <summary>The right one among the wrong ones, shuffled when the round was dealt.</summary>
    public List<string> Answers { get; set; } = [];
    public int Right { get; set; }

    /// <summary>A line about why, or what else is true, for after.</summary>
    public string? Note { get; set; }

    [JsonIgnore]
    public int Words => Text.Split(' ').Length;
}

/// <param name="Choice">What they picked. Null when their time ran out.</param>
public sealed record RingTry(Guid SeatId, int? Choice);

public sealed record RingQuick(Guid SeatId, string Question, int Heard, int Words);
