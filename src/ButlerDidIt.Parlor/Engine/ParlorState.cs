using System.Text.Json.Serialization;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

public enum ParlorPhase
{
    /// <summary>Nobody has played a round yet.</summary>
    Lobby,

    /// <summary>The evening is on: a round is being played, or one has just ended.</summary>
    Playing,

    /// <summary>The host ended the evening.</summary>
    Finished,
}

/// <summary>How long people get.</summary>
public enum Pace
{
    Normal,
    Quick,
    Relaxed,

    /// <summary>No clock at all, for younger players: a round moves on when everyone's done, or when the host says so.</summary>
    NoClock,
}

/// <summary>
/// One evening of parlor games. Players join once; each round is one game, and scores add up across them.
/// Each game keeps its current round in its own property (only one is set at a time), so a new game adds a
/// property and its rules, and nothing that's already here changes.
/// </summary>
public sealed class ParlorState
{
    public int Version { get; set; }
    public ParlorPhase Phase { get; set; }

    /// <summary>Which deck the prompts come from.</summary>
    public ContentRating Rating { get; set; }

    /// <summary>Everything dealt comes from this and the round's number. Picked by the server when the party is made.</summary>
    public long Seed { get; set; }

    public List<ParlorPlayer> Players { get; set; } = [];

    /// <summary>Rounds started this evening, whichever game.</summary>
    public int Round { get; set; }

    /// <summary>The game being played, or the last one. Null before the first round.</summary>
    public string? GameId { get; set; }
    public Pace Pace { get; set; }

    /// <summary>Prompts already dealt this evening, so none comes up twice.</summary>
    public List<string> UsedPrompts { get; set; } = [];

    /// <summary>Doodle Relay's round.</summary>
    public RelayRound? Relay { get; set; }

    public ParlorPlayer? FindPlayer(Guid seatId) => Players.FirstOrDefault(p => p.SeatId == seatId);

    /// <summary>A new round can start: in the lobby, or once the last one is scored.</summary>
    [JsonIgnore]
    public bool BetweenRounds => Phase != ParlorPhase.Finished && Relay is null or { Stage: RelayStage.Scores };
}

public sealed class ParlorPlayer
{
    public Guid SeatId { get; set; }
    public string Name { get; set; } = "";
    public bool IsHost { get; set; }
    public string? PhotoUrl { get; set; }

    /// <summary>Points so far this evening.</summary>
    public int Score { get; set; }
}

// ---------------------------------------------------------------- Doodle Relay

public enum RelayStage
{
    /// <summary>Everyone draws or guesses at once, each on a different pad.</summary>
    Passing,

    /// <summary>The pads are opened on the TV, one page at a time.</summary>
    Reveal,

    /// <summary>Every pad has been opened.</summary>
    Scores,
}

/// <summary>
/// One round of Doodle Relay. There's a pad per player, and pad <c>i</c> starts with player <c>i</c>. In step 1
/// everyone works on their own; then every pad moves one player along, so in step <c>s</c> pad <c>i</c> is with
/// player <c>i + s − 1</c>, and nobody ever gets the same pad twice.
/// </summary>
public sealed class RelayRound
{
    public RelayStage Stage { get; set; }

    /// <summary>The players in this round, in passing order. Names are kept, so a page still says who made it if they leave.</summary>
    public List<RelaySeat> Seats { get; set; } = [];

    /// <summary>One per seat, in the same order.</summary>
    public List<RelayPad> Pads { get; set; } = [];

    /// <summary>The step being played, from 1.</summary>
    public int Step { get; set; } = 1;
    public int Steps { get; set; }

    /// <summary>When this step's time is up, or null without a clock.</summary>
    public DateTimeOffset? Deadline { get; set; }

    /// <summary>In the reveal: the pad on the TV, and how many of its pages have been turned.</summary>
    public int OpenPad { get; set; }
    public int Shown { get; set; }
}

public sealed record RelaySeat(Guid SeatId, string Name);

public sealed class RelayPad
{
    /// <summary>The secret phrase it started with.</summary>
    public string Phrase { get; set; } = "";

    public List<RelayPage> Pages { get; set; } = [];

    /// <summary>The page its first player liked best, once they've picked.</summary>
    public int? Favorite { get; set; }
}

public enum PageKind
{
    Drawing,
    Guess,

    /// <summary>Nothing handed in: time ran out, or the player had left. The next player works from the page before.</summary>
    Blank,
}

public sealed class RelayPage
{
    public Guid SeatId { get; set; }
    public PageKind Kind { get; set; }
    public Drawing? Drawing { get; set; }
    public string? Text { get; set; }

    /// <summary>The host hid it from the screens: a picture that isn't right for this party.</summary>
    public bool Hidden { get; set; }
}
