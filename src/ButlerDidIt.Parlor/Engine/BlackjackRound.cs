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

    /// <summary>What the game was worth to the evening, once it's over.</summary>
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
}

public sealed class BlackjackHand
{
    public List<string> Cards { get; set; } = [];
    public int Bet { get; set; }

    /// <summary>No more cards for this one.</summary>
    public bool Done { get; set; }

    public BlackjackResult? Result { get; set; }
}
