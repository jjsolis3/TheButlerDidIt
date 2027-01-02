using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

public enum PokerStage
{
    /// <summary>Somebody is up: fold, check, call or raise.</summary>
    Betting,

    /// <summary>The pots have been paid out, and the cards that decided it are on the table.</summary>
    HandOver,

    /// <summary>The last hand is done, or one player has every chip.</summary>
    Scores,
}

public enum PokerMove { Fold, Check, Call, Raise }

/// <summary>A game of Poker: some hands of no-limit hold'em, each player with the same chips to start with.</summary>
public sealed class PokerRound : ICardGame
{
    public PokerStage Stage { get; set; }
    public List<RoundSeat> Seats { get; set; } = [];

    /// <summary>Which hand this is, from 1.</summary>
    public int Hand { get; set; }
    public int? Hands { get; set; }
    public bool LastCalled { get; set; }
    public bool Hints { get; set; } = true;
    public TableBreak? Break { get; set; }

    /// <summary>It's a tournament (#196), and this is how far it has got. Null for a number of hands.</summary>
    public PokerNight? Night { get; set; }

    /// <summary>Everyone at the table, in the order they sit, clockwise.</summary>
    public List<PokerPlayer> Players { get; set; } = [];

    /// <summary>Who has the dealer button. It moves on with every hand.</summary>
    public Guid Button { get; set; }

    public int SmallBlind { get; set; }
    public int BigBlind { get; set; }

    /// <summary>
    /// All five cards of this hand's board, decided when it's dealt. The ones that aren't turned yet are a secret: only
    /// the first <see cref="Shown"/> go to any screen.
    /// </summary>
    public List<string> Board { get; set; } = [];
    public int Shown { get; set; }

    /// <summary>What everyone has to match in this betting round.</summary>
    public int Bet { get; set; }

    /// <summary>The last full raise. The next has to be at least as much.</summary>
    public int LastRaise { get; set; }

    /// <summary>Who's up, or null once the hand is over.</summary>
    public Guid? Up { get; set; }

    /// <summary>Goes up with every turn. Every tap says which turn it's for, so a late one can't count for the next.</summary>
    public int Turn { get; set; }

    public DateTimeOffset? Deadline { get; set; }

    /// <summary>What each pot came to and who won it, once the hand is over.</summary>
    public List<PokerPot> Pots { get; set; } = [];

    /// <summary>Who went out in the hand that has just been played, and who took their last chips.</summary>
    public List<PokerKnockout> Knockouts { get; set; } = [];

    /// <summary>What the game was worth to the evening, once it's over. At a poker night, knockouts are in it as they happen.</summary>
    public Dictionary<Guid, int> Points { get; set; } = [];

    /// <summary>A finished hand has a clock too: it moves on by itself, so the host can play along.</summary>
    [JsonIgnore]
    public bool IsOpen => Stage != PokerStage.Scores;

    [JsonIgnore]
    public bool IsOver => Stage == PokerStage.Scores;

    /// <summary>
    /// It's also over when one player has every chip, or when only bots have any: nobody came to watch those. Not while
    /// somebody is on their way to the table.
    /// </summary>
    [JsonIgnore]
    public bool IsLastHand => LastCalled || Hand >= Hands || (Stage == PokerStage.HandOver && Night?.Arriving.Count is not > 0 && IsDecided);

    private bool IsDecided => Players.Count(p => p.Chips > 0) < 2 || Players.All(p => p.Chips == 0 || Bots.IsBot(this, p.SeatId));

    [JsonIgnore]
    public bool IsNight => Night is not null;

    public bool IsResting(Guid seatId) => Players.Any(p => p.SeatId == seatId && p.Resting);

    [JsonIgnore]
    public bool HandIsOver => Stage == PokerStage.HandOver;

    public void CallOff() => (Stage, Up, Deadline) = (PokerStage.Scores, null, null);

    /// <summary>Nothing is handed in when the time runs out, so it only has to let a tap made in time arrive. A bot makes none.</summary>
    [JsonIgnore]
    public TimeSpan Grace => Bots.IsBot(this, Up) ? TimeSpan.Zero : TimeSpan.FromSeconds(1);
}

public sealed class PokerPlayer
{
    public Guid SeatId { get; set; }

    /// <summary>In front of them. What they've bet has left it already.</summary>
    public int Chips { get; set; }

    /// <summary>What they had when this hand was dealt: who was ahead when two go out together.</summary>
    public int Began { get; set; }

    /// <summary>Their two cards, for their own phone only until they're shown. Empty when they aren't in this hand.</summary>
    public List<string> Cards { get; set; } = [];

    public bool Folded { get; set; }

    /// <summary>Put in during this betting round, and during the whole hand.</summary>
    public int Street { get; set; }
    public int InPot { get; set; }

    /// <summary>They've had their say since the last full raise.</summary>
    public bool Acted { get; set; }

    /// <summary>What they did last in this betting round, for the TV.</summary>
    public PokerMove? LastMove { get; set; }

    /// <summary>They let their time run out. They get a few seconds at most each turn until they're back.</summary>
    public bool Away { get; set; }

    /// <summary>A poker night: they've stepped away (#196). Nobody waits for them: their turns are folded at once, until they're back.</summary>
    public bool Resting { get; set; }

    /// <summary>Their cards are on the table: at the showdown, or because they chose to show them.</summary>
    public bool Shows { get; set; }

    /// <summary>Won from the pots in this hand, once it's over.</summary>
    public int Won { get; set; }

    /// <summary>The hand in which they lost their last chip.</summary>
    public int? OutIn { get; set; }

    /// <summary>They left. Their chips in the pot stay there; they're taken away with the next deal.</summary>
    public bool Gone { get; set; }

    /// <summary>Still competing for the pot.</summary>
    [JsonIgnore]
    public bool IsLive => Cards.Count > 0 && !Folded;

    [JsonIgnore]
    public bool IsAllIn => IsLive && Chips == 0;
}

/// <param name="By">Whoever won the last pot they were in. More than one when it was split.</param>
public sealed record PokerKnockout(Guid SeatId, List<Guid> By);

/// <param name="Winners">More than one splits it.</param>
/// <param name="Hand">The hand that won it, or null when everyone else folded.</param>
public sealed record PokerPot(int Chips, List<Guid> Winners, string? Hand);
