using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>Help with the next move in a card game (#175).</summary>
/// <param name="Title">What to do: "Hit", "Raise to 120".</param>
/// <param name="Why">The reason, in a few short sentences, for someone who's learning.</param>
/// <param name="WinsIn100">About how often that turns out well, when that can be worked out.</param>
public sealed record CardHint(string Title, string Why, int? WinsIn100 = null);

/// <summary>
/// Hints for the card games (#175), worked out and not asked from an AI: they have to be right, they have to be quick, and
/// they work for a host without an AI. Bots (#181) play by them as well.
///
/// A hint is made from what the player can already see and nothing else. The round is right there with everybody's cards in
/// it, so the parts that do the thinking (<see cref="BlackjackHints"/>, <see cref="PokerHints"/>, <see cref="EightsHints"/>,
/// <see cref="CheatHints"/>) never get to see it: they're given the player's own cards and the ones on the table. This class
/// is the only place where that's decided, for people and bots alike.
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
            BlackjackRound r when Engine.Blackjack.Find(r, seatId) is { } p => Blackjack(r, p)?.Hint,
            PokerRound { Stage: PokerStage.Betting } r when r.Up == seatId && Engine.Poker.Find(r, seatId) is { } p => Poker(r, p).Hint,
            EightsRound { Stage: EightsStage.Playing } r when r.Up == seatId && CrazyEights.Find(r, seatId) is { } p => Eights(r, p).Hint,
            CheatRound { Stage: CheatStage.Playing } r when r.Up == seatId && Cheat.Find(r, seatId) is { } p => CheatHints.PutDown(Seen(r, p)).Hint,
            CheatRound r when Cheat.CanDoubt(r, seatId) => CheatHints.Doubt(Seen(r, Cheat.Find(r, seatId)!)).Hint,
            _ => null,
        };
    }

    /// <summary>Null when they have nothing (more) to decide.</summary>
    public static BlackjackAdvice? Blackjack(BlackjackRound r, BlackjackPlayer p) =>
        Engine.Blackjack.Active(r, p) is { } hand ? BlackjackHints.For(hand.Cards, r.House[0], Engine.Blackjack.Moves(r, p), r.Decks) : null;

    public static PokerAdvice Poker(PokerRound r, PokerPlayer p) => PokerHints.For(Seen(r, p));

    public static EightsAdvice Eights(EightsRound r, CardHolder p) => EightsHints.For(new(
        p.Cards, r.Pile[^1], r.Asked, r.Players.Where(x => x != p).Min(x => x.Cards.Count), CrazyEights.CanDraw(r), r.Drawn is not null));

    /// <summary>A game of Cheat as this player sees it: how many cards there are everywhere, and which are their own.</summary>
    public static CheatSeen Seen(CheatRound r, CardHolder p) => new(
        p.Cards, r.Pile.Where(x => x.SeatId == p.SeatId).Select(x => x.Card).ToList(), r.Rank, r.Packs, r.Players.Count,
        r.Pile.Count + (r.Claim?.Cards.Count ?? 0), r.Claim?.Cards.Count ?? 0, r.Claim is { } claim ? Cheat.Find(r, claim.SeatId)!.Cards.Count + claim.Cards.Count : 0,
        r.Claim is { } by ? r.Caught.GetValueOrDefault(by.SeatId) : 0);

    /// <summary>The poker table as this player sees it.</summary>
    private static PokerSeen Seen(PokerRound r, PokerPlayer p)
    {
        var mine = p.InPot + Engine.Poker.ToCall(r, p);
        return new(p.Cards, r.Board.Take(r.Shown).ToList(), r.Players.Count(x => x != p && x.IsLive), p.Chips, p.Street, r.Players.Sum(x => x.InPot),
            Engine.Poker.ToCall(r, p), Engine.Poker.CanRaiseTo(r, p),
            // If they call, and everyone who still has to does too. From each, no more than they've put in themselves.
            IfAllCall: r.Players.Sum(x => Math.Min(x.InPot + (x.IsLive ? Engine.Poker.ToCall(r, x) : 0), mine)),
            SomeoneBet: r.Bet > (r.Shown == 0 ? r.BigBlind : 0));
    }
}
