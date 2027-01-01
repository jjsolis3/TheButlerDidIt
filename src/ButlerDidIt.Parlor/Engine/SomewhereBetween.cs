using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Somewhere Between (#180): a point between two opposites, one clue for it, and everybody else looks for it.
///
/// - Everyone gets lines of their own, with a hidden point on each, and writes a clue for it. All at the same time, so
///   nobody waits. No numbers, and none of the words on the line.
/// - Then the clues come to the TV, one by one. The others each put a marker where they think the point is.
/// - 4 marks for being right on it, and fewer the further away. Whoever gave the clue gets what the others got, on average,
///   so it pays to be understood.
/// - The most marks take 3 points to the evening, then 2, then 1. Two players always have the same marks, so they play
///   together: how many of all there were to get decides what it's worth to both.
/// </summary>
public static class SomewhereBetween
{
    public const int MaxClue = 40;
    public const int MaxMarks = 4;

    /// <summary>How far away a marker can be for 4 marks, 3, 2 and 1, on a line of 100.</summary>
    public static readonly IReadOnlyList<int> Near = [5, 12, 20, 30];

    private const int FewestPlayers = 2;

    /// <summary>A handful of clues can't be over in two minutes, and a dozen people don't want to wait for two dozen.</summary>
    public static int CluesEach(int players) => players switch { <= 2 => 3, <= 4 => 2, _ => 1 };

    /// <summary>How long each part lasts, or null without a clock. Writing is for one clue: they're added up.</summary>
    public static TimeSpan? TimeFor(Pace pace, BetweenStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, BetweenStage.Writing) => TimeSpan.FromSeconds(35),
        (Pace.Quick, BetweenStage.Placing) => TimeSpan.FromSeconds(18),
        (Pace.Quick, _) => TimeSpan.FromSeconds(7),
        (Pace.Relaxed, BetweenStage.Writing) => TimeSpan.FromSeconds(90),
        (Pace.Relaxed, BetweenStage.Placing) => TimeSpan.FromSeconds(50),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(15),
        (_, BetweenStage.Writing) => TimeSpan.FromSeconds(55),
        (_, BetweenStage.Placing) => TimeSpan.FromSeconds(30),
        _ => TimeSpan.FromSeconds(10),
    };

    internal static BetweenRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        // Round the same table every lap, so nobody's clues come right after each other.
        var (table, each) = (rng.Pick(seats, seats.Count), CluesEach(seats.Count));
        var scales = ParlorEngine.Prompts(s, s.Deck?.SomewhereBetween ?? [], decks.SomewhereBetween.For(s.Rating), rng, seats.Count * each);
        return new BetweenRound
        {
            Seats = seats, Together = seats.Count == FewestPlayers,
            // Not right at the ends: "the coldest thing there is" is no clue, it's the answer.
            Turns = scales.Select((line, i) => new BetweenTurn { SeatId = table[i % table.Count].SeatId, Scale = Scale.Read(line), Point = 4 + rng.Next(93) }).ToList(),
            Deadline = now + TimeFor(s.Pace, BetweenStage.Writing) * each,
        };
    }

    // ------------------------------------------------------------------ writing

    /// <summary>The turns this player still has to write a clue for.</summary>
    public static IEnumerable<int> ToWrite(BetweenRound r, Guid seat) => Enumerable.Range(0, r.Turns.Count).Where(i => r.Turns[i].SeatId == seat && !r.Turns[i].In);

    internal static void HandIn(BetweenRound r, ParlorState s, DescribePoint c)
    {
        var (text, turn) = (c.Text?.Trim() ?? "", r.Turns[c.Turn]);
        if (text.Length > MaxClue) throw new GameRuleException($"Keep it under {MaxClue} characters.");
        if (text.Any(ch => char.IsDigit(ch) || ch == '%')) throw new GameRuleException("No numbers! That would be too easy.");
        if (turn.Scale.WordIn(text) is { } word) throw new GameRuleException($"“{word}” is on the line already. Say it without.");
        (turn.In, turn.Clue) = (true, text.Length == 0 ? null : text);
        ShowIfAllIn(r, s, c.Now);
    }

    private static void ShowIfAllIn(BetweenRound r, ParlorState s, DateTimeOffset now)
    {
        if (!r.Seats.Any(x => ToWrite(r, x.SeatId).Any())) Next(r, s, now);
    }

    // ------------------------------------------------------------------ placing

    /// <summary>The next turn with a clue, or the scores after the last.</summary>
    internal static void Next(BetweenRound r, ParlorState s, DateTimeOffset now)
    {
        do r.Index++;
        while (r.Now is { Clue: null });
        if (r.Now is null) Finish(r, s);
        else (r.Stage, r.Deadline) = (BetweenStage.Placing, now + TimeFor(s.Pace, BetweenStage.Placing));
    }

    private static IEnumerable<Guid> Seekers(BetweenRound r) => r.Seats.Select(x => x.SeatId).Where(x => x != r.Now!.SeatId);

    public static bool CanPlace(BetweenRound r, Guid seat) => r.Stage == BetweenStage.Placing && Seekers(r).Contains(seat) && !r.Now!.Markers.ContainsKey(seat);

    internal static void Place(BetweenRound r, ParlorState s, PlaceMarker c)
    {
        if (c.At is < 0 or > 100) throw new GameRuleException("Put it on the line.");
        r.Now!.Markers[c.SeatId] = c.At;
        ShowPointIfAllIn(r, s, c.Now);
    }

    private static void ShowPointIfAllIn(BetweenRound r, ParlorState s, DateTimeOffset now)
    {
        if (Seekers(r).All(r.Now!.Markers.ContainsKey)) ShowPoint(r, s, now);
    }

    public static int MarksFor(int point, int marker) => Near.Count(far => Math.Abs(point - marker) <= far);

    private static void ShowPoint(BetweenRound r, ParlorState s, DateTimeOffset now)
    {
        void Add(Guid seat, int marks) => r.Marks[seat] = r.Marks.GetValueOrDefault(seat) + marks;
        var turn = r.Now!;
        foreach (var (seat, at) in turn.Markers) Add(seat, MarksFor(turn.Point, at));
        // Only of those who put one down: somebody whose phone is in the kitchen says nothing about the clue.
        turn.ForClue = turn.Markers.Count == 0 ? 0 : (int)Math.Round(turn.Markers.Values.Average(at => MarksFor(turn.Point, at)), MidpointRounding.AwayFromZero);
        Add(turn.SeatId, turn.ForClue);
        (r.Stage, r.Deadline) = (BetweenStage.Shown, now + TimeFor(s.Pace, BetweenStage.Shown));
    }

    /// <summary>Off every screen, or back on.</summary>
    internal static void Hide(BetweenRound r, HidePointClue c) => r.Now!.Hidden = c.Hidden;

    // ------------------------------------------------------------------ the clock, and people leaving

    internal static void TimeIsUp(BetweenRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == BetweenStage.Placing) ShowPoint(r, s, now);
        else Next(r, s, now);
    }

    internal static void SomeoneLeft(BetweenRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver) return;
        r.Seats.RemoveAll(x => x.SeatId == seat);
        if (r.Seats.Count < FewestPlayers)
        {
            r.CutShort = true;
            Finish(r, s);
            return;
        }
        // Their clues go with them, except for the one the others are thinking about.
        foreach (var turn in r.Turns.Skip(r.Index + 1).Where(t => t.SeatId == seat)) (turn.In, turn.Clue) = (true, null);
        if (r.Stage == BetweenStage.Writing) ShowIfAllIn(r, s, now);
        else if (r.Stage == BetweenStage.Placing)
        {
            r.Now!.Markers.Remove(seat);
            ShowPointIfAllIn(r, s, now);
        }
    }

    /// <summary>All there was to get for one person: with two, what they're measured by.</summary>
    public static int Best(BetweenRound r) => MaxMarks * r.Turns.Count;

    private static void Finish(BetweenRound r, ParlorState s)
    {
        (r.Stage, r.Deadline) = (BetweenStage.Scores, null);
        if (!r.Together)
        {
            ParlorEngine.AwardPlaces(s, r.Points, r.Marks.Where(x => x.Value > 0));
            return;
        }
        // Three quarters of all the marks, half of them, or a quarter.
        foreach (var seat in r.Seats.Select(x => x.SeatId))
        {
            var worth = Math.Min(3, 4 * r.Marks.GetValueOrDefault(seat) / Best(r));
            r.Points[seat] = worth;
            s.FindPlayer(seat)!.Score += worth;
        }
    }
}
