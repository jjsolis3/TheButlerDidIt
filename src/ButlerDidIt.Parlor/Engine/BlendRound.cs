using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum BlendStage
{
    /// <summary>One at a time, everyone gives a one-word clue.</summary>
    Clues,

    /// <summary>Everyone votes at once for who they think is bluffing.</summary>
    Voting,

    /// <summary>The impostor was caught, and has one try at the secret word.</summary>
    Guessing,

    /// <summary>It's all out in the open.</summary>
    Scores,
}

public enum BlendOutcome
{
    /// <summary>The room didn't agree on the impostor.</summary>
    GotAway,

    /// <summary>Caught, but they worked out the word.</summary>
    NamedIt,

    /// <summary>Caught, and they didn't know the word.</summary>
    Caught,

    /// <summary>The impostor left, or too few stayed. Nobody scores.</summary>
    CalledOff,
}

/// <summary>
/// One round of Blend In: a board of words, a secret one, and one player who isn't told it. <see cref="Secret"/> and
/// <see cref="Impostor"/> are the whole game, so what each screen may know of them is decided in one place
/// (<see cref="ParlorProjector"/>), and the tests prove that nothing else a screen gets depends on them.
/// </summary>
public sealed class BlendRound : IParlorRound
{
    public BlendStage Stage { get; set; }

    /// <summary>Who's playing, in the order they give clues.</summary>
    public List<RoundSeat> Seats { get; set; } = [];

    public string Topic { get; set; } = "";
    public List<string> Words { get; set; } = [];

    /// <summary>The word everyone but the impostor knows.</summary>
    public string Secret { get; set; } = "";
    public Guid Impostor { get; set; }

    /// <summary>Whose clues are still to come, next first. A small group goes round twice.</summary>
    public List<Guid> Queue { get; set; } = [];

    /// <summary>Goes up with each clue, so a tap says which turn it's for.</summary>
    public int Turn { get; set; }
    public DateTimeOffset? Deadline { get; set; }

    public List<BlendClue> Clues { get; set; } = [];

    /// <summary>Who voted for whom. Nobody sees any until they're all in.</summary>
    public Dictionary<Guid, Guid> Votes { get; set; } = [];

    /// <summary>What a caught impostor said the word was.</summary>
    public string? Guess { get; set; }

    public BlendOutcome? Outcome { get; set; }

    /// <summary>Once it's over: the points each seat took from the round to the evening.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    [JsonIgnore]
    public bool IsOpen => Stage != BlendStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == BlendStage.Scores;

    /// <summary>Whose turn it is to give a clue.</summary>
    [JsonIgnore]
    public Guid? Speaker => Stage == BlendStage.Clues && Queue.Count > 0 ? Queue[0] : null;
}

public sealed class BlendClue
{
    /// <summary>The turn it was given in, which is also what the host's "hide" points at.</summary>
    public int Turn { get; set; }
    public Guid SeatId { get; set; }

    /// <summary>Null when their time ran out.</summary>
    public string? Text { get; set; }

    /// <summary>The host hid it from the screens.</summary>
    public bool Hidden { get; set; }
}
