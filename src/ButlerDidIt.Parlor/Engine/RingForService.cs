using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Ring for Service (#176): trivia, in two ways.
///
/// Everyone answers (#186), which is how it's played unless the host picks the other one:
/// - The whole question goes up, and nobody can answer before there's been time to read it. Then the bell rings, and the
///   same four answers are on every phone and on the TV.
/// - Everybody picks one, once. The fastest right answer is three tips, the next one two, and any other right answer one.
///   A wrong one costs nothing, so everyone can have a go at every question.
/// - It's told when everybody has answered, or when the time is up.
///
/// First to ring:
/// - A question goes up on the TV word by word, and every phone is a bell. The first ring stops the question where it
///   was: whoever rings early is guessing what it was going to ask.
/// - They pick from four answers on their own phone. Right is two tips. Wrong costs one (never below nothing), the rest
///   of the question goes up, and the others can ring. Everyone has one try at each question.
/// - Running out of time counts as wrong. Otherwise ringing only to keep the others from ringing would be free.
/// - Nobody knows it, or nobody is left to ring: the TV tells, and the next question comes by itself.
///
/// Either way, most tips takes 3 points to the evening, then 2, then 1.
///
/// The server has the last word on who was first: rings are handled one at a time, in the order they get here. A ring
/// says how many tries it has seen, so one that was on its way when somebody else rang doesn't count for the next chance.
/// </summary>
public static class RingForService
{
    public const int QuestionsPerRound = 10;
    public const int RightAnswer = 2;
    public const int WrongAnswer = 1;

    /// <summary>When everyone answers: what the fastest right answers are worth, and after those, every other one.</summary>
    public static readonly IReadOnlyList<int> FastestFirst = [3, 2];
    public const int AlsoRight = 1;

    /// <summary>About as fast as the TV reads them out loud.</summary>
    public static readonly TimeSpan PerWord = TimeSpan.FromMilliseconds(350);

    /// <summary>Between the last word and the answers, when everyone answers.</summary>
    private static readonly TimeSpan Breath = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// A phone says itself how long its player took, because one that's far away gets the question later and its answer is
    /// on the way for longer. It's believed up to here: more than this isn't the connection.
    /// </summary>
    private static readonly TimeSpan OnTheWay = TimeSpan.FromSeconds(1);

    /// <summary>How the clocks of two machines can differ when a pick is made the moment the answers open.</summary>
    private static readonly TimeSpan Leeway = TimeSpan.FromMilliseconds(500);

    /// <summary>How long the butler gets to open the round, when it's here: once the questions are being read, it's too late.</summary>
    private static readonly TimeSpan ButlerOpens = TimeSpan.FromSeconds(10);

    /// <summary>How long each part lasts, or null without a clock. Asking counts from when the whole question is up.</summary>
    public static TimeSpan? TimeFor(Pace pace, RingStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, RingStage.Asking) => TimeSpan.FromSeconds(7),
        (Pace.Quick, RingStage.Answering) => TimeSpan.FromSeconds(6),
        (Pace.Quick, _) => TimeSpan.FromSeconds(5),
        (Pace.Relaxed, RingStage.Asking) => TimeSpan.FromSeconds(20),
        (Pace.Relaxed, RingStage.Answering) => TimeSpan.FromSeconds(18),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(10),
        (_, RingStage.Asking) => TimeSpan.FromSeconds(12),
        (_, RingStage.Answering) => TimeSpan.FromSeconds(10),
        _ => TimeSpan.FromSeconds(7),
    };

    internal static RingRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, RingStyle style, DateTimeOffset now)
    {
        if (!Enum.IsDefined(style)) throw new GameRuleException("Pick who gets to answer.");
        var (own, ours) = (s.Deck?.RingForService ?? [], decks.RingForService.For(s.Rating));
        var dealt = ParlorEngine.Prompts(s, own.Select(q => q.Question).ToList(), ours.Select(q => q.Question).ToList(), rng, QuestionsPerRound);
        return new RingRound
        {
            Style = style,
            Seats = s.ToDeal.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList(),
            Questions = dealt.Select(text =>
            {
                var card = own.Concat(ours).First(q => q.Question == text);
                var answers = rng.Pick([card.Answer, .. card.Wrong], 1 + card.Wrong.Count);
                return new RingQuestion { Text = text, Answers = answers, Right = answers.IndexOf(card.Answer), Note = card.Note };
            }).ToList(),
            Deadline = now + TimeFor(s.Pace, RingStage.Ready) + (s.AiHost.On ? ButlerOpens : TimeSpan.Zero),
        };
    }

    /// <summary>What to tell people who haven't played it: the two ways are different games.</summary>
    public static string HowItGoes(RingStyle style) => style == RingStyle.Everyone ? ParlorGames.RingForService.Summary
        : "Trivia with a bell. The question goes up word by word, and the first to ring answers it. Right earns two tips, wrong costs one, and early means guessing what it was going to ask.";

    /// <summary>When everyone answers: the moment the answers go up. Until then there's only the question.</summary>
    public static DateTimeOffset OpensAt(RingRound r) => r.AskedAt + r.Now!.Words * PerWord + Breath;

    /// <summary>It's their turn to pick an answer: everybody's once the answers are open, or only whoever rang.</summary>
    public static bool CanAnswer(RingRound r, Guid seat, DateTimeOffset now) => r.Style == RingStyle.Everyone
        ? r.Stage == RingStage.Asking && r.Seats.Any(x => x.SeatId == seat) && !IsOut(r, seat) && now >= OpensAt(r) - Leeway
        : r.Stage == RingStage.Answering && r.RangBy == seat;

    /// <summary>In the round, and hasn't had their try at this question or said they don't know it.</summary>
    public static bool CanRing(RingRound r, Guid seat) =>
        r is { Style: RingStyle.FirstToRing, Stage: RingStage.Asking } && r.Seats.Any(x => x.SeatId == seat) && !IsOut(r, seat);

    /// <summary>Done with this question, one way or another.</summary>
    public static bool IsOut(RingRound r, Guid seat) => r.Passed.Contains(seat) || r.Tries.Any(t => t.SeatId == seat) || r.Picks.Any(p => p.SeatId == seat);

    /// <summary>The answers that are left to choose from: what somebody already got wrong is no use to anyone.</summary>
    public static IEnumerable<int> Left(RingRound r) => Enumerable.Range(0, r.Now!.Answers.Count).Where(i => r.Tries.All(t => t.Choice != i));

    /// <summary>How many words of the question are up. After a wrong answer, all of them.</summary>
    private static int WordsAt(RingRound r, DateTimeOffset now) =>
        r.Tries.Count > 0 ? r.Now!.Words : Math.Clamp((int)((now - r.AskedAt) / PerWord) + 1, 1, r.Now!.Words);

    // ------------------------------------------------------------------ the bell

    internal static void Ring(RingRound r, ParlorState s, RingBell c)
    {
        if (r.Seats.All(x => x.SeatId != c.SeatId)) throw new GameRuleException("You're in from the next round.");
        (r.Stage, r.RangBy, r.Heard, r.Deadline) = (RingStage.Answering, c.SeatId, WordsAt(r, c.Now), c.Now + TimeFor(s.Pace, RingStage.Answering));
    }

    internal static void Answer(RingRound r, ParlorState s, AnswerRing c)
    {
        if (!Left(r).Contains(c.Choice)) throw new GameRuleException("Pick one of the answers.");
        if (r.Style == RingStyle.Everyone)
        {
            TakePick(r, s, c);
            return;
        }
        if (c.Choice != r.Now!.Right)
        {
            Wrong(r, s, c.Choice, c.Now);
            return;
        }
        r.Tips[c.SeatId] = r.Tips.GetValueOrDefault(c.SeatId) + RightAnswer;
        r.GotBy = c.SeatId;
        s.Tally.Add(Feats.Knew, c.SeatId);
        if (r.Heard < r.Now.Words && (r.Quickest is not { } best || r.Heard * best.Words < best.Heard * r.Now.Words)) // the smaller part, compared without fractions
            r.Quickest = new(c.SeatId, r.Now.Text, r.Heard, r.Now.Words);
        Tell(r, s, c.Now);
    }

    private static void TakePick(RingRound r, ParlorState s, AnswerRing c)
    {
        var here = c.Now - OpensAt(r);
        var took = c.Ms is { } ms ? TimeSpan.FromMilliseconds(Math.Clamp(ms, (here - OnTheWay).TotalMilliseconds, Math.Max(0, here.TotalMilliseconds))) : here;
        r.Picks.Add(new(c.SeatId, c.Choice, (int)Math.Round(Math.Max(0, took.TotalMilliseconds)), Tips: 0));
        TellIfAllHavePicked(r, s, c.Now);
    }

    private static void TellIfAllHavePicked(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Seats.All(x => IsOut(r, x.SeatId))) Tell(r, s, now);
    }

    /// <summary>
    /// Only now, when nobody can answer any more: the order they came in isn't the order they were fast in, and tips that
    /// went up earlier would say who's right.
    /// </summary>
    private static void GiveTips(RingRound r, ParlorState s)
    {
        var right = r.Picks.Where(p => p.Choice == r.Now!.Right).OrderBy(p => p.Ms).ToList();
        for (var i = 0; i < right.Count; i++)
        {
            var tips = i < FastestFirst.Count ? FastestFirst[i] : AlsoRight;
            r.Picks[r.Picks.IndexOf(right[i])] = right[i] with { Tips = tips };
            r.Tips[right[i].SeatId] = r.Tips.GetValueOrDefault(right[i].SeatId) + tips;
            s.Tally.Add(Feats.Knew, right[i].SeatId);
            s.Tally.Add(Feats.Fastest, right[i].SeatId, right[i].Ms);
        }
        if (right is not [var first, ..]) return;
        r.GotBy = first.SeatId;
        if (r.Quickest is not { Ms: { } best } || first.Ms < best) r.Quickest = new(first.SeatId, r.Now!.Text, r.Now.Words, r.Now.Words, first.Ms);
    }

    private static void Wrong(RingRound r, ParlorState s, int? choice, DateTimeOffset now)
    {
        var seat = r.RangBy!.Value;
        r.Tips[seat] = Math.Max(0, r.Tips.GetValueOrDefault(seat) - WrongAnswer);
        r.Tries.Add(new(seat, choice));
        Reopen(r, s, now);
    }

    /// <summary>The bells are open again, unless nobody is left to ring, or only the right answer is left to pick.</summary>
    private static void Reopen(RingRound r, ParlorState s, DateTimeOffset now)
    {
        (r.Stage, r.RangBy, r.Deadline) = (RingStage.Asking, null, now + TimeFor(s.Pace, RingStage.Asking));
        if (Left(r).Count() == 1) Tell(r, s, now);
        else TellIfNobodyIsLeft(r, s, now);
    }

    internal static void Pass(RingRound r, ParlorState s, PassQuestion c)
    {
        r.Passed.Add(c.SeatId);
        TellIfNobodyIsLeft(r, s, c.Now);
    }

    private static void TellIfNobodyIsLeft(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (!r.Seats.Any(x => CanRing(r, x.SeatId))) Tell(r, s, now);
    }

    // ------------------------------------------------------------------ from one question to the next

    private static void Tell(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Style == RingStyle.Everyone) GiveTips(r, s);
        (r.Stage, r.RangBy, r.Deadline) = (RingStage.Told, null, now + TimeFor(s.Pace, RingStage.Told));
    }

    internal static void Next(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (++r.Index >= r.Questions.Count)
        {
            Finish(r, s);
            return;
        }
        (r.Stage, r.AskedAt, r.Heard, r.GotBy) = (RingStage.Asking, now, 0, null);
        r.Tries.Clear();
        r.Passed.Clear();
        r.Picks.Clear();
        r.Deadline = (r.Style == RingStyle.Everyone ? OpensAt(r) : now + r.Now!.Words * PerWord) + TimeFor(s.Pace, RingStage.Asking);
    }

    private static void Finish(RingRound r, ParlorState s)
    {
        (r.Stage, r.RangBy, r.Deadline) = (RingStage.Scores, null, null);
        ParlorEngine.AwardPlaces(s, r.Points, r.Tips.Where(t => t.Value > 0));
    }

    internal static void TimeIsUp(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == RingStage.Asking) Tell(r, s, now);
        else if (r.Stage == RingStage.Answering) Wrong(r, s, null, now);
        else Next(r, s, now);
    }

    internal static void SomeoneLeft(RingRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver) return;
        r.Seats.RemoveAll(x => x.SeatId == seat);
        if (r.Seats.Count < 2) // nobody to ring against
        {
            r.CutShort = true;
            Finish(r, s);
        }
        else if (r.RangBy == seat) Reopen(r, s, now);
        else if (r.Stage != RingStage.Asking) return;
        else if (r.Style == RingStyle.Everyone)
        {
            r.Picks.RemoveAll(p => p.SeatId == seat);
            TellIfAllHavePicked(r, s, now);
        }
        else TellIfNobodyIsLeft(r, s, now);
    }
}
