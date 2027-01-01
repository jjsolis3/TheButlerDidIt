using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>Help with the next move in a card game (#175).</summary>
/// <param name="Title">What to do: "Hit", "Raise to 120".</param>
/// <param name="Why">The reason, in a few short sentences, for someone who's learning.</param>
/// <param name="WinsIn100">About how often that wins.</param>
public sealed record CardHint(string Title, string Why, int WinsIn100);

/// <summary>
/// Hints for Blackjack and Poker (#175), worked out and not asked from an AI: they have to be right, they have to be quick,
/// and they work for a host without an AI.
///
/// A hint is made from what the player can already see and nothing else. The round is right there with everybody's cards in
/// it, so the parts that do the thinking (<see cref="BlackjackHints"/>, <see cref="PokerHints"/>) never get to see it: they're
/// given the player's own cards and the ones on the table.
/// </summary>
public static class CardHints
{
    /// <summary>For this player's next move, or null when it isn't their turn (any more).</summary>
    public static CardHint? For(ParlorState s, Guid seatId)
    {
        if (s.Current is not ICardGame game) return null;
        if (!game.Hints) throw new GameRuleException("The host has turned hints off for this game.");
        return game switch
        {
            BlackjackRound r when Blackjack.Find(r, seatId) is { } p && Blackjack.Active(r, p) is { } hand =>
                BlackjackHints.For(hand.Cards, r.House[0], Blackjack.Moves(r, p), r.Decks),
            PokerRound { Stage: PokerStage.Betting } r when r.Up == seatId && Poker.Find(r, seatId) is { } p => PokerHints.For(Seen(r, p)),
            _ => null,
        };
    }

    /// <summary>The poker table as this player sees it.</summary>
    private static PokerSeen Seen(PokerRound r, PokerPlayer p)
    {
        var mine = p.InPot + Poker.ToCall(r, p);
        return new(p.Cards, r.Board.Take(r.Shown).ToList(), r.Players.Count(x => x != p && x.IsLive), p.Chips, p.Street, r.Players.Sum(x => x.InPot),
            Poker.ToCall(r, p), Poker.CanRaiseTo(r, p),
            // If they call, and everyone who still has to does too. From each, no more than they've put in themselves.
            IfAllCall: r.Players.Sum(x => Math.Min(x.InPot + (x.IsLive ? Poker.ToCall(r, x) : 0), mine)),
            SomeoneBet: r.Bet > (r.Shown == 0 ? r.BigBlind : 0));
    }
}
