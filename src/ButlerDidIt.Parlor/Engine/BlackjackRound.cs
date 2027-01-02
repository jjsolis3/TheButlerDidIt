using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum BlackjackStage
{
    /// <summary>Everyone puts their chips down, at the same time.</summary>
    Betting,

    /// <summary>Everyone plays their own hand, at the same time. The house's second card is face down.</summary>
    Playing,

    /// <summary>The house has played, and the bets are settled.</summary>
    Settled,

    /// <summary>The last hand is done.</summary>
    Scores,
}

public enum BlackjackMove { Hit, Stand, Double, Split }

public enum BlackjackResult
{
    Lost,
    Bust,

    /// <summary>The same as the house: the bet comes back.</summary>
    Push,
    Won,

    /// <summary>21 with the first two cards: pays 3 for every 2.</summary>
    Blackjack,
}

/// <summary>A game of Blackjack: a few hands against the house, everyone at once.</summary>
public sealed class BlackjackRound : ICardGame
{
    public BlackjackStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>Which hand this is, from 1.</summary>
    public int Hand { get; set; } = 1;
    public int? Hands { get; set; } = Blackjack.UsualHands;
    public bool LastCalled { get; set; }
    public bool Hints { get; set; } = true;
    public TableBreak? Break { get; set; }

    /// <summary>It goes on all night (#196), and this is its score so far. Null for a number of hands.</summary>
    public BlackjackNight? Night { get; set; }

    public List<BlackjackPlayer> Players { get; set; } = [];

    /// <summary>The house's cards. The second is a secret until the hand is settled.</summary>
    public List<string> House { get; set; } = [];

    /// <summary>How many packs the shoe is made of.</summary>
    public int Decks { get; set; } = Blackjack.UsualDecks;

    /// <summary>The cards still to come, the next one last. A secret, except for how many there are.</summary>
    public List<string> Shoe { get; set; } = [];

    /// <summary>How often it has been shuffled. Each time has its own random order, which is the same for a reloaded game.</summary>
    public int Shuffles { get; set; }

    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What the game was worth to the evening, once it's over. At a blackjack night it's added to every ten hands.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    /// <summary>A settled hand has a clock too: it moves on by itself, so the host can play along.</summary>
    [JsonIgnore]
    public bool IsOpen => Stage != BlackjackStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == BlackjackStage.Scores;

    [JsonIgnore]
    public bool IsLastHand => LastCalled || Hand >= Hands;

    [JsonIgnore]
    public bool HandIsOver => Stage == BlackjackStage.Settled;

    [JsonIgnore]
    public bool IsNight => Night is not null;

    public bool IsResting(Guid seatId) => Players.Any(p => p.SeatId == seatId && p.Resting);

    public void CallOff() => (Stage, Deadline) = (BlackjackStage.Scores, null);

    /// <summary>Nothing is handed in when the time runs out, so it only has to let a tap made in time arrive.</summary>
    [JsonIgnore]
    public TimeSpan Grace => TimeSpan.FromSeconds(1);
}

public sealed class BlackjackPlayer
{
    public Guid SeatId { get; set; }

    /// <summary>In front of them. What they've bet has left it already.</summary>
    public int Chips { get; set; }

    /// <summary>Their bet for this hand, or null: not yet, or they're sitting this one out.</summary>
    public int? Bet { get; set; }

    /// <summary>One hand, or two after a split.</summary>
    public List<BlackjackHand> Hands { get; set; } = [];

    /// <summary>Moves made in this hand. Every tap says which move it is, so tapping "Hit" twice by accident draws one card.</summary>
    public int Step { get; set; }

    /// <summary>They had nothing left to bet, so the house gave them a few chips to stay in the game.</summary>
    public bool OnTheHouse { get; set; }

    /// <summary>What the last hand won or cost them, once it's settled.</summary>
    public int? Change { get; set; }

    /// <summary>Hands won in a row. One that gives the bet back doesn't break it.</summary>
    public int InARow { get; set; }

    /// <summary>A blackjack night: what they've won and lost since the last time it was scored.</summary>
    public int SoFar { get; set; }

    /// <summary>A blackjack night: they've stepped away. Their chair and their chips are kept, and nobody waits for them.</summary>
    public bool Resting { get; set; }

    /// <summary>A blackjack night: how many times in a row they let the time to bet run out.</summary>
    public int Missed { get; set; }
}

public sealed class BlackjackHand
{
    public List<string> Cards { get; set; } = [];
    public int Bet { get; set; }

    /// <summary>No more cards for this one.</summary>
    public bool Done { get; set; }

    public BlackjackResult? Result { get; set; }
}

/// <summary>
/// A blackjack night (#196): it just keeps going, until the host says it's the last hand.
///
/// - People come and go. Whoever comes late sits down with what everybody began with, and whoever steps away finds their chips
///   where they left them.
/// - Every ten hands the points for the evening go to whoever won the most in those ten: 3, 2 and 1. Then it starts from
///   nothing again. So it doesn't matter who was there first, or who has lost everything an hour ago.
/// - Only for winning. When the house has beaten everybody, nobody gets any.
/// </summary>
public sealed class BlackjackNight
{
    /// <summary>Hands between two scores.</summary>
    public const int HandsToScore = 10;

    /// <summary>When the host ends it in between, this many are enough to count.</summary>
    public const int EnoughToScore = 5;

    /// <summary>Somebody who has let this many bets go by isn't at the table.</summary>
    public const int MissedBets = 2;

    /// <summary>Ten hands are scored: that deserves a longer look than a hand.</summary>
    public static readonly TimeSpan MoreTimeToLook = TimeSpan.FromSeconds(8);

    /// <summary>Hands since the last score.</summary>
    public int Played { get; set; }

    /// <summary>How often it has been scored.</summary>
    public int Scored { get; set; }

    /// <summary>How the last ten went, best first.</summary>
    public List<BlackjackTen> Last { get; set; } = [];

    /// <summary>They were scored after the hand that's on the table now.</summary>
    public bool JustScored { get; set; }
}

/// <param name="Won">What they won in those hands, or lost.</param>
/// <param name="Points">What that was worth to the evening.</param>
public sealed record BlackjackTen(Guid SeatId, string Name, int Won, int Points);
