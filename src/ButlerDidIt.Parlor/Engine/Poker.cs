using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Poker (#165): no-limit Texas hold'em, as many hands as the host likes, for bragging rights. One pack of cards, shuffled
/// for every hand, so no card is ever in two places.
///
/// - Everyone gets two cards, seen on their own phone only. Five more come to the TV: three, then one, then one, with a
///   round of betting before, between and after. The best five of the seven win.
/// - Two players put in the blinds before the cards come, so there's always something to play for. They go up every two
///   hands, which keeps an evening from taking all night.
/// - A raise is at least as big as the one before it. Someone who is all in for less than that hasn't really raised:
///   whoever already had their say can call it, and not raise again.
/// - Someone all in can win from each of the others only what they put in themselves. The rest is a side pot between the
///   players who did put in more.
/// - Out of chips is out of the game. It's over when one player has everything, after the last hand, or when the host
///   says this hand is the last.
/// - Time running out checks when that's free and folds when it isn't. A bot's turn (#181) is over when its time is, too:
///   that's when it makes its move.
/// </summary>
public static class Poker
{
    public const int StartWith = 1_000;

    /// <summary>Hands in a game when the host hasn't picked.</summary>
    public const int UsualHands = 10;

    /// <summary>The small blind: each amount for two hands. The big blind is twice that.</summary>
    private static readonly int[] SmallBlinds = [10, 20, 30, 50, 100, 150];

    /// <summary>The most someone who let their last turn run out gets for the next, so the table doesn't wait for them every time.</summary>
    private static readonly TimeSpan TimeForTheAway = TimeSpan.FromSeconds(5);

    /// <summary>How long a turn is, or null without a clock.</summary>
    public static TimeSpan? TimeToMove(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(15),
        Pace.Relaxed => TimeSpan.FromSeconds(60),
        _ => TimeSpan.FromSeconds(30),
    };

    /// <summary>How long a finished hand stays up before the next one.</summary>
    public static TimeSpan? TimeToLook(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(10),
        Pace.Relaxed => TimeSpan.FromSeconds(25),
        _ => TimeSpan.FromSeconds(15),
    };

    internal static PokerRound Deal(ParlorState s, CardTable? choice, SeededRandom rng, DateTimeOffset now)
    {
        var seats = Bots.Table(s, choice);
        var table = rng.Pick(seats, seats.Count); // where people sit is luck too
        var r = new PokerRound
        {
            Seats = table,
            Players = table.Select(p => new PokerPlayer { SeatId = p.SeatId, Chips = StartWith }).ToList(),
            Hands = choice is null ? UsualHands : choice.Hands,
            Hints = choice?.Hints ?? true,
            Button = table[^1].SeatId, // so the first hand's is the first seat's
        };
        DealHand(r, s, now);
        return r;
    }

    public static PokerPlayer? Find(PokerRound r, Guid seatId) => r.Players.FirstOrDefault(p => p.SeatId == seatId);

    // ------------------------------------------------------------------ dealing

    private static void DealHand(PokerRound r, ParlorState s, DateTimeOffset now)
    {
        r.Hand++;
        r.SmallBlind = SmallBlinds[Math.Min((r.Hand - 1) / 2, SmallBlinds.Length - 1)];
        r.BigBlind = 2 * r.SmallBlind;
        r.Button = After(r, r.Button).First(p => p.Chips > 0).SeatId; // before anyone who left is taken away: it might be theirs
        r.Players.RemoveAll(p => p.Gone);
        r.Seats.RemoveAll(x => Find(r, x.SeatId) is null);

        foreach (var p in r.Players)
        {
            (p.Cards, p.Folded, p.Street, p.InPot, p.Acted, p.LastMove) = ([], false, 0, 0, false, null);
            (p.Began, p.Shows, p.Won) = (p.Chips, false, 0);
        }
        var pack = new Queue<string>(new SeededRandom(s.Seed + 7919L * s.Round + 104_729L * r.Hand).Pick(Cards.Pack, Cards.Pack.Count));
        var table = After(r, r.Button).Where(p => p.Chips > 0).ToList(); // from the dealer's left, the dealer last
        foreach (var p in table) p.Cards = [pack.Dequeue(), pack.Dequeue()];
        r.Board = [.. Enumerable.Range(0, 5).Select(_ => pack.Dequeue())];
        (r.Shown, r.Pots, r.Stage) = (0, [], PokerStage.Betting);

        // With two players the dealer has the small blind, and is first before the board comes and last after.
        var (small, big) = table.Count == 2 ? (table[1], table[0]) : (table[0], table[1]);
        PutIn(small, r.SmallBlind);
        PutIn(big, r.BigBlind);
        (r.Bet, r.LastRaise) = (r.BigBlind, r.BigBlind);
        Advance(r, s, big.SeatId, now);
    }

    /// <summary>Everyone once round the table, starting with whoever is left of this seat and ending with the seat itself.</summary>
    private static IEnumerable<PokerPlayer> After(PokerRound r, Guid seatId)
    {
        var at = r.Players.FindIndex(p => p.SeatId == seatId);
        return Enumerable.Range(1, r.Players.Count).Select(i => r.Players[(at + i) % r.Players.Count]);
    }

    private static void PutIn(PokerPlayer p, int chips)
    {
        chips = Math.Min(chips, p.Chips); // what's left is all in
        p.Chips -= chips;
        p.Street += chips;
        p.InPot += chips;
    }

    // ------------------------------------------------------------------ betting

    /// <summary>What it costs to stay in: what's missing, or everything they have.</summary>
    public static int ToCall(PokerRound r, PokerPlayer p) => Math.Min(r.Bet - p.Street, p.Chips);

    /// <summary>
    /// What they can raise the bet to, smallest and largest; or null when they can't. The largest is all in, which may be
    /// less than a real raise.
    /// </summary>
    public static (int Least, int Most)? CanRaiseTo(PokerRound r, PokerPlayer p)
    {
        var most = p.Street + p.Chips;
        if (p.Acted || most <= r.Bet) return null;
        // Nobody is left to call it: everyone else still in has put in all they had.
        if (!r.Players.Any(x => x != p && x.IsLive && x.Chips > 0)) return null;
        return (Math.Min(r.Bet + r.LastRaise, most), most);
    }

    internal static void Move(PokerRound r, ParlorState s, MakePokerMove c)
    {
        var p = Find(r, c.SeatId)!;
        p.Away = false;
        Do(r, p, c.Move, c.To);
        Advance(r, s, p.SeatId, c.Now);
    }

    private static void Do(PokerRound r, PokerPlayer p, PokerMove move, int to = 0)
    {
        switch (move)
        {
            case PokerMove.Fold:
                p.Folded = true;
                break;
            case PokerMove.Check:
                if (r.Bet > p.Street) throw new GameRuleException($"It's {ToCall(r, p)} chips to stay in.");
                break;
            case PokerMove.Call:
                if (r.Bet <= p.Street) throw new GameRuleException("There's nothing to call. You can check.");
                PutIn(p, r.Bet - p.Street);
                break;
            case PokerMove.Raise:
                if (CanRaiseTo(r, p) is not { } range) throw new GameRuleException("You can't raise now.");
                if (to < range.Least || to > range.Most) throw new GameRuleException($"Raise to between {range.Least} and {range.Most} chips.");
                PutIn(p, to - p.Street);
                if (to - r.Bet >= r.LastRaise)
                {
                    r.LastRaise = to - r.Bet;
                    foreach (var other in r.Players) other.Acted = false; // a real raise: everyone has their say again
                }
                r.Bet = to;
                break;
            default:
                throw new GameRuleException("Fold, check, call or raise.");
        }
        p.Acted = true;
        p.LastMove = move;
    }

    /// <summary>On to the next player who has something to decide; or the next card; or the end of the hand.</summary>
    private static void Advance(PokerRound r, ParlorState s, Guid from, DateTimeOffset now)
    {
        r.Turn++;
        while (true)
        {
            if (r.Players.Count(p => p.IsLive) == 1) { EndHand(r, s, now); return; }
            if (After(r, from).FirstOrDefault(p => HasToDecide(r, p)) is { } next)
            {
                r.Up = next.SeatId;
                var time = TimeToMove(s.Pace);
                r.Deadline = now + (Bots.IsBot(r, next.SeatId) ? Bots.Thinks : next.Away && time > TimeForTheAway ? TimeForTheAway : time);
                return;
            }
            if (r.Shown == r.Board.Count) { EndHand(r, s, now); return; }
            // Three cards, then one, then one. With everyone all in this goes straight on to the last.
            r.Shown = r.Shown == 0 ? 3 : r.Shown + 1;
            (r.Bet, r.LastRaise) = (0, r.BigBlind);
            foreach (var p in r.Players) (p.Street, p.Acted, p.LastMove) = (0, false, null);
            from = r.Button;
        }
    }

    private static bool HasToDecide(PokerRound r, PokerPlayer p)
    {
        if (!p.IsLive || p.Chips == 0 || (p.Acted && p.Street >= r.Bet)) return false;
        // The last one with chips left has nothing to decide once they've matched everybody: there's nobody to bet against.
        var others = r.Players.Where(x => x != p && x.IsLive).ToList();
        return others.Any(x => x.Chips > 0) || p.Street < others.Max(x => x.Street);
    }

    internal static void TimeIsUp(PokerRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == PokerStage.HandOver) { Next(r, s, now); return; }
        var p = Find(r, r.Up!.Value)!;
        if (Bots.IsBot(r, p.SeatId))
        {
            var advice = CardHints.Poker(r, p);
            Do(r, p, advice.Move, advice.To);
        }
        else
        {
            p.Away = true;
            Do(r, p, r.Bet > p.Street ? PokerMove.Fold : PokerMove.Check);
        }
        Advance(r, s, p.SeatId, now);
    }

    /// <summary>They fold, and take what's in front of them along. What they'd put in stays in the pot.</summary>
    internal static void SomeoneLeft(PokerRound r, ParlorState s, Guid seatId, DateTimeOffset now)
    {
        if (r.IsOver || Find(r, seatId) is not { Gone: false } p) return;
        var (wasLive, wasUp) = (p.IsLive, r.Up == seatId);
        (p.Gone, p.Folded, p.Chips, p.Shows) = (true, true, 0, false);
        if (r.Stage != PokerStage.Betting || !wasLive) return;
        // If it wasn't their turn, whoever is up keeps the turn and the clock, unless that leaves them nothing to decide.
        if (wasUp) Advance(r, s, seatId, now);
        else if (r.Players.Count(x => x.IsLive) == 1 || !HasToDecide(r, Find(r, r.Up!.Value)!)) Advance(r, s, r.Up!.Value, now);
    }

    // ------------------------------------------------------------------ paying out

    private static void EndHand(PokerRound r, ParlorState s, DateTimeOffset now)
    {
        (r.Up, r.Stage, r.Deadline) = (null, PokerStage.HandOver, now + TimeToLook(s.Pace));
        GiveBackUncalled(r);

        var live = r.Players.Where(p => p.IsLive).ToList();
        var showdown = live.Count > 1;
        var hands = showdown ? live.ToDictionary(p => p.SeatId, p => PokerHands.Best([.. p.Cards, .. r.Board])) : [];
        foreach (var p in live) p.Shows = showdown;

        foreach (var (chips, players) in Pots(r))
        {
            var best = showdown ? players.Max(p => hands[p.SeatId].Score) : 0;
            var winners = showdown ? players.Where(p => hands[p.SeatId].Score == best).ToList() : players;
            // Chips that don't divide go to whoever sits closest to the dealer's left.
            var left = chips % winners.Count;
            foreach (var p in After(r, r.Button).Where(winners.Contains))
            {
                p.Won += chips / winners.Count + (left-- > 0 ? 1 : 0);
            }
            r.Pots.Add(new(chips, winners.Select(p => p.SeatId).ToList(), showdown ? hands[winners[0].SeatId].Name : null));
        }
        foreach (var p in r.Players) p.Chips += p.Won;
        foreach (var p in r.Players.Where(p => p is { Chips: 0, OutIn: null, Gone: false })) p.OutIn = r.Hand;
    }

    /// <summary>What nobody matched was never in play: it goes back, rather than being "won".</summary>
    private static void GiveBackUncalled(PokerRound r)
    {
        var most = r.Players.MaxBy(p => p.InPot)!;
        var matched = r.Players.Where(p => p != most).Max(p => p.InPot);
        if (most.Gone || most.InPot <= matched) return;
        most.Chips += most.InPot - matched;
        most.InPot = matched;
    }

    /// <summary>The main pot and the side pots, with the players who can win each.</summary>
    private static List<(int Chips, List<PokerPlayer> Players)> Pots(PokerRound r)
    {
        var pots = new List<(int Chips, List<PokerPlayer> Players)>();
        var live = r.Players.Where(p => p.IsLive).ToList();
        var below = 0;
        foreach (var level in live.Select(p => p.InPot).Distinct().Order())
        {
            // From everyone, folded or not, the slice between the last level and this one.
            pots.Add((r.Players.Sum(p => Math.Min(p.InPot, level) - Math.Min(p.InPot, below)), live.Where(p => p.InPot >= level).ToList()));
            below = level;
        }
        // Someone who left may have put in more than anyone still playing. It's nobody's now, so it goes to the last pot.
        pots[^1] = (pots[^1].Chips + r.Players.Sum(p => Math.Max(0, p.InPot - below)), pots[^1].Players);
        return pots;
    }

    /// <summary>Whoever kept their cards to themselves can still put them on the table: to prove a point, or a bluff.</summary>
    internal static void Show(PokerRound r, ShowCards c)
    {
        if (Find(r, c.SeatId) is not { Cards.Count: > 0, Gone: false } p) throw new GameRuleException("You have no cards to show.");
        p.Shows = true;
    }

    internal static void Next(PokerRound r, ParlorState s, DateTimeOffset now)
    {
        if (!r.IsLastHand) { DealHand(r, s, now); return; }
        (r.Stage, r.Deadline) = (PokerStage.Scores, null);
        // By chips; then, among those who are out, whoever lasted longest, and had more when they went.
        CardPlaces.Award(s, r.Points, r.Players.Where(p => !p.Gone).Select(p => (p.SeatId, (p.Chips, p.OutIn ?? int.MaxValue, p.Began))));
    }
}
