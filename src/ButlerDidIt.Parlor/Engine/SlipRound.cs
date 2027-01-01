using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum SlipStage
{
    /// <summary>Someone is up next. The clock starts when they say so. The last turn's phrases are on the TV meanwhile.</summary>
    Ready,

    /// <summary>They're describing, and the clock is running.</summary>
    Talking,

    /// <summary>Somebody buzzed: the clock stands still until it's settled.</summary>
    Buzzed,

    /// <summary>Everyone has had their turns.</summary>
    Scores,
}

/// <summary>What someone does in a turn.</summary>
public enum SlipRole
{
    Describer,
    Guesser,

    /// <summary>Listens for slips.</summary>
    Buzzer,
}

public enum SlipCardResult { Guessed, Slipped, Skipped, OutOfTime }

/// <summary>A round of Slip-Up: turns at describing phrases, and who has what so far.</summary>
public sealed class SlipRound : IParlorRound
{
    public SlipStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>Two teams, or with three players, everyone for themselves.</summary>
    public List<SlipSide> Sides { get; set; } = [];

    public List<SlipTurn> Turns { get; set; } = [];

    /// <summary>The turn being played, or the one about to be.</summary>
    public int Turn { get; set; }

    /// <summary>This turn's phrases, the one being described last. Until the next turn starts, the last one's.</summary>
    public List<SlipCard> Cards { get; set; } = [];

    /// <summary>Whose phrases those are.</summary>
    public Guid? CardsBy { get; set; }

    /// <summary>Phrases drawn this round. Each draw has its own random numbers, so a reloaded game draws the same.</summary>
    public int Drawn { get; set; }

    /// <summary>Null while the clock stands still, and without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>While somebody's buzz is being settled: what was left on the clock.</summary>
    public TimeSpan? Left { get; set; }
    public Guid? BuzzedBy { get; set; }

    /// <summary>It stopped before everyone had their turns, because too few people were left.</summary>
    public bool CutShort { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage == SlipStage.Talking;

    [JsonIgnore]
    public bool IsOver => Stage == SlipStage.Scores;

    /// <summary>Nothing is handed in when time runs out: this only lets a tap made in time arrive.</summary>
    [JsonIgnore]
    public TimeSpan Grace => TimeSpan.FromSeconds(1);

    [JsonIgnore]
    public SlipTurn? Now => Turn < Turns.Count ? Turns[Turn] : null;

    /// <summary>The phrase being described.</summary>
    [JsonIgnore]
    public SlipCard? Open => Stage is SlipStage.Talking or SlipStage.Buzzed ? Cards[^1] : null;
}

public sealed class SlipSide
{
    /// <summary>The team's name. With three players, the player's.</summary>
    public string Name { get; set; } = "";
    public List<Guid> Seats { get; set; } = [];
    public int Points { get; set; }
}

public sealed class SlipTurn
{
    public Guid Describer { get; set; }

    /// <summary>With three players, who guesses: the third has the buzzer. In teams it's null, and the describer's team guesses.</summary>
    public Guid? Guesser { get; set; }

    /// <summary>What they mustn't (or must) do, on top of no "um" and no saying the words.</summary>
    public string Rule { get; set; } = "";
}

public sealed class SlipCard
{
    public string Phrase { get; set; } = "";

    /// <summary>Null while it's being described.</summary>
    public SlipCardResult? Result { get; set; }
}
