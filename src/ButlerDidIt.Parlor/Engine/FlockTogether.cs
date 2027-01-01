using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Flock Together (#157): everyone answers the same question, and wants to say what most people say.
///
/// - Everyone in the biggest flock earns a feather. A flock is two or more, and when flocks tie for the biggest, all of
///   them earn one: in a small group ties are common, and "nobody scores" would happen too often.
/// - Whoever is the only one alone with their answer gets the Odd Duck, from whoever had it. Two or more alone, or
///   everyone alone, and it stays where it is.
/// - After the last question the most feathers take 3 points to the evening, then 2, then 1. The Odd Duck's holder takes
///   none. Places rather than feathers, so a round is worth about the same as one of Doodle Relay.
/// </summary>
public static class FlockTogether
{
    public const int QuestionsPerRound = 6;
    public const int MaxAnswer = 40;
    private static readonly int[] PointsByPlace = [3, 2, 1];

    /// <summary>How long a question lasts, or null without a clock.</summary>
    public static TimeSpan? TimeFor(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(20),
        Pace.Relaxed => TimeSpan.FromSeconds(60),
        _ => TimeSpan.FromSeconds(35),
    };

    internal static FlockRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now) => new()
    {
        Seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList(),
        Questions = ParlorEngine.Prompts(s, s.Deck?.FlockTogether ?? [], decks.FlockTogether.For(s.Rating), rng, QuestionsPerRound),
        Deadline = now + TimeFor(s.Pace),
    };

    public static bool HasAnswered(FlockRound r, Guid seatId) => r.Answers.Any(a => a.SeatId == seatId);

    // ------------------------------------------------------------------ answering

    internal static void HandIn(FlockRound r, HandInAnswer c)
    {
        if (r.Seats.All(x => x.SeatId != c.SeatId)) throw new GameRuleException("You're in from the next round.");
        var text = c.Text?.Trim() ?? "";
        if (text.Length > MaxAnswer) throw new GameRuleException($"Keep it under {MaxAnswer} characters.");
        // A phone with nothing on it when the time runs out has nothing to hand in: no answer, no flock.
        if (LooseText.Normalize(text).Length == 0)
        {
            if (r.Deadline <= c.Now) return;
            throw new GameRuleException("Write something first. What would everyone else say?");
        }
        r.Answers.Add(new FlockAnswer { SeatId = c.SeatId, Text = text });
        CloseIfAllIn(r);
    }

    /// <summary>
    /// They take their answer with them, unless it has been counted: what people earned by it stands, so then they're
    /// taken out before the next question instead.
    /// </summary>
    internal static void SomeoneLeft(FlockRound r, Guid seatId)
    {
        if (r.Duck == seatId) r.Duck = null; // it's free again
        if (r.Stage is not (FlockStage.Answering or FlockStage.Sorting)) return;
        r.Seats.RemoveAll(x => x.SeatId == seatId);
        r.Answers.RemoveAll(a => a.SeatId == seatId);
        if (r.IsOpen) CloseIfAllIn(r);
    }

    private static void CloseIfAllIn(FlockRound r)
    {
        if (r.Seats.All(x => HasAnswered(r, x.SeatId))) Close(r);
    }

    /// <summary>The answers go up on the TV, already in flocks: the ones that are the same but for capitals, punctuation or a plural.</summary>
    internal static void Close(FlockRound r)
    {
        r.Stage = FlockStage.Sorting;
        r.Deadline = null;
        Group(r, r.Answers);
    }

    /// <summary>Puts answers into flocks of their own, numbered after any there already are.</summary>
    private static void Group(FlockRound r, IReadOnlyList<FlockAnswer> answers)
    {
        var next = r.Answers.Except(answers).Select(a => a.Flock).DefaultIfEmpty(0).Max() + 1;
        var flocks = new List<(int Number, List<FlockAnswer> Members)>();
        foreach (var answer in answers)
        {
            var flock = flocks.FirstOrDefault(f => f.Members.Any(m => LooseText.SameThing(m.Text, answer.Text)));
            if (flock.Members is null) flocks.Add(flock = (next++, []));
            flock.Members.Add(answer);
            answer.Flock = flock.Number;
        }
    }

    // ------------------------------------------------------------------ sorting

    internal static void Merge(FlockRound r, MergeFlocks c)
    {
        if (c.From == c.Into || !Exists(r, c.From) || !Exists(r, c.Into)) throw new GameRuleException("Pick two different answers.");
        foreach (var a in r.Answers.Where(a => a.Flock == c.From)) a.Flock = c.Into;
    }

    internal static void Split(FlockRound r, SplitFlock c) => Group(r, r.Answers.Where(a => a.Flock == c.Flock).ToList());

    internal static void Hide(FlockRound r, HideFlock c)
    {
        foreach (var a in r.Answers.Where(a => a.Flock == c.Flock)) a.Hidden = c.Hidden;
    }

    private static bool Exists(FlockRound r, int flock) => r.Answers.Any(a => a.Flock == flock);

    // ------------------------------------------------------------------ counting

    /// <summary>The biggest flock, or flocks: of two or more.</summary>
    public static IReadOnlySet<int> Biggest(FlockRound r)
    {
        var flocks = r.Answers.GroupBy(a => a.Flock).Where(f => f.Count() >= 2).ToList();
        return flocks.Count == 0 ? new HashSet<int>() : flocks.Where(f => f.Count() == flocks.Max(x => x.Count())).Select(f => f.Key).ToHashSet();
    }

    /// <summary>The only one alone with their answer, while others flocked together; or null.</summary>
    public static Guid? OddOneOut(FlockRound r)
    {
        var flocks = r.Answers.GroupBy(a => a.Flock).ToList();
        var alone = flocks.Where(f => f.Count() == 1).ToList();
        return alone.Count == 1 && flocks.Count > 1 ? alone[0].Single().SeatId : null;
    }

    internal static void Count(FlockRound r)
    {
        r.Stage = FlockStage.Counted;
        var biggest = Biggest(r);
        foreach (var a in r.Answers.Where(a => biggest.Contains(a.Flock))) r.Feathers[a.SeatId] = r.Feathers.GetValueOrDefault(a.SeatId) + 1;
        r.Duck = OddOneOut(r) ?? r.Duck;
    }

    internal static void Next(FlockRound r, ParlorState s, DateTimeOffset now)
    {
        // Only now, and not when the flocks were counted: the host may have hidden it since.
        if (OddOneOut(r) is { } odd && r.Answers.First(a => a.SeatId == odd) is { Hidden: false } answer)
            r.Odd.Add(new(r.Questions[r.Index], r.Seats.First(x => x.SeatId == odd).Name, answer.Text));
        if (r.Index < r.Questions.Count - 1)
        {
            r.Index++;
            r.Seats.RemoveAll(x => s.FindPlayer(x.SeatId) is null);
            r.Stage = FlockStage.Answering;
            r.Answers.Clear();
            r.Deadline = now + TimeFor(s.Pace);
            return;
        }
        r.Stage = FlockStage.Scores;
        r.Answers.Clear();
        // Equal feathers share a place, and the next number of feathers takes the place after it.
        var places = r.Feathers.Where(f => f.Key != r.Duck && s.FindPlayer(f.Key) is not null)
            .GroupBy(f => f.Value).OrderByDescending(g => g.Key).Zip(PointsByPlace);
        foreach (var (seats, points) in places)
            foreach (var (seat, _) in seats)
            {
                r.Points[seat] = points;
                s.FindPlayer(seat)!.Score += points;
            }
    }
}
