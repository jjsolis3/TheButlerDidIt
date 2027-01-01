using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Ring for Service (#176): trivia, and whoever rings first answers.
///
/// - A question goes up on the TV word by word, and every phone is a bell. The first ring stops the question where it
///   was: whoever rings early is guessing what it was going to ask.
/// - They pick from four answers on their own phone. Right is two tips. Wrong costs one (never below nothing), the rest
///   of the question goes up, and the others can ring. Everyone has one try at each question.
/// - Running out of time counts as wrong. Otherwise ringing only to keep the others from ringing would be free.
/// - Nobody knows it, or nobody is left to ring: the TV tells, and the next question comes by itself.
/// - Most tips takes 3 points to the evening, then 2, then 1.
///
/// The server has the last word on who was first: rings are handled one at a time, in the order they get here. A ring
/// says how many tries it has seen, so one that was on its way when somebody else rang doesn't count for the next chance.
/// </summary>
public static class RingForService
{
    public const int QuestionsPerRound = 10;
    public const int RightAnswer = 2;
    public const int WrongAnswer = 1;

    /// <summary>About as fast as the TV reads them out loud.</summary>
    public static readonly TimeSpan PerWord = TimeSpan.FromMilliseconds(350);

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

    internal static RingRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var (own, ours) = (s.Deck?.RingForService ?? [], decks.RingForService.For(s.Rating));
        var dealt = ParlorEngine.Prompts(s, own.Select(q => q.Question).ToList(), ours.Select(q => q.Question).ToList(), rng, QuestionsPerRound);
        return new RingRound
        {
            Seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList(),
            Questions = dealt.Select(text =>
            {
                var card = own.Concat(ours).First(q => q.Question == text);
                var answers = rng.Pick([card.Answer, .. card.Wrong], 1 + card.Wrong.Count);
                return new RingQuestion { Text = text, Answers = answers, Right = answers.IndexOf(card.Answer), Note = card.Note };
            }).ToList(),
            Deadline = now + TimeFor(s.Pace, RingStage.Ready) + (s.AiHost.On ? ButlerOpens : TimeSpan.Zero),
        };
    }

    /// <summary>In the round, and hasn't had their try at this question or said they don't know it.</summary>
    public static bool CanRing(RingRound r, Guid seat) =>
        r.Stage == RingStage.Asking && r.Seats.Any(x => x.SeatId == seat) && !IsOut(r, seat);

    public static bool IsOut(RingRound r, Guid seat) => r.Passed.Contains(seat) || r.Tries.Any(t => t.SeatId == seat);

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
        if (c.Choice != r.Now!.Right)
        {
            Wrong(r, s, c.Choice, c.Now);
            return;
        }
        r.Tips[c.SeatId] = r.Tips.GetValueOrDefault(c.SeatId) + RightAnswer;
        r.GotBy = c.SeatId;
        if (r.Heard < r.Now.Words && (r.Quickest is not { } best || r.Heard * best.Words < best.Heard * r.Now.Words)) // the smaller part, compared without fractions
            r.Quickest = new(c.SeatId, r.Now.Text, r.Heard, r.Now.Words);
        Tell(r, s, c.Now);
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

    private static void Tell(RingRound r, ParlorState s, DateTimeOffset now) =>
        (r.Stage, r.RangBy, r.Deadline) = (RingStage.Told, null, now + TimeFor(s.Pace, RingStage.Told));

    internal static void MoveOn(RingRound r, ParlorState s, GoOn c)
    {
        // With a clock the next one comes by itself, and nobody can hurry the others past the answer.
        if (c.SeatId is not null && !CanGoOn(r, s)) throw new GameRuleException("The next question comes by itself.");
        Next(r, s, c.Now);
    }

    /// <summary>Players, too, can go on to the next question: only without a clock.</summary>
    public static bool CanGoOn(RingRound r, ParlorState s) => r.Stage is RingStage.Ready or RingStage.Told && TimeFor(s.Pace, r.Stage) is null;

    private static void Next(RingRound r, ParlorState s, DateTimeOffset now)
    {
        if (++r.Index >= r.Questions.Count)
        {
            Finish(r, s);
            return;
        }
        (r.Stage, r.AskedAt, r.Heard, r.GotBy) = (RingStage.Asking, now, 0, null);
        r.Tries.Clear();
        r.Passed.Clear();
        r.Deadline = now + r.Now!.Words * PerWord + TimeFor(s.Pace, RingStage.Asking);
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
        else if (r.Stage == RingStage.Asking) TellIfNobodyIsLeft(r, s, now);
    }
}
