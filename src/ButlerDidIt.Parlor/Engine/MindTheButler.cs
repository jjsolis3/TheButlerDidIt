using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Mind the Butler (#166): twenty doors with a word on each. Behind some is what your team is looking for, behind one
/// is the butler.
///
/// - Two teams. One of each has the floor plan on their phone, and gives a clue: one word, and how many doors it's about.
///   The rest of the team opens that many, or one more: for a door an earlier clue was about.
/// - They go on for as long as they find their own. An empty door ends the turn, and so does the other team's, which is
///   then found for them. Opening the butler's door loses the round on the spot.
/// - The first team to find everything wins. It takes 3 to the evening for each player, and the other takes 1, unless
///   the butler caught them.
/// - The team that starts has one door more to find.
/// - Two or three players are too few for teams, so they play together. Everyone knows a few doors of their own, and one
///   with the butler behind it, and gives the others clues about theirs in turn. They find everything in a few clues, or
///   they don't: the same points for everyone.
/// - Opening a door takes more than half of those who may: they point at it first, for everyone to see. That way nobody
///   opens one by accident, or over everyone else's heads.
/// - Nobody has to give the clues. The floor plan isn't on anyone's phone until they've said yes, so whoever says no can
///   still guess.
/// </summary>
public static class MindTheButler
{
    /// <summary>Pointing at this means: let's stop here.</summary>
    public const int Stop = -1;

    /// <summary>What the team that starts has to find. The other has one less.</summary>
    public const int ToFind = 7;

    public const int LargestTogether = 3;

    /// <summary>How long each part lasts, or null without a clock.</summary>
    public static TimeSpan? TimeFor(Pace pace, ButlerStage stage) => (pace, stage) switch
    {
        (Pace.NoClock, _) or (_, ButlerStage.Choosing or ButlerStage.Scores) => null,
        (Pace.Quick, _) => TimeSpan.FromSeconds(60),
        (Pace.Relaxed, _) => TimeSpan.FromMinutes(4),
        _ => TimeSpan.FromMinutes(2),
    };

    /// <summary>Playing together: what each player has to get found, and in how many clues for everyone.</summary>
    private static (int Each, int Turns) Together(int players) => players == 2 ? (5, 7) : (4, 8);

    internal static ButlerRound Deal(ParlorState s, ParlorDecks decks, SeededRandom rng, DateTimeOffset now)
    {
        var seats = rng.Pick(s.ToDeal.ToList(), s.ToDeal.Count()).Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var r = new ButlerRound { Seats = seats, Together = seats.Count <= LargestTogether };
        var behind = new List<(DoorKind Kind, int? Side)>();
        if (r.Together)
        {
            var (each, turns) = Together(seats.Count);
            r.Turns = turns;
            r.Sides = seats.Select(x => new ButlerSide { Name = x.Name, Seats = [x.SeatId], ClueGiver = x.SeatId, Ready = true }).ToList();
            for (var side = 0; side < seats.Count; side++)
            {
                behind.AddRange(Enumerable.Repeat((DoorKind.Find, (int?)side), each));
                behind.Add((DoorKind.Butler, side));
            }
            Ask(r, s, now);
        }
        else
        {
            var half = (seats.Count + 1) / 2;
            r.Sides = [Team("Foxes", seats[..half]), Team("Owls", seats[half..])];
            for (var side = 0; side < 2; side++) behind.AddRange(Enumerable.Repeat((DoorKind.Find, (int?)side), ToFind - side));
            behind.Add((DoorKind.Butler, null));
        }
        while (behind.Count < WordDeck.WordsPerBoard) behind.Add((DoorKind.Empty, null));
        r.Doors = Words(s, decks, rng).Zip(rng.Pick(behind, behind.Count), (word, door) => new Door { Word = word, Kind = door.Kind, Side = door.Side }).ToList();
        return r;

        // Whoever has given the clues least often this evening is asked first. (OrderBy keeps the shuffled order among equals.)
        ButlerSide Team(string name, IEnumerable<RoundSeat> members)
        {
            var ids = members.Select(x => x.SeatId).OrderBy(x => s.GaveClues.Count(y => y == x)).ToList();
            return new() { Name = name, Seats = ids, ClueGiver = ids[0] };
        }
    }

    /// <summary>
    /// A board's words. At most half are from the host's own deck: when every word is about the same vacation, every clue
    /// fits half the board.
    /// </summary>
    private static List<string> Words(ParlorState s, ParlorDecks decks, SeededRandom rng)
    {
        var own = s.Deck?.MindTheButler ?? [];
        // "Beach" and "The beach" can't be on one board, and the host's is the one that stays.
        var ours = decks.MindTheButler.For(s.Rating).Where(w => !own.Any(o => LooseText.SameThing(o, w))).ToList();
        const int half = WordDeck.WordsPerBoard / 2;
        List<string> words = [.. ParlorEngine.Prompts(s, own, ours, rng, half), .. ParlorEngine.Prompts(s, [], ours, rng, WordDeck.WordsPerBoard - half)];
        return rng.Pick(words, words.Count);
    }

    // ------------------------------------------------------------------ who does what, and who knows what

    public static int? SideOf(ButlerRound r, Guid seat) => r.Sides.FindIndex(x => x.Seats.Contains(seat)) is >= 0 and var i ? i : null;

    /// <summary>Everyone who may open doors this turn.</summary>
    public static List<Guid> Openers(ButlerRound r) =>
        (r.Together ? r.Sides.Where((_, i) => i != r.Up).SelectMany(x => x.Seats) : r.Sides[r.Up].Seats.Where(x => x != r.Sides[r.Up].ClueGiver)).ToList();

    /// <summary>What a seat does this turn, or null when they have no part in the round.</summary>
    public static ButlerRole? RoleOf(ButlerRound r, Guid seat) =>
        SideOf(r, seat) is null ? null : seat == r.Sides[r.Up].ClueGiver ? ButlerRole.Hints : Openers(r).Contains(seat) ? ButlerRole.Opens : ButlerRole.Waits;

    /// <summary>Someone who has been asked to give the clues, and hasn't answered.</summary>
    public static bool IsAsked(ButlerRound r, Guid seat) => r.Stage == ButlerStage.Choosing && r.Sides.Any(x => x.ClueGiver == seat && !x.Ready);

    /// <summary>
    /// The doors a seat knows about, by number. In teams that's all of them for who gives the clues, and none for the
    /// others. Playing together, everyone knows their own and one of the butler's.
    /// </summary>
    public static IEnumerable<int> KnownTo(ButlerRound r, Guid seat)
    {
        if (SideOf(r, seat) is not { } side || r.Sides[side].ClueGiver != seat || !r.Sides[side].Ready) return [];
        return Enumerable.Range(0, r.Doors.Count).Where(i => !r.Together || r.Doors[i].Side == side);
    }

    /// <summary>What a side still has to find.</summary>
    public static int Left(ButlerRound r, int side) => r.Doors.Count(d => d is { Kind: DoorKind.Find, Open: false } && d.Side == side);

    /// <summary>More than half of those who may open doors.</summary>
    public static int Needed(ButlerRound r) => Openers(r).Count / 2 + 1;

    /// <summary>Enough people are pointing at it, this one among them.</summary>
    public static bool CanOpen(ButlerRound r, Guid seat, int door) =>
        r.Stage == ButlerStage.Opening && r.Pointing.TryGetValue(seat, out var at) && at == door && r.Pointing.Values.Count(x => x == door) >= Needed(r);

    // ------------------------------------------------------------------ who gives the clues

    internal static void Take(ButlerRound r, ParlorState s, TakeFloorPlan c)
    {
        r.Sides[SideOf(r, c.SeatId)!.Value].Ready = true;
        s.GaveClues.Add(c.SeatId);
        if (r.Sides.All(x => x.Ready)) Ask(r, s, c.Now);
    }

    internal static void Pass(ButlerRound r, PassFloorPlan c)
    {
        var side = r.Sides[SideOf(r, c.SeatId)!.Value];
        side.ClueGiver = side.Seats[(side.Seats.IndexOf(c.SeatId) + 1) % side.Seats.Count];
    }

    // ------------------------------------------------------------------ a turn

    /// <summary>The side that's up is asked for a clue.</summary>
    private static void Ask(ButlerRound r, ParlorState s, DateTimeOffset now)
    {
        r.Stage = ButlerStage.Clue;
        r.Deadline = now + TimeFor(s.Pace, r.Stage);
    }

    internal static void Give(ButlerRound r, ParlorState s, GiveDoorClue c)
    {
        if (RoleOf(r, c.SeatId) != ButlerRole.Hints) throw new GameRuleException("It isn't your turn to give a clue.");
        if (WordClue.IsEmpty(c.Text) && r.Deadline <= c.Now) return; // the time ran out on an empty phone: the tick moves on
        var text = WordClue.Checked(c.Text, r.Doors.Where(d => !d.Open).Select(d => d.Word));
        if (c.Count < 1 || c.Count > Left(r, r.Up)) throw new GameRuleException("Say how many of your doors it's about.");
        r.Clues.Add(new ButlerClue { Turn = r.Turn, Side = r.Up, Text = text, Count = c.Count });
        r.Stage = ButlerStage.Opening;
        r.Deadline = c.Now + TimeFor(s.Pace, r.Stage);
    }

    internal static void Hide(ButlerRound r, HideDoorClue c) =>
        (r.Clues.FirstOrDefault(x => x.Turn == c.Turn) ?? throw new GameRuleException("There's no such clue.")).Hidden = c.Hidden;

    internal static void Point(ButlerRound r, PointAtDoor c)
    {
        CheckOpener(r, c.SeatId);
        if (c.Door != Stop)
        {
            if (c.Door < 0 || c.Door >= r.Doors.Count || r.Doors[c.Door].Open) throw new GameRuleException("Pick a door that's still closed.");
            // Playing together, opening your own door for somebody else's clue would be cheating.
            if (KnownTo(r, c.SeatId).Contains(c.Door)) throw new GameRuleException("You know what's behind that one. Look for theirs.");
        }
        r.Pointing[c.SeatId] = c.Door;
    }

    internal static void Open(ButlerRound r, ParlorState s, OpenDoor c)
    {
        CheckOpener(r, c.SeatId);
        if (!CanOpen(r, c.SeatId, c.Door)) throw new GameRuleException("More of you have to point at it first.");
        if (c.Door == Stop) { NextTurn(r, s, c.Now); return; }

        var door = r.Doors[c.Door];
        door.Open = true;
        r.Opened++;
        r.Pointing.Clear();
        if (door.Kind == DoorKind.Butler) { Finish(r, s, ButlerOutcome.Caught, r.Together ? null : 1 - r.Up); return; }
        var theirs = door.Kind == DoorKind.Find && door.Side == r.Up;
        if (theirs) r.Clues[^1].Found++;
        if (door.Kind == DoorKind.Find && FoundBy(r) is { } winner) { Finish(r, s, ButlerOutcome.AllFound, r.Together ? null : winner); return; }
        if (!theirs || Left(r, r.Up) == 0 || r.Opened > r.Clues[^1].Count) NextTurn(r, s, c.Now);
    }

    /// <summary>The same turn, with the same doors open, as the tap was about. Anything else came too late.</summary>
    internal static bool IsAbout(ParlorState s, int round, int turn, int opened) =>
        s.Butler is { Stage: ButlerStage.Opening } r && round == s.Round && turn == r.Turn && opened == r.Opened;

    private static void CheckOpener(ButlerRound r, Guid seat)
    {
        if (RoleOf(r, seat) != ButlerRole.Opens) throw new GameRuleException("It isn't your turn to open doors.");
    }

    /// <summary>The team that has found everything. Playing together, anyone once everybody has.</summary>
    private static int? FoundBy(ButlerRound r)
    {
        var done = Enumerable.Range(0, r.Sides.Count).Where(i => Left(r, i) == 0).ToList();
        return done.Count == (r.Together ? r.Sides.Count : 1) ? done[0] : null;
    }

    private static void NextTurn(ButlerRound r, ParlorState s, DateTimeOffset now)
    {
        r.Pointing.Clear();
        r.Opened = 0;
        r.Turn++;
        if (r.Turn >= r.Turns) { Finish(r, s, ButlerOutcome.OutOfClues, null); return; }
        // Playing together, someone whose doors are all found has no more clues to give.
        do r.Up = (r.Up + 1) % r.Sides.Count; while (Left(r, r.Up) == 0);
        Ask(r, s, now);
    }

    // ------------------------------------------------------------------ the end, the clock, and people leaving

    private static void Finish(ButlerRound r, ParlorState s, ButlerOutcome outcome, int? winner)
    {
        (r.Stage, r.Deadline, r.Outcome, r.Winner) = (ButlerStage.Scores, null, outcome, winner);
        r.Pointing.Clear();
        if (outcome == ButlerOutcome.CalledOff) return;
        for (var side = 0; side < r.Sides.Count; side++)
        {
            var points = r.Together
                ? outcome switch { ButlerOutcome.AllFound => 3, ButlerOutcome.OutOfClues when FoundHalf(r) => 1, _ => 0 }
                : side == winner ? 3 : outcome == ButlerOutcome.Caught ? 0 : 1;
            if (points == 0) continue;
            foreach (var seat in r.Sides[side].Seats)
            {
                if (s.FindPlaying(seat) is not { } player) continue;
                r.Points[seat] = points;
                player.Score += points;
            }
        }
    }

    private static bool FoundHalf(ButlerRound r)
    {
        var all = r.Doors.Where(d => d.Kind == DoorKind.Find).ToList();
        return all.Count(d => d.Open) * 2 >= all.Count;
    }

    internal static void TimeIsUp(ButlerRound r, ParlorState s, DateTimeOffset now) => NextTurn(r, s, now);

    internal static void SomeoneLeft(ButlerRound r, ParlorState s, Guid seat, DateTimeOffset now)
    {
        if (r.IsOver || SideOf(r, seat) is not { } index) return;
        var side = r.Sides[index];
        r.Pointing.Remove(seat);
        if (r.Together) { LeftTogether(r, s, index, now); return; }

        // A team needs someone to give a clue and someone to hear it.
        if (side.Seats.Count <= 2) { Finish(r, s, ButlerOutcome.CalledOff, null); return; }
        var next = side.Seats[(side.Seats.IndexOf(seat) + 1) % side.Seats.Count];
        side.Seats.Remove(seat);
        r.Seats.RemoveAll(x => x.SeatId == seat);
        if (side.ClueGiver != seat) return;
        // Somebody has to: halfway through a round there's no time to ask around.
        side.ClueGiver = next;
        r.Pointing.Remove(next);
        if (r.Stage == ButlerStage.Clue && r.Up == index) Ask(r, s, now);
    }

    /// <summary>Nobody is left who knows about their doors, so those are just doors now.</summary>
    private static void LeftTogether(ButlerRound r, ParlorState s, int index, DateTimeOffset now)
    {
        if (r.Seats.Count <= 2) { Finish(r, s, ButlerOutcome.CalledOff, null); return; }
        foreach (var door in r.Doors.Where(d => d.Side == index && !d.Open)) (door.Kind, door.Side) = (DoorKind.Empty, null);
        // The side stays, without anyone in it: everything that says whose a door or a clue was points at its number.
        r.Sides[index].Seats.Clear();
        r.Seats.RemoveAll(x => x.SeatId == r.Sides[index].ClueGiver);
        if (FoundBy(r) is not null) Finish(r, s, ButlerOutcome.AllFound, null);
        else if (r.Up == index) NextTurn(r, s, now);
    }
}
