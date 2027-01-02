using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>Who gets to answer.</summary>
public enum RingStyle
{
    /// <summary>Everybody answers every question, and the fastest right answers are worth the most.</summary>
    Everyone,

    /// <summary>Every phone is a bell, and only the first to ring answers.</summary>
    FirstToRing,
}

public enum RingStage
{
    /// <summary>Before the first question: everyone finds their bell.</summary>
    Ready,

    /// <summary>The question is on the TV, and the bells are open, or the answers as soon as everyone has read it.</summary>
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

    /// <summary>A round that was saved before there was a choice was played with bells.</summary>
    public RingStyle Style { get; set; } = RingStyle.FirstToRing;
    public List<RoundSeat> Seats { get; set; } = [];
    public List<RingQuestion> Questions { get; set; } = [];

    /// <summary>The question on the TV, from 0. -1 before the first.</summary>
    public int Index { get; set; } = -1;

    /// <summary>When its first word went up. Every screen works out from this how far it has got.</summary>
    public DateTimeOffset AskedAt { get; set; }

    /// <summary>When everyone answers: what they picked and how long it took them, in the order it came in.</summary>
    public List<RingPick> Picks { get; set; } = [];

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

    /// <summary>
    /// For the recap: the right answer that needed the smallest part of its question, or the one that took the least time
    /// when everyone answers. Null when there's nothing to tell.
    /// </summary>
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

/// <param name="Ms">How long they took, from when the answers were open for them.</param>
/// <param name="Tips">What it was worth. Nobody hears about it before the answer is told.</param>
public sealed record RingPick(Guid SeatId, int Choice, int Ms, int Tips);

/// <param name="Ms">When everyone answers: how long it took. Null for a ring.</param>
public sealed record RingQuick(Guid SeatId, string Question, int Heard, int Words, int? Ms = null);
