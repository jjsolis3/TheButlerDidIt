namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static string NameOf(IParlorRound r, Guid seatId) => r.Seats.First(x => x.SeatId == seatId).Name;

    // ------------------------------------------------------------------ Blackjack

    private static BlackjackView Blackjack(BlackjackRound r)
    {
        // The house's second card is the one secret on the table.
        var hidden = r.Stage == BlackjackStage.Playing;
        return new(r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, r.Decks, r.Shoe.Count, r.Deadline,
            hidden ? r.House.Take(1).ToList() : r.House, hidden || r.House.Count == 0 ? null : Engine.Blackjack.Count(r.House).Total,
            r.Players.Select(p => new BlackjackSeatView(p.SeatId, NameOf(r, p.SeatId), p.Chips, p.Bet,
                Done: r.Stage == BlackjackStage.Betting ? p.Bet is not null : p.Hands.All(h => h.Done), p.OnTheHouse, p.Change,
                p.Hands.Select(Hand).ToList(),
                r.IsOver ? r.Points.GetValueOrDefault(p.SeatId) : null)).ToList());

        static BlackjackHandView Hand(BlackjackHand h)
        {
            var (total, soft) = Engine.Blackjack.Count(h.Cards);
            return new(h.Cards, total, soft, h.Bet, h.Done, h.Result);
        }
    }

    private static BlackjackTurnView? BlackjackTurn(ParlorState s, Guid seatId)
    {
        if (s.Blackjack is not { IsOver: false } r || Engine.Blackjack.Find(r, seatId) is not { } p) return null;
        return new(s.Round, r.Hand, p.Step, CanBet: r.Stage == BlackjackStage.Betting && p.Bet is null, Engine.Blackjack.MinBet,
            Engine.Blackjack.Active(r, p) is { } hand ? p.Hands.IndexOf(hand) : null, Engine.Blackjack.Moves(r, p), CanGoOn: r.Stage == BlackjackStage.Settled);
    }

    // ------------------------------------------------------------------ Poker

    private static PokerView Poker(PokerRound r) => new(
        r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, r.Deadline, r.SmallBlind, r.BigBlind, r.Board.Take(r.Shown).ToList(), r.Players.Sum(p => p.InPot), r.Up,
        r.Players.Where(p => !p.Gone).Select(p => new PokerSeatView(p.SeatId, NameOf(r, p.SeatId), p.Chips, p.Street, Button: r.Button == p.SeatId,
            InHand: p.Cards.Count > 0, p.Folded, p.IsAllIn, p.Away, p.LastMove,
            // Somebody's own cards leave their phone only when they're on the table.
            p.Shows ? p.Cards : null, p.Shows ? Makes(r, p) : null, p.Won, Out: p.OutIn is not null,
            r.IsOver ? r.Points.GetValueOrDefault(p.SeatId) : null)).ToList(),
        r.Pots.Select(p => new PokerPotView(p.Chips, p.Winners, p.Hand)).ToList());

    private static string Makes(PokerRound r, PokerPlayer p) => PokerHands.Best([.. p.Cards, .. r.Board.Take(r.Shown)]).Name;

    private static PokerCardsView? PokerCards(ParlorState s, Guid seatId)
    {
        if (s.Poker is not { IsOver: false } r || Engine.Poker.Find(r, seatId) is not { Gone: false } p) return null;
        var up = r.Up == seatId;
        var raise = up ? Engine.Poker.CanRaiseTo(r, p) : null;
        return new(s.Round, r.Hand, r.Turn, p.Cards, p.IsLive ? Makes(r, p) : null, up, up ? Engine.Poker.ToCall(r, p) : 0, raise?.Least, raise?.Most,
            CanShow: r.Stage == PokerStage.HandOver && p is { Cards.Count: > 0, Shows: false }, CanGoOn: r.Stage == PokerStage.HandOver);
    }
}
