using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum ButlerStage
{
    /// <summary>Two people are asked to give the clues. The round starts once both have said yes.</summary>
    Choosing,

    /// <summary>Whoever gives this turn's clue is thinking of one.</summary>
    Clue,

    /// <summary>The others point at doors and open them.</summary>
    Opening,

    Scores,
}

/// <summary>What's behind a door.</summary>
public enum DoorKind
{
    /// <summary>Nothing. It only ends the turn.</summary>
    Empty,

    /// <summary>Something one side is looking for.</summary>
    Find,

    /// <summary>The butler. Whoever opens it is caught, and the round is over.</summary>
    Butler,
}

/// <summary>What someone does in a turn.</summary>
public enum ButlerRole
{
    /// <summary>Gives the clue.</summary>
    Hints,

    /// <summary>Points at doors, and opens them.</summary>
    Opens,

    /// <summary>It's the other team's turn.</summary>
    Waits,
}

public enum ButlerOutcome
{
    /// <summary>A team found everything it was looking for, or everyone did together.</summary>
    AllFound,

    /// <summary>Somebody opened the butler's door.</summary>
    Caught,

    /// <summary>Playing together: the last clue was used up.</summary>
    OutOfClues,

    /// <summary>Too few people were left to play on. No points.</summary>
    CalledOff,
}

/// <summary>A round of Mind the Butler: twenty doors with a word on each, and who knows what's behind them.</summary>
public sealed class ButlerRound : IParlorRound
{
    public ButlerStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>
    /// Two or three players, all on one side. Everyone is then a <see cref="ButlerSide"/> of their own: they know their
    /// own doors, and give the others clues about them.
    /// </summary>
    public bool Together { get; set; }

    public List<ButlerSide> Sides { get; set; } = [];

    /// <summary>In the order they're on the board.</summary>
    public List<Door> Doors { get; set; } = [];

    /// <summary>Which turn it is, from 0.</summary>
    public int Turn { get; set; }

    /// <summary>Playing together: how many turns there are for everything.</summary>
    public int? Turns { get; set; }

    /// <summary>The side whose turn it is: whose doors the clue is about.</summary>
    public int Up { get; set; }

    /// <summary>This turn's clue is the last one while doors are being opened.</summary>
    public List<ButlerClue> Clues { get; set; } = [];

    /// <summary>Doors opened this turn.</summary>
    public int Opened { get; set; }

    /// <summary>Which door everyone is pointing at, or <see cref="MindTheButler.Stop"/>.</summary>
    public Dictionary<Guid, int> Pointing { get; set; } = [];

    public DateTimeOffset? Deadline { get; set; }

    public ButlerOutcome? Outcome { get; set; }

    /// <summary>The team that won, when it's over.</summary>
    public int? Winner { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage is ButlerStage.Clue or ButlerStage.Opening;

    [JsonIgnore]
    public bool IsOver => Stage == ButlerStage.Scores;

    /// <summary>A half-written clue is still handed in. While doors are opened, this only lets a tap made in time arrive.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Stage == ButlerStage.Clue ? ParlorEngine.Grace : TimeSpan.FromSeconds(1);
}

public sealed class ButlerSide
{
    /// <summary>The team's name. Playing together, the player's.</summary>
    public string Name { get; set; } = "";
    public List<Guid> Seats { get; set; } = [];

    /// <summary>Who gives this side's clues.</summary>
    public Guid ClueGiver { get; set; }

    /// <summary>They said yes, and have seen the floor plan. From then on they can't go back to guessing.</summary>
    public bool Ready { get; set; }
}

public sealed class Door
{
    public string Word { get; set; } = "";
    public DoorKind Kind { get; set; }

    /// <summary>Whose it is (an index in <see cref="ButlerRound.Sides"/>). Playing together, a butler's door has someone who knows about it too.</summary>
    public int? Side { get; set; }

    public bool Open { get; set; }
}

public sealed class ButlerClue
{
    public int Turn { get; set; }

    /// <summary>Whose doors it was about.</summary>
    public int Side { get; set; }
    public string Text { get; set; } = "";

    /// <summary>How many doors it's about.</summary>
    public int Count { get; set; }

    /// <summary>How many of those the others have found in that turn.</summary>
    public int Found { get; set; }

    /// <summary>The host hid it from the screens.</summary>
    public bool Hidden { get; set; }
}
