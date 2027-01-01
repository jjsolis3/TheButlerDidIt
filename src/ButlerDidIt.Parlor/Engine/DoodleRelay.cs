using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>What a player does with the pad in front of them.</summary>
public enum RelayTask
{
    Draw,
    Guess,
}

/// <summary>
/// Doodle Relay (#156): draw a phrase, pass it on, guess the drawing, pass it on, draw the guess… See
/// <see cref="RelayRound"/> for how the pads travel.
///
/// What a player does isn't fixed by the step: it follows from the last page with anything on it. Words are drawn, and a
/// drawing is guessed. So when someone runs out of time the chain carries on from the page before, and never breaks.
/// </summary>
public static class DoodleRelay
{
    /// <summary>However many are playing, a pad is passed this many times at most: with 12 players, a full circle would take all night.</summary>
    public const int MaxSteps = 8;

    public const int MaxGuess = 80;

    /// <summary>How long a step lasts, or null without a clock.</summary>
    public static TimeSpan? TimeFor(RelayTask task, Pace pace) => (pace, task) switch
    {
        (Pace.NoClock, _) => null,
        (Pace.Quick, RelayTask.Draw) => TimeSpan.FromSeconds(45),
        (Pace.Quick, _) => TimeSpan.FromSeconds(25),
        (Pace.Relaxed, RelayTask.Draw) => TimeSpan.FromSeconds(120),
        (Pace.Relaxed, _) => TimeSpan.FromSeconds(60),
        (_, RelayTask.Draw) => TimeSpan.FromSeconds(75),
        _ => TimeSpan.FromSeconds(40),
    };

    internal static RelayRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        // A new passing order each round, so you don't always guess the same person's drawings.
        var seats = rng.Pick(s.Players, s.Players.Count).Select(p => new RelaySeat(p.SeatId, p.Name)).ToList();
        var round = new RelayRound
        {
            Seats = seats,
            Pads = Phrases(s, decks.DoodleRelay.For(s.Rating), rng, seats.Count).Select(p => new RelayPad { Phrase = p }).ToList(),
            Steps = Math.Min(seats.Count, MaxSteps),
        };
        OpenStep(round, s, now);
        return round;
    }

    /// <summary>Phrases this evening hasn't had yet. When the deck runs out, it's shuffled and starts again.</summary>
    private static List<string> Phrases(ParlorState s, IReadOnlyList<string> deck, SeededRandom rng, int count)
    {
        var fresh = deck.Except(s.UsedPrompts).ToList();
        if (fresh.Count < count)
        {
            s.UsedPrompts.Clear();
            fresh = deck.ToList();
        }
        var phrases = rng.Pick(fresh, count);
        s.UsedPrompts.AddRange(phrases);
        return phrases;
    }

    // ------------------------------------------------------------------ whose pad is where

    /// <summary>The pad a seat has in this step, or null for someone who isn't in the round.</summary>
    public static RelayPad? PadWith(RelayRound r, Guid seatId)
    {
        var seat = r.Seats.FindIndex(x => x.SeatId == seatId);
        return seat < 0 ? null : r.Pads[Wrap(seat - (r.Step - 1), r.Seats.Count)];
    }

    private static RelaySeat Holder(RelayRound r, int pad) => r.Seats[Wrap(pad + r.Step - 1, r.Seats.Count)];

    private static int Wrap(int i, int count) => ((i % count) + count) % count;

    /// <summary>The page to work from: the last with anything on it, or null for the phrase the pad started with.</summary>
    public static RelayPage? Source(RelayPad pad) => pad.Pages.LastOrDefault(p => p.Kind != PageKind.Blank);

    public static RelayTask TaskFor(RelayPad pad) => Source(pad) is { Kind: PageKind.Drawing } ? RelayTask.Guess : RelayTask.Draw;

    public static bool HasHandedIn(RelayRound r, Guid seatId) => PadWith(r, seatId) is { } pad && pad.Pages.Count >= r.Step;

    // ------------------------------------------------------------------ passing

    internal static void HandIn(RelayRound r, ParlorState s, HandInPage c)
    {
        var pad = PadWith(r, c.SeatId) ?? throw new GameRuleException("You're in from the next round.");
        var page = new RelayPage { SeatId = c.SeatId };
        if (TaskFor(pad) == RelayTask.Draw)
        {
            if (c.Drawing is { } drawing && Drawing.Problem(drawing) is { } problem) throw new GameRuleException(problem);
            if (c.Drawing is { IsEmpty: false }) (page.Kind, page.Drawing) = (PageKind.Drawing, c.Drawing);
            else page.Kind = BlankIfTimeIsUp(r, c.Now, "Draw something first. Anything!");
        }
        else
        {
            var guess = c.Text?.Trim() ?? "";
            if (guess.Length > MaxGuess) throw new GameRuleException($"Keep it under {MaxGuess} characters.");
            if (guess.Length > 0) (page.Kind, page.Text) = (PageKind.Guess, guess);
            else page.Kind = BlankIfTimeIsUp(r, c.Now, "Write what you think it is. A wild guess is fine!");
        }
        pad.Pages.Add(page);
        NextIfAllIn(r, s, c.Now);
    }

    /// <summary>A phone with nothing on it when the time runs out says so, which saves everyone the wait. Before then, it's a slip.</summary>
    private static PageKind BlankIfTimeIsUp(RelayRound r, DateTimeOffset now, string otherwise) =>
        r.Deadline <= now ? PageKind.Blank : throw new GameRuleException(otherwise);

    /// <summary>Time's up, grace and all: whoever hasn't handed anything in leaves a blank page.</summary>
    internal static void CloseStep(RelayRound r, ParlorState s, DateTimeOffset now) => FillBlanks(r, s, now, _ => true);

    /// <summary>Blank pages for anyone who has left.</summary>
    internal static void SkipTheGone(RelayRound r, ParlorState s, DateTimeOffset now) => FillBlanks(r, s, now, seat => s.FindPlayer(seat.SeatId) is null);

    private static void FillBlanks(RelayRound r, ParlorState s, DateTimeOffset now, Func<RelaySeat, bool> who)
    {
        for (var i = 0; i < r.Pads.Count; i++)
        {
            var holder = Holder(r, i);
            if (r.Pads[i].Pages.Count < r.Step && who(holder)) r.Pads[i].Pages.Add(new RelayPage { SeatId = holder.SeatId, Kind = PageKind.Blank });
        }
        NextIfAllIn(r, s, now);
    }

    private static void NextIfAllIn(RelayRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Pads.Any(p => p.Pages.Count < r.Step)) return;
        if (r.Step < r.Steps)
        {
            r.Step++;
            OpenStep(r, s, now);
            return;
        }
        r.Stage = RelayStage.Reveal;
        r.Deadline = null;
    }

    private static void OpenStep(RelayRound r, ParlorState s, DateTimeOffset now)
    {
        // A step usually has one kind of task, but a blank page can mix them. Then everyone gets the longer time.
        var tasks = r.Pads.Select(TaskFor).ToList();
        r.Deadline = now + TimeFor(tasks.Contains(RelayTask.Draw) ? RelayTask.Draw : RelayTask.Guess, s.Pace);
        SkipTheGone(r, s, now);
    }

    // ------------------------------------------------------------------ the reveal

    internal static void Turn(RelayRound r, TurnPage c)
    {
        var pad = r.Pads[r.OpenPad];
        var owner = r.Seats[r.OpenPad];
        if (c.SeatId is { } seat && seat != owner.SeatId) throw new GameRuleException($"This is {owner.Name}'s pad to show.");
        if (r.Shown < pad.Pages.Count)
        {
            r.Shown++;
            return;
        }
        // The TV can always move on, in case its owner has wandered off. The owner has a page to pick first.
        if (c.SeatId is not null && pad.Favorite is null && CanBePicked(r, pad).Any()) throw new GameRuleException("Pick your favorite page first.");
        if (r.OpenPad < r.Pads.Count - 1) (r.OpenPad, r.Shown) = (r.OpenPad + 1, 0);
        else r.Stage = RelayStage.Scores;
    }

    /// <summary>Pages its owner can choose between: somebody else's, with something on them.</summary>
    public static IEnumerable<int> CanBePicked(RelayRound r, RelayPad pad)
    {
        var owner = r.Seats[r.Pads.IndexOf(pad)].SeatId;
        return Enumerable.Range(0, pad.Pages.Count).Where(i => pad.Pages[i] is { Kind: not PageKind.Blank, Hidden: false } p && p.SeatId != owner);
    }

    internal static void Pick(RelayRound r, ParlorState s, PickFavorite c)
    {
        var pad = r.Pads[r.OpenPad];
        if (c.SeatId != r.Seats[r.OpenPad].SeatId) throw new GameRuleException($"{r.Seats[r.OpenPad].Name} picks the favorite: it's their pad.");
        if (r.Shown < pad.Pages.Count) throw new GameRuleException("See every page first.");
        if (!CanBePicked(r, pad).Contains(c.Page)) throw new GameRuleException("Pick a page someone else made.");
        pad.Favorite = c.Page;
        if (s.FindPlayer(pad.Pages[c.Page].SeatId) is { } author) author.Score++;
    }

    internal static void Hide(RelayRound r, HidePage c)
    {
        if (r.Stage == RelayStage.Passing || c.Pad < 0 || c.Pad >= r.Pads.Count || c.Page < 0 || c.Page >= r.Pads[c.Pad].Pages.Count)
            throw new GameRuleException("That page isn't on the screen.");
        r.Pads[c.Pad].Pages[c.Page].Hidden = c.Hidden;
    }
}
