using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Crazy Eights (#181), the way it has always been played with an ordinary pack: get rid of your cards.
///
/// - Five cards each, or seven with two players. Up to five play with one pack, and more with two.
/// - Lay a card of the same suit or the same rank as the one on the pile. An eight goes on anything, and whoever lays it
///   says which suit is next.
/// - Somebody who can't, or doesn't want to, draws one card. If there's something to lay then, they may. Rules differ about
///   this; drawing until something fits makes for very long hands, and for a table that waits.
/// - When there's nothing left to draw, the pile is shuffled, all but the card on top. If that doesn't help and nobody can
///   lay anything either, the hand is over.
/// - The first without cards ends the hand. What the others have left counts against them: 50 for an eight, 10 for a
///   picture card, 1 for an ace, and what's on them for the rest. After the last hand, the fewest wins.
/// </summary>
public static class CrazyEights
{
    /// <summary>Hands in a game when the host hasn't picked.</summary>
    public const int UsualHands = 3;

    /// <summary>More players than this, and it takes a second pack.</summary>
    public const int OnePackFor = 5;

    /// <summary>How long a turn is, or null without a clock.</summary>
    public static TimeSpan? TimeToMove(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(12),
        Pace.Relaxed => TimeSpan.FromSeconds(50),
        _ => TimeSpan.FromSeconds(25),
    };

    /// <summary>How long a finished hand stays up before the next one.</summary>
    public static TimeSpan? TimeToLook(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(10),
        Pace.Relaxed => TimeSpan.FromSeconds(25),
        _ => TimeSpan.FromSeconds(15),
    };

    internal static EightsRound Deal(ParlorState s, CardTable? choice, SeededRandom rng, DateTimeOffset now)
    {
        var seats = Bots.Table(s, choice);
        var players = CardHolders.Sit(seats, rng);
        var r = new EightsRound
        {
            Seats = seats, Players = players, Packs = players.Count > OnePackFor ? 2 : 1, Began = players[^1].SeatId,
            Hands = choice is null ? UsualHands : choice.Hands, Hints = choice?.Hints ?? true,
        };
        DealHand(r, s, now);
        return r;
    }

    private static void DealHand(EightsRound r, ParlorState s, DateTimeOffset now)
    {
        r.Hand++;
        r.Stock = Cards.Shuffled(r.Packs, Seed(r, s));
        foreach (var p in r.Players)
        {
            p.Added = null;
            p.Cards = Take(r.Stock, r.Players.Count == 2 ? 7 : 5);
        }
        // An eight on top would leave the first player to guess which suit it stands for.
        var first = r.Stock.FindLastIndex(c => Cards.Rank(c) != Eight);
        r.Pile = [r.Stock[first]];
        r.Stock.RemoveAt(first);
        (r.Asked, r.Drawn, r.Last, r.Stuck, r.WentOut, r.Stage) = (null, null, null, 0, null, EightsStage.Playing);
        r.Began = CardHolders.After(r.Players, r.Began).SeatId;
        Up(r, s, Find(r, r.Began)!, now);
    }

    private static long Seed(EightsRound r, ParlorState s) => s.Seed + 7919L * s.Round + 104_729L * r.Hand + 1_299_709L * r.Shuffles;

    private static List<string> Take(List<string> stock, int count)
    {
        var cards = stock.GetRange(stock.Count - count, count);
        stock.RemoveRange(stock.Count - count, count);
        return cards;
    }

    public static CardHolder? Find(EightsRound r, Guid seatId) => r.Players.FirstOrDefault(p => p.SeatId == seatId);

    // ------------------------------------------------------------------ the rules

    public const int Eight = 8;

    /// <summary>What the next card has to match: the suit that was asked for, or the one on top.</summary>
    public static char SuitToFollow(EightsRound r) => r.Asked ?? Cards.Suit(r.Pile[^1]);

    public static bool Fits(string card, string top, char suit) => Cards.Rank(card) == Eight || Cards.Suit(card) == suit || (Cards.Rank(card) == Cards.Rank(top) && Cards.Rank(top) != Eight);

    public static bool Fits(EightsRound r, string card) => Fits(card, r.Pile[^1], SuitToFollow(r));

    /// <summary>There's something to draw: in the stock, or under the card on top.</summary>
    public static bool CanDraw(EightsRound r) => r.Drawn is null && r.Stock.Count + r.Pile.Count > 1;

    /// <summary>What it costs to be left with this card.</summary>
    public static int Cost(string card) => Cards.Rank(card) switch { Eight => 50, 14 => 1, >= 10 => 10, var n => n };

    internal static void Lay(EightsRound r, ParlorState s, LayCard c)
    {
        var p = Find(r, c.SeatId)!;
        if (!p.Cards.Contains(c.Card)) throw new GameRuleException("You don't have that card.");
        if (!Fits(r, c.Card)) throw new GameRuleException($"That doesn't fit. Lay a card of {Cards.SuitName(SuitToFollow(r))}{(r.Asked is null ? $", {Cards.Name(r.Pile[^1])}" : "")} or an eight.");
        if (Cards.Rank(c.Card) == Eight && c.Suit is not ('S' or 'H' or 'D' or 'C')) throw new GameRuleException("Say which suit is next.");
        p.Away = false;
        Lay(r, s, p, c.Card, c.Suit, c.Now);
    }

    private static void Lay(EightsRound r, ParlorState s, CardHolder p, string card, char? suit, DateTimeOffset now)
    {
        p.Cards.Remove(card);
        r.Pile.Add(card);
        r.Asked = Cards.Rank(card) == Eight ? suit : null;
        (r.Last, r.Stuck) = (new(p.SeatId, EightsMove.Laid, card), 0);
        if (p.Cards.Count == 0) EndHand(r, s, p.SeatId, now);
        else Up(r, s, CardHolders.After(r.Players, p.SeatId), now);
    }

    internal static void Draw(EightsRound r, ParlorState s, DrawOrPass c)
    {
        var p = Find(r, c.SeatId)!;
        p.Away = false;
        DrawOrPass(r, s, p, c.Now);
    }

    /// <summary>Draws a card; or ends the turn of someone who already has, or can't.</summary>
    private static void DrawOrPass(EightsRound r, ParlorState s, CardHolder p, DateTimeOffset now)
    {
        if (CanDraw(r))
        {
            if (r.Stock.Count == 0) Reshuffle(r, s);
            var card = Take(r.Stock, 1)[0];
            p.Cards.Add(card);
            (r.Last, r.Stuck) = (new(p.SeatId, EightsMove.Drew), 0);
            if (p.Cards.Any(x => Fits(r, x)))
            {
                (r.Drawn, r.Turn) = (card, r.Turn + 1);
                r.Deadline = CardHolders.Until(r, p, TimeToMove(s.Pace), now);
                return;
            }
        }
        else if (r.Drawn is null)
        {
            (r.Last, r.Stuck) = (new(p.SeatId, EightsMove.Passed), r.Stuck + 1);
            if (r.Stuck >= r.Players.Count) { EndHand(r, s, null, now); return; }
        }
        Up(r, s, CardHolders.After(r.Players, p.SeatId), now);
    }

    private static void Reshuffle(EightsRound r, ParlorState s)
    {
        r.Shuffles++;
        var under = r.Pile.Take(r.Pile.Count - 1).ToList();
        r.Stock = new SeededRandom(Seed(r, s)).Pick(under, under.Count);
        r.Pile = [r.Pile[^1]];
    }

    private static void Up(EightsRound r, ParlorState s, CardHolder next, DateTimeOffset now)
    {
        (r.Up, r.Drawn) = (next.SeatId, null);
        r.Turn++;
        r.Deadline = CardHolders.Until(r, next, TimeToMove(s.Pace), now);
    }

    internal static void TimeIsUp(EightsRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == EightsStage.HandOver) { Next(r, s, now); return; }
        var p = Find(r, r.Up!.Value)!;
        if (!Bots.IsBot(r, p.SeatId))
        {
            p.Away = true;
            DrawOrPass(r, s, p, now);
            if (r.Up == p.SeatId && r.Drawn is not null) DrawOrPass(r, s, p, now); // they won't be laying it
        }
        else if (CardHints.Eights(r, p) is { Card: { } card } advice) Lay(r, s, p, card, advice.Suit, now);
        else DrawOrPass(r, s, p, now);
    }

    internal static void SomeoneLeft(EightsRound r, ParlorState s, Guid seatId, DateTimeOffset now)
    {
        if (r.IsOver || Find(r, seatId) is not { } p) return;
        var next = CardHolders.After(r.Players, seatId);
        if (r.Began == seatId) r.Began = r.Players[(r.Players.IndexOf(p) + r.Players.Count - 1) % r.Players.Count].SeatId; // so the next hand still begins with the right one
        r.Players.Remove(p);
        r.Seats.RemoveAll(x => x.SeatId == seatId);
        if (r.Players.Count < 2) { Finish(r, s); return; }
        if (r.Stage != EightsStage.Playing) return;
        r.Pile.InsertRange(0, p.Cards); // under the pile, so that they come back
        if (r.Up == seatId) Up(r, s, next, now);
    }

    private static void EndHand(EightsRound r, ParlorState s, Guid? wentOut, DateTimeOffset now)
    {
        (r.Stage, r.Up, r.Drawn, r.WentOut) = (EightsStage.HandOver, null, null, wentOut);
        foreach (var p in r.Players)
        {
            p.Added = p.Cards.Sum(Cost);
            p.Against += p.Added.Value;
        }
        r.Deadline = now + TimeToLook(s.Pace);
        if (wentOut is { } first) s.Tally.Add(Feats.WentOut, first);
    }

    internal static void Next(EightsRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.IsLastHand) Finish(r, s);
        else DealHand(r, s, now);
    }

    private static void Finish(EightsRound r, ParlorState s)
    {
        r.CallOff();
        CardPlaces.Award(s, r.Points, r.Players.Select(p => (p.SeatId, -p.Against)));
    }
}
