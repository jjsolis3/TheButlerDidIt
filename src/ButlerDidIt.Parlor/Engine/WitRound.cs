using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum WitStage
{
    /// <summary>Everyone answers their own prompts, in secret.</summary>
    Writing,

    /// <summary>Two answers to one prompt are on the TV, without names, and the others vote.</summary>
    Voting,

    /// <summary>The votes are in: who wrote which, and how many laughs it got.</summary>
    Counted,

    Scores,
}

/// <summary>A round of Best Served Witty: a course per prompt, served one after the other once everyone has written.</summary>
public sealed class WitRound : IParlorRound
{
    public WitStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>In the order they're served. Who answers which was settled before they were shuffled.</summary>
    public List<WitCourse> Courses { get; set; } = [];

    /// <summary>The course on the TV, from 0. -1 while everyone is writing.</summary>
    public int Index { get; set; } = -1;

    /// <summary>Null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>A laugh for every vote.</summary>
    public Dictionary<Guid, int> Laughs { get; set; } = [];

    /// <summary>It stopped before the last course, because too few people were left to vote.</summary>
    public bool CutShort { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != WitStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == WitStage.Scores;

    /// <summary>Phones hand in what they have when the writing time is up. A vote only has to arrive, and a result waits for nothing.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage switch
    {
        WitStage.Writing => ParlorEngine.Grace,
        WitStage.Voting => TimeSpan.FromSeconds(1),
        _ => TimeSpan.Zero,
    };

    [JsonIgnore]
    public WitCourse? Now => Index >= 0 && Index < Courses.Count ? Courses[Index] : null;
}

public sealed class WitCourse
{
    public string Prompt { get; set; } = "";

    /// <summary>One per person who got the prompt, shuffled, so that the order says nothing about who wrote which.</summary>
    public List<WitAnswer> Answers { get; set; } = [];

    /// <summary>Who voted for which answer. No screen ever says.</summary>
    public Dictionary<Guid, int> Votes { get; set; } = [];

    /// <summary>Only one of them had an answer, so it got the laughs without a vote.</summary>
    public bool Uncontested { get; set; }
}

public sealed class WitAnswer
{
    public Guid SeatId { get; set; }

    /// <summary>They've handed it in, even if it's empty.</summary>
    public bool In { get; set; }

    /// <summary>Null when they had nothing to say.</summary>
    public string? Text { get; set; }
    public int Laughs { get; set; }
    public bool Hidden { get; set; }
}
