using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Cheat (#181), one of the old ones, with an ordinary pack: get rid of your cards, and don't get caught.
///
/// - All the cards are dealt. Up to five play with one pack, and more with two.
/// - The first puts down aces, the next twos, and so on round the table; after the kings it's aces again. They go face
///   down, one to four of them (eight with two packs), and whoever puts them down says how many. Somebody who has none, or
///   likes to live dangerously, puts down something else.
/// - Anybody can doubt it. Then the cards are turned over: whoever was wrong takes them, and everything under them.
/// - At the table the first one to shout is the one. Here everyone else says "Cheat!" or lets it go, on their own phone,
///   and it goes on when everybody has, or after a few seconds. The first tap that gets here counts.
/// - The first without cards ends the hand, once nobody doubts their last ones or whoever does is wrong. What the others
///   have left counts against them, a point for every card. After the last hand, the fewest wins.
/// - Cheat can go on forever: a big pile is somebody's again the moment it's picked up. So a hand also ends when everybody
///   could have put down every rank twice.
/// - Bots (#181) say what they think last, when all the people have let it go. Doubting is half the fun, and a machine is
///   always first.
/// </summary>
public static class Cheat
{
    /// <summary>Hands in a game when the host hasn't picked. One is already a while.</summary>
    public const int UsualHands = 1;

    /// <summary>More players than this, and it takes a second pack.</summary>
    public const int OnePackFor = 5;

    /// <summary>How long they have to put something down, or null without a clock.</summary>
    public static TimeSpan? TimeToMove(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(15),
        Pace.Relaxed => TimeSpan.FromSeconds(60),
        _ => TimeSpan.FromSeconds(30),
    };

    /// <summary>How long the others have to doubt it.</summary>
    public static TimeSpan? TimeToDoubt(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(6),
        Pace.Relaxed => TimeSpan.FromSeconds(20),
        _ => TimeSpan.FromSeconds(10),
    };

    /// <summary>How long the turned cards stay up.</summary>
    public static TimeSpan? TimeToGasp(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(5),
        Pace.Relaxed => TimeSpan.FromSeconds(12),
        _ => TimeSpan.FromSeconds(7),
    };

    internal static CheatRound Deal(ParlorState s, CardTable? choice, SeededRandom rng, DateTimeOffset now)
    {
        var seats = Bots.Table(s, choice);
        var players = CardHolders.Sit(seats, rng);
        var r = new CheatRound
        {
            Seats = seats, Players = players, Packs = players.Count > OnePackFor ? 2 : 1, Began = players[^1].SeatId,
            Hands = choice is null ? UsualHands : choice.Hands, Hints = choice?.Hints ?? true,
        };
        DealHand(r, s, now);
        return r;
    }

    private static void DealHand(CheatRound r, ParlorState s, DateTimeOffset now)
    {
        r.Hand++;
        r.Began = CardHolders.After(r.Players, r.Began).SeatId;
        foreach (var p in r.Players) (p.Cards, p.Added) = ([], null);
        // One by one, starting with whoever begins: when it doesn't come out even, they have one more.
        var to = Find(r, r.Began)!;
        foreach (var card in Cards.Shuffled(r.Packs, s.Seed + 7919L * s.Round + 104_729L * r.Hand))
        {
            to.Cards.Add(card);
            to = CardHolders.After(r.Players, to.SeatId);
        }
        (r.Pile, r.Claim, r.Turns, r.WentOut, r.Rank) = ([], null, 0, null, 13);
        Up(r, s, Find(r, r.Began)!, now);
    }

    public static CardHolder? Find(CheatRound r, Guid seatId) => r.Players.FirstOrDefault(p => p.SeatId == seatId);

    /// <summary>Aces after kings, and twos after aces.</summary>
    public static int After(int rank, int turns = 1) => (rank - 2 + turns) % 13 + 2;

    /// <summary>As many as there are of one rank.</summary>
    public static int MostAtOnce(CheatRound r) => 4 * r.Packs;

    /// <summary>Turns in a hand before it has been long enough.</summary>
    public static int MostTurns(CheatRound r) => 2 * 13 * Math.Min(r.Players.Count, 4);

    /// <summary>They can still say what they think of the cards on the table.</summary>
    public static bool CanDoubt(CheatRound r, Guid seatId) =>
        r is { Stage: CheatStage.Doubting, Claim: { } claim } && claim.SeatId != seatId && Find(r, seatId) is not null && !claim.Believed.Contains(seatId);

    /// <summary>Who everybody is waiting for. Not for bots, and not for somebody who let their own turn run out.</summary>
    public static IEnumerable<CardHolder> StillToSay(CheatRound r) => r.Players.Where(p => CanDoubt(r, p.SeatId) && !p.Away && !Bots.IsBot(r, p.SeatId));

    // ------------------------------------------------------------------ playing

    internal static void PutDown(CheatRound r, ParlorState s, PutDown c)
    {
        var p = Find(r, c.SeatId)!;
        if (c.Cards.Count == 0) throw new GameRuleException("Put at least one card down.");
        if (c.Cards.Count > MostAtOnce(r)) throw new GameRuleException($"There are only {MostAtOnce(r)} {Cards.RankNames(r.Rank)}. Put down that many at most.");
        if (c.Cards.GroupBy(x => x).Any(g => g.Count() > p.Cards.Count(x => x == g.Key))) throw new GameRuleException("You don't have those cards.");
        p.Away = false;
        PutDown(r, s, p, c.Cards, c.Now);
    }

    private static void PutDown(CheatRound r, ParlorState s, CardHolder p, IReadOnlyList<string> cards, DateTimeOffset now)
    {
        foreach (var card in cards) p.Cards.Remove(card);
        r.Claim = new() { SeatId = p.SeatId, Rank = r.Rank, Cards = [.. cards] };
        r.Stage = CheatStage.Doubting;
        // With nobody but bots to doubt it, they don't need that long.
        r.Deadline = now + (StillToSay(r).Any() ? TimeToDoubt(s.Pace) : Bots.Thinks);
    }

    /// <summary>"Cheat!" or nothing to say.</summary>
    internal static void Doubt(CheatRound r, ParlorState s, DoubtIt c)
    {
        Find(r, c.SeatId)!.Away = false;
        if (c.Cheat) Turn(r, s, c.SeatId, c.Now);
        else
        {
            r.Claim!.Believed.Add(c.SeatId);
            if (!StillToSay(r).Any()) AskTheBots(r, s, c.Now);
        }
    }

    /// <summary>The people have let it go. The first bot after whoever put them down that doubts it says so.</summary>
    private static void AskTheBots(CheatRound r, ParlorState s, DateTimeOffset now)
    {
        var at = r.Players.FindIndex(p => p.SeatId == r.Claim!.SeatId);
        foreach (var p in Enumerable.Range(1, r.Players.Count - 1).Select(i => r.Players[(at + i) % r.Players.Count]))
        {
            if (!Bots.IsBot(r, p.SeatId) || !CheatHints.Doubt(CardHints.Seen(r, p), Mood(r, s, p)).Cheat) continue;
            Turn(r, s, p.SeatId, now);
            return;
        }
        Settle(r, s, now);
    }

    /// <summary>
    /// −1 to 1: how suspicious a bot is this time. Without it, anybody could work out exactly how far they can go.
    /// </summary>
    private static double Mood(CheatRound r, ParlorState s, CardHolder p) =>
        new SeededRandom(s.Seed + 7919L * s.Round + 1_299_709L * r.Turn + 104_729L * r.Players.IndexOf(p)).Next(201) / 100.0 - 1;

    /// <summary>The cards are turned over, and whoever was wrong takes everything.</summary>
    private static void Turn(CheatRound r, ParlorState s, Guid by, DateTimeOffset now)
    {
        var claim = r.Claim!;
        var loser = Find(r, claim.IsTrue ? by : claim.SeatId)!;
        (claim.By, claim.Took, claim.TookCards) = (by, loser.SeatId, r.Pile.Count + claim.Cards.Count);
        loser.Cards.AddRange([.. r.Pile.Select(x => x.Card), .. claim.Cards]);
        r.Pile = [];
        if (!claim.IsTrue)
        {
            r.Caught[claim.SeatId] = r.Caught.GetValueOrDefault(claim.SeatId) + 1;
            r.Catches[by] = r.Catches.GetValueOrDefault(by) + 1;
        }
        (r.Stage, r.Deadline) = (CheatStage.Turned, now + TimeToGasp(s.Pace));
    }

    /// <summary>It's settled one way or the other: they're out, or the next one is up.</summary>
    internal static void Settle(CheatRound r, ParlorState s, DateTimeOffset now)
    {
        var claim = r.Claim!;
        if (claim.By is null) r.Pile.AddRange(claim.Cards.Select(c => new CheatCard(claim.SeatId, c)));
        r.Claim = null;
        if (Find(r, claim.SeatId) is { Cards.Count: 0 }) EndHand(r, s, claim.SeatId, now);
        else if (r.Turns >= MostTurns(r)) EndHand(r, s, null, now);
        else Up(r, s, CardHolders.After(r.Players, claim.SeatId), now);
    }

    private static void Up(CheatRound r, ParlorState s, CardHolder next, DateTimeOffset now)
    {
        (r.Up, r.Rank, r.Stage) = (next.SeatId, After(r.Rank), CheatStage.Playing);
        r.Turn++;
        r.Turns++;
        r.Deadline = CardHolders.Until(r, next, TimeToMove(s.Pace), now);
    }

    internal static void TimeIsUp(CheatRound r, ParlorState s, DateTimeOffset now)
    {
        switch (r.Stage)
        {
            case CheatStage.Playing:
                // Something has to go down, so whoever is away plays like a bot: with what a hint would have told them.
                var p = Find(r, r.Up!.Value)!;
                var bot = Bots.IsBot(r, p.SeatId);
                p.Away = !bot;
                PutDown(r, s, p, CheatHints.PutDown(CardHints.Seen(r, p), bot ? Mood(r, s, p) : 0).Cards, now);
                break;
            case CheatStage.Doubting: AskTheBots(r, s, now); break;
            case CheatStage.Turned: Settle(r, s, now); break;
            case CheatStage.HandOver: Next(r, s, now); break;
        }
    }

    internal static void SomeoneLeft(CheatRound r, ParlorState s, Guid seatId, DateTimeOffset now)
    {
        if (r.IsOver || Find(r, seatId) is not { } p) return;
        var (next, before) = (CardHolders.After(r.Players, seatId), r.Players[(r.Players.IndexOf(p) + r.Players.Count - 1) % r.Players.Count]);
        if (r.Began == seatId) r.Began = before.SeatId; // so the next hand still begins with the right one
        r.Players.Remove(p);
        r.Seats.RemoveAll(x => x.SeatId == seatId);
        if (r.Players.Count < 2) { Finish(r, s); return; }
        if (r.Stage == CheatStage.HandOver) return;
        r.Pile.InsertRange(0, p.Cards.Select(c => new CheatCard(seatId, c)));
        if (r.Up == seatId)
        {
            if (r.Claim is { By: null } claim) r.Pile.AddRange(claim.Cards.Select(c => new CheatCard(seatId, c)));
            r.Claim = null;
            Up(r, s, next, now);
        }
        else if (r.Stage == CheatStage.Doubting && !StillToSay(r).Any()) AskTheBots(r, s, now);
        else if (r.Stage == CheatStage.Turned && (r.Claim!.By == seatId || r.Claim.Took == seatId)) Settle(r, s, now);
    }

    private static void EndHand(CheatRound r, ParlorState s, Guid? wentOut, DateTimeOffset now)
    {
        (r.Stage, r.Up, r.Claim, r.WentOut) = (CheatStage.HandOver, null, null, wentOut);
        foreach (var p in r.Players)
        {
            p.Added = p.Cards.Count;
            p.Against += p.Added.Value;
        }
        r.Deadline = now + CrazyEights.TimeToLook(s.Pace);
        if (wentOut is { } first) s.Tally.Add(Feats.WentOut, first);
    }

    internal static void Next(CheatRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.IsLastHand) Finish(r, s);
        else DealHand(r, s, now);
    }

    private static void Finish(CheatRound r, ParlorState s)
    {
        r.CallOff();
        CardPlaces.Award(s, r.Points, r.Players.Select(p => (p.SeatId, -p.Against)));
    }
}
