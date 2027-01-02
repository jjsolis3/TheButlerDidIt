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
///
/// Stars (#174), most of them wins the round:
/// - One for every right guess, for whoever guessed it and for whoever drew it.
/// - One for each pad's favorite page, which its first player picks.
///
/// A guess is about the drawing in front of it, so it's measured against the words that drawing was made from. Only the
/// first guess on a pad has the phrase itself to live up to: nobody pays for a mistake made before them. The same words
/// count by themselves. Whether "a dog in a hat" is right about "a puppy wearing a cap", no program should decide: everyone
/// else votes on it. Not whoever guessed or drew it, since they both win by a yes.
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
        var seats = rng.Pick(s.ToDeal.ToList(), s.ToDeal.Count()).Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var round = new RelayRound
        {
            Seats = seats,
            Pads = ParlorEngine.Prompts(s, s.Deck?.DoodleRelay ?? [], decks.DoodleRelay.For(s.Rating), rng, seats.Count).Select(p => new RelayPad { Phrase = p }).ToList(),
            Steps = Math.Min(seats.Count, MaxSteps),
        };
        OpenStep(round, s, now);
        return round;
    }

    // ------------------------------------------------------------------ whose pad is where

    /// <summary>The pad a seat has in this step, or null for someone who isn't in the round.</summary>
    public static RelayPad? PadWith(RelayRound r, Guid seatId)
    {
        var seat = r.Seats.FindIndex(x => x.SeatId == seatId);
        return seat < 0 ? null : r.Pads[Wrap(seat - (r.Step - 1), r.Seats.Count)];
    }

    private static RoundSeat Holder(RelayRound r, int pad) => r.Seats[Wrap(pad + r.Step - 1, r.Seats.Count)];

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
    internal static void SkipTheGone(RelayRound r, ParlorState s, DateTimeOffset now) => FillBlanks(r, s, now, seat => s.FindPlaying(seat.SeatId) is null);

    private static void FillBlanks(RelayRound r, ParlorState s, DateTimeOffset now, Func<RoundSeat, bool> who)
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

    internal static void Turn(RelayRound r, ParlorState s, TurnPage c)
    {
        var pad = r.Pads[r.OpenPad];
        var owner = r.Seats[r.OpenPad];
        if (c.SeatId is { } seat && seat != owner.SeatId) throw new GameRuleException($"This is {owner.Name}'s pad to show.");
        if (r.Shown < pad.Pages.Count)
        {
            r.Shown++;
            if (r.Shown == pad.Pages.Count && !IsVoting(r, s)) Count(r); // all the same words, or nobody there to ask
            return;
        }
        // The TV can always move on, in case somebody has wandered off. The owner has a page to pick first, and waits for the votes.
        if (c.SeatId is not null && pad.Favorite is null && CanBePicked(r, pad).Any()) throw new GameRuleException("Pick your favorite page first.");
        if (c.SeatId is not null && IsVoting(r, s)) throw new GameRuleException("Not everyone has voted yet.");
        Count(r);
        if (r.OpenPad < r.Pads.Count - 1) (r.OpenPad, r.Shown) = (r.OpenPad + 1, 0);
        else Finish(r, s);
    }

    private static void Finish(RelayRound r, ParlorState s)
    {
        r.Stage = RelayStage.Scores;
        // Places, like in the other games: with eight players there are dozens of stars, and one round shouldn't decide the evening.
        ParlorEngine.AwardPlaces(s, r.Points, r.Seats.Select(x => KeyValuePair.Create(x.SeatId, StarsOf(r, x.SeatId).Total)).Where(x => x.Value > 0));
    }

    internal static void SomeoneLeft(RelayRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Stage == RelayStage.Passing) SkipTheGone(r, s, now);
        else CountIfAllIn(r, s);
    }

    // ------------------------------------------------------------------ who guessed right

    /// <param name="Page">The guess.</param>
    /// <param name="Drawing">The page with the drawing it's about.</param>
    /// <param name="Words">What that drawing was supposed to be.</param>
    public readonly record struct Guess(int Page, int Drawing, string Words);

    /// <summary>The guesses on a pad that can be right or wrong. Not when the host has hidden any part of it: nobody could tell.</summary>
    public static IEnumerable<Guess> Guesses(RelayPad pad)
    {
        for (var i = 0; i < pad.Pages.Count; i++)
        {
            if (pad.Pages[i].Kind != PageKind.Guess) continue;
            var drawing = pad.Pages.FindLastIndex(i - 1, p => p.Kind != PageKind.Blank);
            var words = drawing == 0 ? -1 : pad.Pages.FindLastIndex(drawing - 1, p => p.Kind != PageKind.Blank);
            if (pad.Pages[i].Hidden || pad.Pages[drawing].Hidden || (words >= 0 && pad.Pages[words].Hidden)) continue;
            yield return new(i, drawing, words < 0 ? pad.Phrase : pad.Pages[words].Text!);
        }
    }

    public static bool IsTheSame(RelayPad pad, Guess g) => LooseText.SameThing(pad.Pages[g.Page].Text!, g.Words);

    /// <summary>The guesses this player votes on: those that aren't plainly right, and that they neither made nor drew.</summary>
    public static List<Guess> ToJudge(RelayPad pad, Guid seatId) =>
        Guesses(pad).Where(g => !IsTheSame(pad, g) && pad.Pages[g.Page].SeatId != seatId && pad.Pages[g.Drawing].SeatId != seatId).ToList();

    /// <summary>Who the open pad is waiting for. Nobody before its last page has been turned, and after the count.</summary>
    public static List<RoundSeat> StillToVote(RelayRound r, ParlorState s)
    {
        if (r.Stage != RelayStage.Reveal || r.Pads[r.OpenPad] is not { Counted: false } pad || r.Shown < pad.Pages.Count) return [];
        return r.Seats.Where(x => s.FindPlaying(x.SeatId) is not null && !pad.Votes.ContainsKey(x.SeatId) && ToJudge(pad, x.SeatId).Count > 0).ToList();
    }

    public static bool IsVoting(RelayRound r, ParlorState s) => StillToVote(r, s).Count > 0;

    internal static void Judge(RelayRound r, ParlorState s, JudgeGuesses c)
    {
        var pad = r.Pads[r.OpenPad];
        if (r.Seats.All(x => x.SeatId != c.SeatId)) throw new GameRuleException("You're in from the next round.");
        if (r.Shown < pad.Pages.Count) throw new GameRuleException("See every page first.");
        var may = ToJudge(pad, c.SeatId).Select(g => g.Page).ToList();
        if (may.Count == 0 || c.Right.Except(may).Any()) throw new GameRuleException("You can't vote on your own guess, or on a guess about your own drawing.");
        pad.Votes[c.SeatId] = c.Right.Distinct().ToList();
        CountIfAllIn(r, s);
    }

    /// <summary>The last vote counts them. When there's nothing to vote on (any more), that waits until the page is turned: a page the host has hidden may come back.</summary>
    private static void CountIfAllIn(RelayRound r, ParlorState s)
    {
        if (r.Stage == RelayStage.Reveal && r.Pads[r.OpenPad].Votes.Count > 0 && !IsVoting(r, s)) Count(r);
    }

    /// <summary>A guess is right when at least half of those who voted on it say so. Without a single vote it isn't.</summary>
    internal static void Count(RelayRound r)
    {
        var pad = r.Pads[r.OpenPad];
        if (pad.Counted) return;
        pad.Counted = true;
        foreach (var g in Guesses(pad))
        {
            var votes = pad.Votes.Where(v => pad.Pages[g.Page].SeatId != v.Key && pad.Pages[g.Drawing].SeatId != v.Key).ToList();
            pad.Pages[g.Page].Right = IsTheSame(pad, g) || (votes.Count > 0 && 2 * votes.Count(v => v.Value.Contains(g.Page)) >= votes.Count);
        }
    }

    /// <param name="Guessed">Right guesses.</param>
    /// <param name="Drawn">Drawings somebody guessed right.</param>
    /// <param name="Favorites">Pages that were somebody's favorite.</param>
    public readonly record struct Stars(int Guessed, int Drawn, int Favorites)
    {
        public int Total => Guessed + Drawn + Favorites;
    }

    public static Stars StarsOf(RelayRound r, Guid seatId) => new(
        r.Pads.Sum(pad => pad.Pages.Count(p => p.Right == true && p.SeatId == seatId)),
        r.Pads.Sum(pad => Enumerable.Range(0, pad.Pages.Count).Count(i => pad.Pages[i].Right == true && pad.Pages[pad.Pages.FindLastIndex(i - 1, p => p.Kind != PageKind.Blank)].SeatId == seatId)),
        r.Pads.Count(pad => pad.Favorite is { } favorite && pad.Pages[favorite].SeatId == seatId));

    // ------------------------------------------------------------------ the favorite, and what the host hides

    /// <summary>Pages its owner can choose between: somebody else's, with something on them.</summary>
    public static IEnumerable<int> CanBePicked(RelayRound r, RelayPad pad)
    {
        var owner = r.Seats[r.Pads.IndexOf(pad)].SeatId;
        return Enumerable.Range(0, pad.Pages.Count).Where(i => pad.Pages[i] is { Kind: not PageKind.Blank, Hidden: false } p && p.SeatId != owner);
    }

    internal static void Pick(RelayRound r, PickFavorite c)
    {
        var pad = r.Pads[r.OpenPad];
        if (c.SeatId != r.Seats[r.OpenPad].SeatId) throw new GameRuleException($"{r.Seats[r.OpenPad].Name} picks the favorite: it's their pad.");
        if (r.Shown < pad.Pages.Count) throw new GameRuleException("See every page first.");
        if (!CanBePicked(r, pad).Contains(c.Page)) throw new GameRuleException("Pick a page someone else made.");
        pad.Favorite = c.Page;
    }

    internal static void Hide(RelayRound r, ParlorState s, HidePage c)
    {
        if (r.Stage == RelayStage.Passing || c.Pad < 0 || c.Pad >= r.Pads.Count || c.Page < 0 || c.Page >= r.Pads[c.Pad].Pages.Count)
            throw new GameRuleException("That page isn't on the screen.");
        var pad = r.Pads[c.Pad];
        var guesses = Guesses(pad).Count();
        pad.Pages[c.Page].Hidden = c.Hidden;
        // A guess has come back. Whoever voted without it is asked again: their vote would say it's wrong, and they never saw it.
        if (!pad.Counted && Guesses(pad).Count() > guesses) pad.Votes.Clear();
        CountIfAllIn(r, s); // the one page somebody still had to vote on may have gone
    }
}
