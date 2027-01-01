using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum PinchStage
{
    /// <summary>A question is up, and everyone makes up an answer to it.</summary>
    Writing,

    /// <summary>All the answers are up with the true one among them, and everyone picks the one they believe.</summary>
    Picking,

    /// <summary>Which one was true, who made up the others, and who fell for what.</summary>
    Told,

    Scores,
}

/// <summary>A round of A Pinch of Truth: a few questions, one after the other.</summary>
public sealed class PinchRound : IParlorRound
{
    public PinchStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];
    public List<PinchQuestion> Questions { get; set; } = [];

    /// <summary>The question on the TV, from 0.</summary>
    public int Index { get; set; }

    /// <summary>Null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What everyone has made up for this question. Null: nothing came to mind.</summary>
    public Dictionary<Guid, string?> Written { get; set; } = [];

    /// <summary>What there is to pick from, shuffled, so that the order says nothing.</summary>
    public List<PinchOption> Options { get; set; } = [];

    /// <summary>Who believes which of them.</summary>
    public Dictionary<Guid, int> Picks { get; set; } = [];

    /// <summary>Everyone's pinches of salt so far: two for finding the truth, and one for everybody who fell for theirs.</summary>
    public Dictionary<Guid, int> Pinches { get; set; } = [];

    /// <summary>How often each of them found the truth.</summary>
    public Dictionary<Guid, int> Found { get; set; } = [];

    /// <summary>How many people each of them has fooled.</summary>
    public Dictionary<Guid, int> Fooled { get; set; } = [];

    /// <summary>The ones somebody fell for, for the recap.</summary>
    public List<PinchFib> Fibs { get; set; } = [];

    /// <summary>It stopped before the last question, because there weren't two people left.</summary>
    public bool CutShort { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != PinchStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == PinchStage.Scores;

    /// <summary>Phones hand in what's typed or picked when the time runs out. A result waits for nothing.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage == PinchStage.Told ? TimeSpan.Zero : ParlorEngine.Grace;

    [JsonIgnore]
    public PinchQuestion Now => Questions[Math.Min(Index, Questions.Count - 1)];
}

/// <param name="Also">Other ways to say the true answer.</param>
/// <param name="Wrong">The house's own false answers, for when the guests don't come up with enough.</param>
public sealed record PinchQuestion(string Question, string Answer, IReadOnlyList<string> Also, IReadOnlyList<string> Wrong, string? Note);

public sealed class PinchOption
{
    public string Text { get; set; } = "";

    /// <summary>Who made it up: more than one when they had the same idea. Nobody for the truth, or for one of the house's own.</summary>
    public List<Guid> By { get; set; } = [];
    public bool True { get; set; }
    public bool Hidden { get; set; }
}

public sealed record PinchFib(string Question, string Text, List<Guid> By, int Fooled, int Option, int Index)
{
    public bool Hidden { get; set; }
}
