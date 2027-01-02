namespace ButlerDidIt.Parlor.Engine;

public static partial class ParlorProjector
{
    private static string NameOf(IParlorRound r, Guid seatId) => r.Seats.First(x => x.SeatId == seatId).Name;

    /// <summary>A player can go on to the next hand. During a break only the host can.</summary>
    private static bool CanDeal(ICardGame r) => r is { HandIsOver: true, Break: null };

    // ------------------------------------------------------------------ Blackjack

    private static BlackjackView Blackjack(BlackjackRound r)
    {
        // The house's second card is the one secret on the table.
        var hidden = r.Stage == BlackjackStage.Playing;
        return new(r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, r.Decks, r.Shoe.Count, r.Deadline,
            hidden ? r.House.Take(1).ToList() : r.House, hidden || r.House.Count == 0 ? null : Engine.Blackjack.Count(r.House).Total,
            r.Players.Select(p => new BlackjackSeatView(p.SeatId, NameOf(r, p.SeatId), Bots.IsBot(r, p.SeatId), p.Chips, p.Bet,
                Done: r.Stage == BlackjackStage.Betting ? p.Bet is not null || p.Resting || Bots.IsBot(r, p.SeatId) : p.Hands.All(h => h.Done), p.OnTheHouse, p.Change,
                p.Hands.Select(Hand).ToList(),
                r.IsOver || r.IsNight ? r.Points.GetValueOrDefault(p.SeatId) : null, p.Resting, r.IsNight ? p.SoFar : null)).ToList(),
            r.Night is { } n ? new(BlackjackNight.HandsToScore - n.Played, n.JustScored, n.Last) : null);

        static BlackjackHandView Hand(BlackjackHand h)
        {
            var (total, soft) = Engine.Blackjack.Count(h.Cards);
            return new(h.Cards, total, soft, h.Bet, h.Done, h.Result);
        }
    }

    private static BlackjackTurnView? BlackjackTurn(ParlorState s, Guid seatId)
    {
        if (s.Blackjack is not { IsOver: false } r || Engine.Blackjack.Find(r, seatId) is not { } p) return null;
        return new(s.Round, r.Hand, p.Step, CanBet: r.Stage == BlackjackStage.Betting && p is { Bet: null, Resting: false }, Engine.Blackjack.MinBet,
            Engine.Blackjack.Active(r, p) is { } hand ? p.Hands.IndexOf(hand) : null, Engine.Blackjack.Moves(r, p), CanGoOn: CanDeal(r));
    }

    // ------------------------------------------------------------------ Poker

    private static PokerView Poker(ParlorState s, PokerRound r) => new(
        r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, Bots.IsBot(r, r.Up) ? null : r.Deadline, r.SmallBlind, r.BigBlind, r.Board.Take(r.Shown).ToList(), r.Players.Sum(p => p.InPot), r.Up,
        r.Players.Where(p => !p.Gone).Select(p => new PokerSeatView(p.SeatId, NameOf(r, p.SeatId), Bots.IsBot(r, p.SeatId), p.Chips, p.Street, Button: r.Button == p.SeatId,
            InHand: p.Cards.Count > 0, p.Folded, p.IsAllIn, p.Away, p.LastMove,
            // Somebody's own cards leave their phone only when they're on the table.
            p.Shows ? p.Cards : null, p.Shows ? Makes(r, p) : null, p.Won, Out: p.OutIn is not null,
            r.IsOver ? r.Points.GetValueOrDefault(p.SeatId) : null, p.Resting, r.IsNight ? Engine.Poker.Place(r, p) : null)).ToList(),
        r.Pots.Select(p => new PokerPotView(p.Chips, p.Winners, p.Hand)).ToList(),
        r.Night is { } n ? Night(s, r, n) : null);

    private static PokerNightView Night(ParlorState s, PokerRound r, PokerNight n) => new(
        n.Level, r.Break is { Since: not null } ? null : n.LevelEnds, PokerNight.SmallBlind(n.Level + 1), Math.Max(0, PokerNight.OpenUntil + 1 - n.Level),
        n.Arriving.Select(x => s.FindPlayer(x)?.Name).OfType<string>().ToList(),
        r.Knockouts.Select(k => new PokerKnockoutView(NameOf(r, k.SeatId), k.By.Select(x => NameOf(r, x)).ToList())).ToList(), Engine.Poker.IsWaiting(r), n.Minutes, n.SecondChance);

    private static string Makes(PokerRound r, PokerPlayer p) => PokerHands.Best([.. p.Cards, .. r.Board.Take(r.Shown)]).Name;

    private static PokerCardsView? PokerCards(ParlorState s, Guid seatId)
    {
        if (s.Poker is not { IsOver: false } r || Engine.Poker.Find(r, seatId) is not { Gone: false } p) return null;
        var up = r.Up == seatId;
        var raise = up ? Engine.Poker.CanRaiseTo(r, p) : null;
        return new(s.Round, r.Hand, r.Turn, p.Cards, p.IsLive ? Makes(r, p) : null, up, up ? Engine.Poker.ToCall(r, p) : 0, raise?.Least, raise?.Most,
            CanShow: r.Stage == PokerStage.HandOver && p is { Cards.Count: > 0, Shows: false }, CanGoOn: CanDeal(r) && !Engine.Poker.IsWaiting(r));
    }

    // ------------------------------------------------------------------ Crazy Eights and Cheat

    /// <summary>How many cards everyone has is for all to see. Which ones, only when the hand is over and they're counted.</summary>
    private static CardHolderView Holder(ICardGame r, CardHolder p, bool done, int? points) => new(p.SeatId, NameOf(r, p.SeatId), Bots.IsBot(r, p.SeatId),
        p.Cards.Count, done, p.Away, p.Against, p.Added, r.HandIsOver ? Sorted(p.Cards) : null, points);

    private static EightsView Eights(EightsRound r) => new(
        r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, Bots.IsBot(r, r.Up) ? null : r.Deadline, r.Pile[^1], r.Asked, r.Stock.Count, r.Up, HasDrawn: r.Drawn is not null,
        r.Last, r.WentOut, r.Players.Select(p => Holder(r, p, done: false, r.IsOver ? r.Points.GetValueOrDefault(p.SeatId) : null)).ToList());

    private static EightsHandView? EightsHand(ParlorState s, Guid seatId)
    {
        if (s.Eights is not { IsOver: false } r || CrazyEights.Find(r, seatId) is not { } p) return null;
        var up = r.Up == seatId;
        return new(s.Round, r.Hand, r.Turn, Sorted(p.Cards), up, up ? p.Cards.Where(c => CrazyEights.Fits(r, c)).Distinct().ToList() : [],
            CanDraw: up && CrazyEights.CanDraw(r), up ? r.Drawn : null, CanGoOn: CanDeal(r));
    }

    private static CheatView Cheat(CheatRound r) => new(
        r.Stage, r.Hand, r.Hands, r.IsLastHand, r.Hints, (r.Stage == CheatStage.Playing && Bots.IsBot(r, r.Up)) || (r.Stage == CheatStage.Doubting && !Engine.Cheat.StillToSay(r).Any()) ? null : r.Deadline,
        r.Turn, Code(r.Rank), r.Pile.Count, r.Up, r.Claim is { } c ? Claim(r, c) : null, r.WentOut,
        r.Players.Select(p => Holder(r, p, done: r.Stage == CheatStage.Doubting && Engine.Cheat.StillToSay(r).All(x => x != p), r.IsOver ? r.Points.GetValueOrDefault(p.SeatId) : null)).ToList());

    private static CheatClaimView Claim(CheatRound r, CheatClaim c)
    {
        // What they really are is told only once somebody has doubted it.
        var turned = c.By is not null;
        return new(c.SeatId, NameOf(r, c.SeatId), Code(c.Rank), c.Cards.Count, turned ? Sorted(c.Cards) : null, turned ? c.IsTrue : null,
            c.By is { } by ? NameOf(r, by) : null, c.Took is { } took ? NameOf(r, took) : null, c.TookCards);
    }

    private static CheatHandView? CheatHand(ParlorState s, Guid seatId)
    {
        if (s.Cheat is not { IsOver: false } r || Engine.Cheat.Find(r, seatId) is not { } p) return null;
        // After the turn that's being played, in how many is it theirs?
        var turns = r.Up is { } up ? (r.Players.IndexOf(p) - r.Players.FindIndex(x => x.SeatId == up) + r.Players.Count) % r.Players.Count : 0;
        if (turns == 0 && r.Stage != CheatStage.Playing) turns = r.Players.Count;
        return new(s.Round, r.Hand, r.Turn, [.. p.Cards.OrderBy(c => Cards.Rank(c) % 14).ThenBy(c => c, StringComparer.Ordinal)], IsUp: r.Stage == CheatStage.Playing && r.Up == seatId,
            r.HandIsOver ? null : Code(Engine.Cheat.After(r.Rank, turns)), Engine.Cheat.MostAtOnce(r), CanDoubt: Engine.Cheat.CanDoubt(r, seatId), CanGoOn: r.Stage == CheatStage.Turned && ParlorEngine.CanGoOn(s), CanStartNext: CanDeal(r));
    }

    /// <summary>A rank the way it's on a card: "K".</summary>
    private static string Code(int rank) => $"{Cards.Pack[rank - 2][0]}";

    /// <summary>By suit, black and red in turn, and then by rank.</summary>
    private static List<string> Sorted(IEnumerable<string> cards) => [.. cards.OrderBy(c => "SHCD".IndexOf(Cards.Suit(c))).ThenBy(Cards.Rank)];
}
