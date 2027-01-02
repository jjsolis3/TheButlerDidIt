using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Slip-Up (#159): describe phrases for your team, as many as you can, without slipping.
///
/// - A slip is an "um" (or a long pause), saying a word from the phrase, or breaking the rule on the TV.
/// - Two teams take turns until everyone has described once. Uneven teams get the same number of turns: someone in the
///   smaller one goes twice. Both teams play by the same rule, then there's a new one.
/// - Three players are too few for teams: one describes, one guesses, one has the buzzer, and the parts go round until
///   everyone has described for, and been buzzed by, each of the others.
/// - A phrase that's guessed is a point for the describer's side. The first buzz stops the clock. A slip is a point for
///   the side that caught it, and that phrase is gone. A false alarm gives the describer a few seconds more, so buzzing
///   at everything doesn't pay.
/// - Nobody judges alone: whoever described can own up, whoever buzzed can take it back, and the host settles the rest.
/// - Most points takes 3 to the evening for each player, and everyone else whose side scored takes 1.
/// </summary>
public static class SlipUp
{
    public const int MaxSkips = 3;

    /// <summary>Without a clock, a turn is this many phrases.</summary>
    public const int PhrasesWithoutClock = 5;

    public static readonly TimeSpan FalseAlarm = TimeSpan.FromSeconds(5);

    /// <summary>How long a turn is, or null without a clock.</summary>
    public static TimeSpan? TimeFor(Pace pace) => pace switch
    {
        Pace.Quick => TimeSpan.FromSeconds(40),
        Pace.Relaxed => TimeSpan.FromSeconds(90),
        Pace.NoClock => null,
        _ => TimeSpan.FromSeconds(60),
    };

    internal static SlipRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng)
    {
        var seats = rng.Pick(s.ToDeal.ToList(), s.ToDeal.Count()).Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var ids = seats.Select(x => x.SeatId).ToList();
        var r = new SlipRound { Seats = seats };
        if (ids.Count == 3)
        {
            r.Sides = seats.Select(x => new SlipSide { Name = x.Name, Seats = [x.SeatId] }).ToList();
            var rules = Rules(2);
            for (var lap = 0; lap < 2; lap++)
                for (var i = 0; i < 3; i++) r.Turns.Add(new SlipTurn { Describer = ids[i], Guesser = ids[(i + 1 + lap) % 3], Rule = rules[lap] });
        }
        else
        {
            var half = (ids.Count + 1) / 2;
            r.Sides = [new SlipSide { Name = "Foxes", Seats = ids[..half] }, new SlipSide { Name = "Owls", Seats = ids[half..] }];
            var rules = Rules(half);
            for (var lap = 0; lap < half; lap++)
                foreach (var side in r.Sides) r.Turns.Add(new SlipTurn { Describer = side.Seats[lap % side.Seats.Count], Rule = rules[lap] });
        }
        return r;

        List<string> Rules(int count) => ParlorEngine.Prompts(s, [], decks.SlipUp.Rules, rng, count);
    }

    /// <summary>What a seat does in the turn that's on, or null when they have no part in the round.</summary>
    public static SlipRole? RoleOf(SlipRound r, Guid seat)
    {
        if (r.Now is not { } turn || r.Seats.All(x => x.SeatId != seat)) return null;
        if (seat == turn.Describer) return SlipRole.Describer;
        var guesses = turn.Guesser is { } one ? seat == one : SideOf(r, seat) == SideOf(r, turn.Describer);
        return guesses ? SlipRole.Guesser : SlipRole.Buzzer;
    }

    public static SlipSide? SideOf(SlipRound r, Guid seat) => r.Sides.FirstOrDefault(x => x.Seats.Contains(seat));

    /// <summary>The same phrase the tap was about. Anything else came too late: the describer has moved on.</summary>
    internal static bool IsAbout(ParlorState s, int round, int turn, int card) =>
        s.Slip is { } r && round == s.Round && turn == r.Turn && card == r.Cards.Count;

    public static int SkipsLeft(SlipRound r) => MaxSkips - r.Cards.Count(c => c.Result == SlipCardResult.Skipped);

    // ------------------------------------------------------------------ a turn

    internal static void Begin(SlipRound r, ParlorState s, ParlorDecks decks, BeginTurn c)
    {
        if (c.SeatId is { } seat && RoleOf(r, seat) != SlipRole.Describer) throw new GameRuleException("It isn't your turn.");
        r.Cards = [];
        r.CardsBy = r.Now!.Describer;
        r.Stage = SlipStage.Talking;
        r.Deadline = c.Now + TimeFor(s.Pace);
        Draw(r, s, decks);
    }

    private static void Draw(SlipRound r, ParlorState s, ParlorDecks decks)
    {
        var rng = new SeededRandom(s.Seed + 7919L * s.Round + 104_729L * ++r.Drawn);
        r.Cards.Add(new SlipCard { Phrase = ParlorEngine.Prompts(s, s.Deck?.SlipUp ?? [], decks.SlipUp.For(s.Rating), rng, 1)[0] });
    }

    internal static void Done(SlipRound r, ParlorState s, ParlorDecks decks, PhraseDone c)
    {
        if (RoleOf(r, c.SeatId) != SlipRole.Describer) throw new GameRuleException("Only whoever is describing can do that.");
        if (!c.Guessed && SkipsLeft(r) <= 0) throw new GameRuleException("No skips left this turn.");
        if (c.Guessed)
        {
            Score(r, SlipRole.Describer, SlipRole.Guesser);
            s.Tally.Add(Feats.Explained, c.SeatId);
        }
        Close(r, s, decks, c.Guessed ? SlipCardResult.Guessed : SlipCardResult.Skipped);
    }

    /// <summary>A point for every side with someone in one of these parts. With teams that's always one side.</summary>
    private static void Score(SlipRound r, params SlipRole[] roles)
    {
        foreach (var side in r.Sides.Where(x => x.Seats.Any(seat => RoleOf(r, seat) is { } role && roles.Contains(role)))) side.Points++;
    }

    /// <summary>That phrase is done with. On to the next, unless a turn without a clock has had its share.</summary>
    private static void Close(SlipRound r, ParlorState s, ParlorDecks decks, SlipCardResult result)
    {
        r.Cards[^1].Result = result;
        if (TimeFor(s.Pace) is null && r.Cards.Count >= PhrasesWithoutClock) EndTurn(r, s);
        else Draw(r, s, decks);
    }

    private static void EndTurn(SlipRound r, ParlorState s)
    {
        r.Cards[^1].Result ??= SlipCardResult.OutOfTime;
        (r.Stage, r.Deadline, r.Left, r.BuzzedBy) = (SlipStage.Ready, null, null, null);
        r.Turn++;
        if (r.Now is null) Finish(r, s);
    }

    // ------------------------------------------------------------------ the buzzer

    internal static void Press(SlipRound r, Buzz c)
    {
        if (RoleOf(r, c.SeatId) != SlipRole.Buzzer) throw new GameRuleException("You don't have the buzzer this turn.");
        r.Stage = SlipStage.Buzzed;
        r.BuzzedBy = c.SeatId;
        r.Left = r.Deadline is { } end ? (end > c.Now ? end - c.Now : TimeSpan.Zero) : null;
        r.Deadline = null;
    }

    internal static void Settle(SlipRound r, ParlorState s, ParlorDecks decks, SettleBuzz c)
    {
        // Against yourself you can always rule. The rest is for the host.
        if (c.SeatId is { } seat && !(c.Slip ? RoleOf(r, seat) == SlipRole.Describer : seat == r.BuzzedBy))
            throw new GameRuleException(c.Slip ? "Only whoever is describing can own up." : "Only whoever buzzed can take it back.");
        if (c.Slip) s.Tally.Add(Feats.Heard, r.BuzzedBy!.Value);
        Resume(r, c.Now, c.Slip ? TimeSpan.Zero : FalseAlarm);
        if (!c.Slip) return;
        Score(r, SlipRole.Buzzer);
        Close(r, s, decks, SlipCardResult.Slipped);
    }

    private static void Resume(SlipRound r, DateTimeOffset now, TimeSpan extra) =>
        (r.Stage, r.Deadline, r.Left, r.BuzzedBy) = (SlipStage.Talking, now + r.Left + extra, null, null);

    // ------------------------------------------------------------------ the end, the clock, and people leaving

    private static void Finish(SlipRound r, ParlorState s)
    {
        (r.Stage, r.Deadline, r.Left, r.BuzzedBy) = (SlipStage.Scores, null, null, null);
        var most = r.Sides.Max(x => x.Points);
        foreach (var side in r.Sides.Where(x => x.Points > 0))
            foreach (var seat in side.Seats)
            {
                if (s.FindPlaying(seat) is not { } player) continue;
                r.Points[seat] = side.Points == most ? 3 : 1;
                player.Score += r.Points[seat];
            }
    }

    internal static void TimeIsUp(SlipRound r, ParlorState s) => EndTurn(r, s);

    internal static void SomeoneLeft(SlipRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver || SideOf(r, seat) is not { } side) return;
        var (describing, buzzed) = (r.Open is not null && r.Now!.Describer == seat, r.BuzzedBy == seat);
        r.Seats.RemoveAll(x => x.SeatId == seat);
        side.Seats.Remove(seat);

        // Nobody left to guess: what they have so far counts.
        if (side.Seats.Count < 2)
        {
            if (r.Open is { } card) card.Result = SlipCardResult.OutOfTime;
            r.CutShort = true;
            Finish(r, s);
            return;
        }
        // Their team keeps its turns. Whoever has the fewest takes each one over.
        for (var i = describing ? r.Turn + 1 : r.Turn; i < r.Turns.Count; i++)
            if (r.Turns[i].Describer == seat) r.Turns[i].Describer = side.Seats.MinBy(x => r.Turns.Count(t => t.Describer == x));
        if (describing) EndTurn(r, s);
        else if (buzzed) Resume(r, now, TimeSpan.Zero);
    }
}
