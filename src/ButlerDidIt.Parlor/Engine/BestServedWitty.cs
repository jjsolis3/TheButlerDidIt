using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Best Served Witty (#177): a silly prompt, two funny answers, and the room picks the funnier one.
///
/// - Everyone gets two prompts, and every prompt goes to two people. They write at the same time, each on their own phone.
/// - Then the prompts are served on the TV one by one, with both answers and no names. Everyone else votes, and every vote
///   is a laugh for whoever wrote it.
/// - Three players would leave a single voter. So with three, everyone answers every prompt, and votes for one of the
///   other two. It's the same rule both times: you have a vote when there's still a choice without your own answer.
/// - Having nothing to say gives the laughs away: the other answer gets one from everyone who would have voted.
/// - Most laughs takes 3 points to the evening, then 2, then 1.
/// </summary>
public static class BestServedWitty
{
    /// <summary>Two lines on the TV. Shorter is funnier anyway.</summary>
    public const int MaxAnswer = 80;

    private const int MinPlayers = 3;

    /// <summary>How long each part lasts, or null without a clock. Writing is for one prompt: they're added up.</summary>
    public static TimeSpan? TimeFor(Pace pace, WitStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, WitStage.Writing) => TimeSpan.FromSeconds(30),
        (Pace.Quick, WitStage.Voting) => TimeSpan.FromSeconds(12),
        (Pace.Quick, _) => TimeSpan.FromSeconds(7),
        (Pace.Relaxed, WitStage.Writing) => TimeSpan.FromSeconds(75),
        (Pace.Relaxed, WitStage.Voting) => TimeSpan.FromSeconds(30),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(14),
        (_, WitStage.Writing) => TimeSpan.FromSeconds(45),
        (_, WitStage.Voting) => TimeSpan.FromSeconds(20),
        _ => TimeSpan.FromSeconds(10),
    };

    internal static WitRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        // Round a table that's been shuffled: each prompt goes to somebody and their neighbor, so everyone gets two of them,
        // and never both with the same person (from three players on).
        var table = rng.Pick(seats, seats.Count);
        var each = seats.Count == MinPlayers ? MinPlayers : 2;
        var courses = ParlorEngine.Prompts(s, s.Deck?.BestServedWitty ?? [], decks.BestServedWitty.For(s.Rating), rng, seats.Count).Select((prompt, i) => new WitCourse
        {
            Prompt = prompt,
            Answers = rng.Pick(Enumerable.Range(0, each).Select(n => new WitAnswer { SeatId = table[(i + n) % table.Count].SeatId }).ToList(), each),
        }).ToList();
        return new WitRound { Seats = seats, Courses = rng.Pick(courses, courses.Count), Deadline = now + TimeFor(s.Pace, WitStage.Writing) * each };
    }

    // ------------------------------------------------------------------ writing

    /// <summary>The prompts this player still has to answer.</summary>
    public static IEnumerable<int> ToWrite(WitRound r, Guid seat) =>
        Enumerable.Range(0, r.Courses.Count).Where(i => r.Courses[i].Answers.Any(a => a.SeatId == seat && !a.In));

    internal static void HandIn(WitRound r, ParlorState s, ServeWit c)
    {
        var text = c.Text?.Trim() ?? "";
        if (text.Length > MaxAnswer) throw new GameRuleException($"Keep it under {MaxAnswer} characters. Short is funnier!");
        var answer = r.Courses[c.Course].Answers.First(a => a.SeatId == c.SeatId);
        (answer.In, answer.Text) = (true, text.Length == 0 ? null : text);
        ServeIfAllIn(r, s, c.Now);
    }

    private static void ServeIfAllIn(WitRound r, ParlorState s, DateTimeOffset now)
    {
        if (!r.Seats.Any(x => ToWrite(r, x.SeatId).Any())) Serve(r, s, now);
    }

    // ------------------------------------------------------------------ voting

    /// <summary>The next course that has an answer. One that nobody had anything to say to isn't served.</summary>
    internal static void Serve(WitRound r, ParlorState s, DateTimeOffset now)
    {
        do r.Index++;
        while (r.Now is { } empty && empty.Answers.All(a => a.Text is null));
        if (r.Now is not { } course)
        {
            Finish(r, s);
            return;
        }
        if (course.Answers.Count(a => a.Text is not null) == 1)
        {
            course.Uncontested = true;
            var laughs = Math.Max(1, r.Seats.Count(x => course.Answers.All(a => a.SeatId != x.SeatId)));
            Count(r, s, now, a => a.Text is null ? 0 : laughs);
            return;
        }
        (r.Stage, r.Deadline) = (WitStage.Voting, now + TimeFor(s.Pace, WitStage.Voting));
    }

    /// <summary>What they can vote for: anybody's answer but their own.</summary>
    private static IEnumerable<int> Choices(WitCourse course, Guid seat) =>
        Enumerable.Range(0, course.Answers.Count).Where(i => course.Answers[i].Text is not null && course.Answers[i].SeatId != seat);

    /// <summary>Everyone who has a real choice: with only the rival's answer left to pick, there's nothing to vote about.</summary>
    public static IEnumerable<Guid> Voters(WitRound r) => r.Seats.Select(x => x.SeatId).Where(seat => Choices(r.Now!, seat).Count() > 1);

    public static bool CanVote(WitRound r, Guid seat) => r.Stage == WitStage.Voting && Voters(r).Contains(seat) && !r.Now!.Votes.ContainsKey(seat);

    internal static void Vote(WitRound r, ParlorState s, LaughAt c)
    {
        if (!Choices(r.Now!, c.SeatId).Contains(c.Answer)) throw new GameRuleException("Pick one of the others' answers.");
        if (r.Now!.Answers[c.Answer].Hidden) throw new GameRuleException("The host has hidden that one. Pick another.");
        r.Now.Votes[c.SeatId] = c.Answer;
        CountIfAllIn(r, s, c.Now);
    }

    private static void CountIfAllIn(WitRound r, ParlorState s, DateTimeOffset now)
    {
        if (Voters(r).All(r.Now!.Votes.ContainsKey)) CountVotes(r, s, now);
    }

    private static void CountVotes(WitRound r, ParlorState s, DateTimeOffset now)
    {
        var course = r.Now!;
        Count(r, s, now, a => course.Votes.Count(v => course.Answers[v.Value] == a));
    }

    private static void Count(WitRound r, ParlorState s, DateTimeOffset now, Func<WitAnswer, int> laughs)
    {
        foreach (var a in r.Now!.Answers)
        {
            a.Laughs = laughs(a);
            r.Laughs[a.SeatId] = r.Laughs.GetValueOrDefault(a.SeatId) + a.Laughs;
        }
        (r.Stage, r.Deadline) = (WitStage.Counted, now + TimeFor(s.Pace, WitStage.Counted));
    }

    /// <summary>
    /// Off every screen, or back on. Votes it already has stay: the host hides what shouldn't be on a TV, and isn't there to
    /// decide what's funny.
    /// </summary>
    internal static void Hide(WitRound r, HideWit c)
    {
        if (c.Answer < 0 || c.Answer >= r.Now!.Answers.Count) throw new GameRuleException("There's no such answer.");
        r.Now.Answers[c.Answer].Hidden = c.Hidden;
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    internal static void TimeIsUp(WitRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == WitStage.Voting) CountVotes(r, s, now);
        else Serve(r, s, now);
    }

    internal static void SomeoneLeft(WitRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver) return;
        r.Seats.RemoveAll(x => x.SeatId == seat);
        if (r.Seats.Count < MinPlayers) // two can only vote for each other
        {
            r.CutShort = true;
            Finish(r, s);
            return;
        }
        // What hasn't been served goes with them. What's on the TV stays there: taking it away would say whose it is.
        foreach (var a in r.Courses.Skip(r.Index + 1).SelectMany(x => x.Answers).Where(a => a.SeatId == seat)) (a.In, a.Text) = (true, null);
        if (r.Stage == WitStage.Writing) ServeIfAllIn(r, s, now);
        else if (r.Stage == WitStage.Voting)
        {
            r.Now!.Votes.Remove(seat);
            CountIfAllIn(r, s, now);
        }
    }

    private static void Finish(WitRound r, ParlorState s)
    {
        (r.Stage, r.Deadline) = (WitStage.Scores, null);
        ParlorEngine.AwardPlaces(s, r.Points, r.Laughs.Where(x => x.Value > 0));
    }
}
