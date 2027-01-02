using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// A Pinch of Truth (#179): a question with a true answer nobody would believe.
///
/// - Everyone makes up an answer to it. Then they're all on the TV with the true one among them, without names, and
///   everyone picks the one they believe. Not their own.
/// - 2 for finding the truth, and 1 for everybody who fell for yours.
/// - Two people with the same idea share it. Whoever happens to write the truth is asked for something else. Yes, that
///   tells them, and they've earned it.
/// - When there are too few to pick from, the house adds its own. Falling for those costs nothing and gives nobody anything.
/// - After five questions, the most takes 3 points to the evening, then 2, then 1.
/// </summary>
public static class PinchOfTruth
{
    public const int Questions = 5;

    /// <summary>The same as the true answers in the deck, or the long ones would be the made-up ones.</summary>
    public const int MaxAnswer = TriviaCard.MaxAnswer;

    /// <summary>The truth, and three to doubt it.</summary>
    public const int FewestOptions = 4;

    public const int ForTheTruth = 2;

    /// <summary>Two can still fool each other, with the house's help.</summary>
    private const int FewestPlayers = 2;

    /// <summary>How long each part lasts, or null without a clock. With more to read, there's more time to pick.</summary>
    public static TimeSpan? TimeFor(Pace pace, PinchStage stage, int options = 0) => (pace, stage) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, PinchStage.Writing) => TimeSpan.FromSeconds(35),
        (Pace.Quick, PinchStage.Picking) => TimeSpan.FromSeconds(12 + options),
        (Pace.Quick, _) => TimeSpan.FromSeconds(9),
        (Pace.Relaxed, PinchStage.Writing) => TimeSpan.FromSeconds(90),
        (Pace.Relaxed, PinchStage.Picking) => TimeSpan.FromSeconds(30 + 3 * options),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(20),
        (_, PinchStage.Writing) => TimeSpan.FromSeconds(55),
        (_, PinchStage.Picking) => TimeSpan.FromSeconds(20 + 2 * options),
        _ => TimeSpan.FromSeconds(14),
    };

    internal static PinchRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var (own, ours) = (s.Deck?.PinchOfTruth ?? [], decks.PinchOfTruth.For(s.Rating));
        var cards = own.Concat(ours).DistinctBy(c => c.Question).ToDictionary(c => c.Question);
        return new PinchRound
        {
            Seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList(),
            Questions = ParlorEngine.Prompts(s, own.Select(c => c.Question).ToList(), ours.Select(c => c.Question).ToList(), rng, Questions)
                .Select(q => cards[q]).Select(c => new PinchQuestion(c.Question, c.Answer, (c as TruthCard)?.Also ?? [], c.Wrong, c.Note)).ToList(),
            Deadline = now + TimeFor(s.Pace, PinchStage.Writing),
        };
    }

    // ------------------------------------------------------------------ writing

    public static bool CanWrite(PinchRound r, Guid seat) => r.Stage == PinchStage.Writing && r.Seats.Any(x => x.SeatId == seat) && !r.Written.ContainsKey(seat);

    internal static void HandIn(PinchRound r, ParlorState s, MakeUp c)
    {
        var text = Dressed(c.Text ?? "");
        if (text.Length > MaxAnswer) throw new GameRuleException($"Keep it under {MaxAnswer} characters. The true one is short, too!");
        if (text.Length > 0 && IsTrue(r.Now, text)) throw new GameRuleException("That's too close to the truth! Make something up.");
        r.Written[c.SeatId] = text.Length == 0 ? null : text;
        ShowIfAllIn(r, s, c.Now);
    }

    private static bool IsTrue(PinchQuestion q, string text) => q.Also.Append(q.Answer).Any(x => LooseText.SameThing(x, text));

    /// <summary>
    /// All written the same way, whoever wrote it: on one line, with a capital, and without a full stop. Otherwise the one
    /// that looks like it came out of a book would be the true one.
    /// </summary>
    private static string Dressed(string text)
    {
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.', ' ');
        return line.Length == 0 ? "" : char.ToUpperInvariant(line[0]) + line[1..];
    }

    private static void ShowIfAllIn(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Seats.All(x => r.Written.ContainsKey(x.SeatId))) Show(r, s, now);
    }

    private static void Show(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        var options = new List<PinchOption> { new() { Text = Dressed(r.Now.Answer), True = true } };
        // In the order they sit, and not in the order of the dictionary: the database keeps that in an order of its own.
        foreach (var seat in r.Seats.Select(x => x.SeatId))
        {
            if (r.Written.GetValueOrDefault(seat) is not { } text) continue;
            if (options.Find(o => LooseText.SameThing(o.Text, text)) is { } same) same.By.Add(seat);
            else options.Add(new() { Text = text, By = [seat] });
        }
        foreach (var wrong in r.Now.Wrong.Select(Dressed))
            if (options.Count < FewestOptions && !options.Any(o => LooseText.SameThing(o.Text, wrong))) options.Add(new() { Text = wrong });
        var rng = new SeededRandom(s.Seed + 7919L * s.Round + 104729L * r.Index);
        r.Options = rng.Pick(options, options.Count);
        (r.Stage, r.Deadline) = (PinchStage.Picking, now + TimeFor(s.Pace, PinchStage.Picking, options.Count));
    }

    // ------------------------------------------------------------------ picking

    public static bool CanPick(PinchRound r, Guid seat) => r.Stage == PinchStage.Picking && r.Seats.Any(x => x.SeatId == seat) && !r.Picks.ContainsKey(seat);

    internal static void Pick(PinchRound r, ParlorState s, Believe c)
    {
        if (c.Option < 0 || c.Option >= r.Options.Count) throw new GameRuleException("Pick one of the answers.");
        if (r.Options[c.Option].By.Contains(c.SeatId)) throw new GameRuleException("You made that one up yourself!");
        if (r.Options[c.Option].Hidden) throw new GameRuleException("The host has hidden that one. Pick another.");
        r.Picks[c.SeatId] = c.Option;
        TellIfAllIn(r, s, c.Now);
    }

    private static void TellIfAllIn(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Seats.All(x => r.Picks.ContainsKey(x.SeatId))) Tell(r, s, now);
    }

    private static void Tell(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        static void Add(Dictionary<Guid, int> to, Guid seat, int n) => to[seat] = to.GetValueOrDefault(seat) + n;
        for (var i = 0; i < r.Options.Count; i++)
        {
            var (option, believers) = (r.Options[i], r.Picks.Where(p => p.Value == i).Select(p => p.Key).ToList());
            if (option.True)
                foreach (var seat in believers) { Add(r.Pinches, seat, ForTheTruth); Add(r.Found, seat, 1); }
            if (believers.Count == 0 || option.By.Count == 0) continue;
            foreach (var seat in option.By) { Add(r.Pinches, seat, believers.Count); Add(r.Fooled, seat, believers.Count); }
            r.Fibs.Add(new(r.Now.Question, option.Text, option.By, believers.Count, i, r.Index) { Hidden = option.Hidden });
        }
        (r.Stage, r.Deadline) = (PinchStage.Told, now + TimeFor(s.Pace, PinchStage.Told));
    }

    /// <summary>The next question, or the scores after the last.</summary>
    internal static void Next(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        r.Written.Clear();
        r.Options.Clear();
        r.Picks.Clear();
        r.Index++;
        if (r.Index >= r.Questions.Count) Finish(r, s);
        else (r.Stage, r.Deadline) = (PinchStage.Writing, now + TimeFor(s.Pace, PinchStage.Writing));
    }

    /// <summary>Off every screen, or back on. Whoever had picked it still has, and it isn't in the recap.</summary>
    internal static void Hide(PinchRound r, HideFib c)
    {
        if (c.Option < 0 || c.Option >= r.Options.Count) throw new GameRuleException("There's no such answer.");
        r.Options[c.Option].Hidden = c.Hidden;
        if (r.Fibs.Find(f => f.Index == r.Index && f.Option == c.Option) is { } fib) fib.Hidden = c.Hidden;
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    internal static void TimeIsUp(PinchRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == PinchStage.Writing) Show(r, s, now);
        else if (r.Stage == PinchStage.Picking) Tell(r, s, now);
        else Next(r, s, now);
    }

    internal static void SomeoneLeft(PinchRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver) return;
        r.Seats.RemoveAll(x => x.SeatId == seat);
        if (r.Seats.Count < FewestPlayers)
        {
            r.CutShort = true;
            Finish(r, s);
            return;
        }
        r.Written.Remove(seat);
        r.Picks.Remove(seat);
        // What they made up stays on the TV: taking it away would say that it isn't the truth.
        if (r.Stage == PinchStage.Writing) ShowIfAllIn(r, s, now);
        else if (r.Stage == PinchStage.Picking) TellIfAllIn(r, s, now);
    }

    private static void Finish(PinchRound r, ParlorState s)
    {
        (r.Stage, r.Deadline) = (PinchStage.Scores, null);
        ParlorEngine.AwardPlaces(s, r.Points, r.Pinches.Where(x => x.Value > 0));
    }
}
