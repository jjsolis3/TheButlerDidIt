using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum HouseStage
{
    /// <summary>Before the first night: the TV says how it goes, and everyone reads who they are.</summary>
    Briefing,

    /// <summary>Everyone taps a name on their phone. What it does depends on who they are.</summary>
    Night,

    /// <summary>What happened in the night is on the TV. They talk it over, and vote.</summary>
    Day,

    /// <summary>Who voted for whom, and who goes to the cellar for it.</summary>
    Verdict,

    Scores,
}

public enum HousePart
{
    Guest,

    /// <summary>Takes the silver, and locks up whoever they tap.</summary>
    Culprit,

    /// <summary>Learns whether the one they tap is a culprit.</summary>
    Inspector,

    /// <summary>Keeps the one they tap out of the cellar.</summary>
    Housekeeper,
}

public enum HouseOutcome
{
    /// <summary>Every culprit is in the cellar.</summary>
    Caught,

    /// <summary>The culprits are as many as the others, or the storm is over.</summary>
    GotAway,

    /// <summary>Somebody's leaving the party would have decided it. Nobody scores.</summary>
    CalledOff,
}

/// <summary>A game of Nobody Leaves This House: who everyone is, where they are, and what was tapped tonight.</summary>
public sealed class HouseRound : IParlorRound
{
    public HouseStage Stage { get; set; }

    /// <summary>Who has read their card, and is ready for the first night.</summary>
    public List<Guid> HaveRead { get; set; } = [];

    /// <summary>Everyone who plays, those in the cellar too, in the order they joined: it can't say who's who.</summary>
    public List<RoundSeat> Seats { get; set; } = [];

    public Dictionary<Guid, HousePart> Parts { get; set; } = [];

    /// <summary>Who's in the cellar, the first one first. Everybody knows what they were.</summary>
    public List<Guid> Cellar { get; set; } = [];

    public string House { get; set; } = "";

    /// <summary>Why nobody can leave it.</summary>
    public string Why { get; set; } = "";

    /// <summary>What disappears, one thing a night.</summary>
    public List<string> Loot { get; set; } = [];

    /// <summary>The night, or the day after it, from 1.</summary>
    public int Night { get; set; } = 1;

    /// <summary>After this many the storm is over, and a culprit who's still free walks out.</summary>
    public int Nights { get; set; }

    /// <summary>Null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>Who tapped whom tonight. Nobody is ever told, apart from what comes of it.</summary>
    public Dictionary<Guid, Guid> Taps { get; set; } = [];

    /// <summary>Whom the housekeeper sat with last night. Not again tonight.</summary>
    public Guid? LastKept { get; set; }

    /// <summary>What the inspector has found out.</summary>
    public List<HouseFinding> Findings { get; set; } = [];

    /// <summary>Whom the housekeeper kept out of the cellar: the culprits had come for them.</summary>
    public List<Guid> Saved { get; set; } = [];

    /// <summary>What the last night brought.</summary>
    public HouseNews? News { get; set; }

    /// <summary>Today's votes. Null: for nobody.</summary>
    public Dictionary<Guid, Guid?> Votes { get; set; } = [];

    /// <summary>Whom those in the cellar are knocking for today.</summary>
    public Dictionary<Guid, Guid> Knocks { get; set; } = [];

    /// <summary>Whom the vote sent to the cellar. Null when the room couldn't agree.</summary>
    public Guid? Sent { get; set; }

    public HouseOutcome? Outcome { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != HouseStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == HouseStage.Scores;

    /// <summary>Phones send the name that's picked when the time runs out. Reading, and a verdict, wait for nothing.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage is HouseStage.Briefing or HouseStage.Verdict ? TimeSpan.Zero : ParlorEngine.Grace;

    [JsonIgnore]
    public IEnumerable<Guid> Upstairs => Seats.Select(x => x.SeatId).Where(x => !Cellar.Contains(x));

    [JsonIgnore]
    public IEnumerable<Guid> Culprits => Seats.Select(x => x.SeatId).Where(x => Parts[x] == HousePart.Culprit);
}

public sealed record HouseFinding(int Night, Guid SeatId, bool Culprit);

/// <param name="Line">How it was found out, as the TV tells it.</param>
/// <param name="Taken">Who was locked in the cellar. Null when nobody was.</param>
/// <param name="Suspects">Whom the guests suspected most, in the dark. Empty when they all thought of somebody else.</param>
public sealed record HouseNews(string Line, Guid? Taken, List<Guid> Suspects);
