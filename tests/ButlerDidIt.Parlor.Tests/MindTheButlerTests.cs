using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Mind the Butler (#166): who knows what's behind the doors, clues, opening doors together, and how it ends.</summary>
public class MindTheButlerTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static string Refused(ParlorState s, ParlorCommand c) => Assert.Throws<GameRuleException>(() => Do(s, c)).Message;

    private static ParlorState Evening(int players, long seed = 7, ContentRating rating = ContentRating.Family, PersonalDeck? deck = null)
    {
        var s = ParlorEngine.NewEvening(seed, rating, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}"), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return s;
    }

    private static ParlorState Dealt(int players, Pace pace = Pace.Normal, long seed = 7) => Do(Evening(players, seed), new StartRound(T0, ParlorGames.MindTheButler.Id, pace));

    /// <summary>Dealt, and whoever was asked to give the clues said yes.</summary>
    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7) => AllSayYes(Dealt(players, pace, seed));

    private static ParlorState AllSayYes(ParlorState s)
    {
        foreach (var side in s.Butler!.Sides.Where(x => !x.Ready)) s = Do(s, new TakeFloorPlan(T0, side.ClueGiver, s.Round));
        return s;
    }

    private static ButlerRound R(ParlorState s) => s.Butler!;
    private static ButlerView View(ParlorState s) => ParlorProjector.Stage(s, T0).Butler!;
    private static ButlerPartView? Part(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Butler;
    private static string Tv(ParlorState s) => GameJson.Serialize(ParlorProjector.Stage(s, T0));
    private static string Phone(ParlorState s, Guid seat) => GameJson.Serialize(ParlorProjector.Player(s, seat, T0));
    private static int Score(ParlorState s, Guid seat) => s.FindPlayer(seat)!.Score;
    private static Guid Speaker(ParlorState s) => R(s).Sides[R(s).Up].ClueGiver;

    /// <summary>A closed door of this kind: the first one, or the one after <paramref name="skip"/> of them.</summary>
    private static int A(ParlorState s, DoorKind kind, int? side = null, int skip = 0) =>
        Enumerable.Range(0, R(s).Doors.Count).Where(i => !R(s).Doors[i].Open && R(s).Doors[i].Kind == kind && (side is null || R(s).Doors[i].Side == side)).ElementAt(skip);

    private static int Theirs(ParlorState s) => A(s, DoorKind.Find, R(s).Up);

    private static ParlorState Clue(ParlorState s, int count = 1, string? text = null, DateTimeOffset? at = null) =>
        Do(s, new GiveDoorClue(at ?? T0, Speaker(s), s.Round, R(s).Turn, text ?? $"clue{(char)('a' + R(s).Turn)}q", count));

    private static ParlorState Point(ParlorState s, Guid seat, int door) => Do(s, new PointAtDoor(T0, seat, s.Round, R(s).Turn, R(s).Opened, door));
    private static ParlorState OpenIt(ParlorState s, Guid seat, int door, DateTimeOffset? at = null) => Do(s, new OpenDoor(at ?? T0, seat, s.Round, R(s).Turn, R(s).Opened, door));

    /// <summary>Everyone who may opens this door together.</summary>
    private static ParlorState Open(ParlorState s, int door)
    {
        var openers = MindTheButler.Openers(R(s));
        foreach (var seat in openers) s = Point(s, seat, door);
        return OpenIt(s, openers[0], door);
    }

    private static ParlorState StopHere(ParlorState s) => Open(s, MindTheButler.Stop);

    // ------------------------------------------------------------------ the board

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(12)]
    public void Two_teams_get_twenty_doors_and_the_one_that_starts_has_one_more_to_find(int players)
    {
        var s = Dealt(players);
        Assert.Equal((false, 2), (View(s).Together, View(s).Sides.Count));
        Assert.Equal([(players + 1) / 2, players / 2], View(s).Sides.Select(x => x.Seats.Count));
        Assert.Equal([7, 6], View(s).Sides.Select(x => x.Left));
        Assert.Equal(20, View(s).Doors.Select(d => d.Word).Distinct().Count());
        Assert.Equal((1, 6), (R(s).Doors.Count(d => d.Kind == DoorKind.Butler), R(s).Doors.Count(d => d.Kind == DoorKind.Empty)));
        Assert.All(View(s).Doors, d => Assert.Contains(d.Word, Decks.MindTheButler.Family));
    }

    [Theory]
    [InlineData(2, 5, 7)]
    [InlineData(3, 4, 8)]
    public void Two_or_three_play_together_each_with_doors_of_their_own(int players, int each, int turns)
    {
        var s = Dealt(players);
        Assert.Equal((true, players, turns, ButlerStage.Clue), (View(s).Together, View(s).Sides.Count, View(s).TurnsLeft!.Value, View(s).Stage));
        Assert.All(View(s).Sides, x => Assert.Equal(each, x.Left));
        foreach (var side in R(s).Sides)
        {
            var plan = Part(s, side.ClueGiver)!.Plan;
            Assert.Equal((each, 1, each + 1), (plan.Count(d => d.Kind == DoorKind.Find), plan.Count(d => d.Kind == DoorKind.Butler), plan.Count));
        }
    }

    [Fact]
    public void Every_round_has_new_words_and_the_same_party_always_deals_the_same()
    {
        var s = Evening(4);
        var words = new List<string>();
        for (var i = 0; i < 15; i++)
        {
            s = AllSayYes(Do(s, new StartRound(T0, ParlorGames.MindTheButler.Id, Pace.NoClock)));
            words.AddRange(R(s).Doors.Select(d => d.Word));
            s = Open(Clue(s), A(s, DoorKind.Butler));
        }
        Assert.Equal(300, words.Distinct().Count());
        Assert.Equal(GameJson.Serialize(Dealt(5)), GameJson.Serialize(Dealt(5)));
        Assert.NotEqual(R(Dealt(5)).Doors.Select(d => d.Word), R(Dealt(5, seed: 8)).Doors.Select(d => d.Word));
    }

    [Fact]
    public void Half_a_board_is_from_the_hosts_deck_and_never_the_same_word_twice()
    {
        // One of ours is in the host's deck too, as its plural. Theirs is the one that stays.
        var ours = Decks.MindTheButler.Family[0];
        var deck = new PersonalDeck { Title = "Mexico", MindTheButler = [ours + "s", .. Enumerable.Range(0, 11).Select(i => $"Resort {(char)('a' + i)}{(char)('a' + i)}")] };
        Assert.Empty(deck.Problems());
        var s = Evening(4, deck: deck);
        var boards = new List<List<string>>();
        for (var i = 0; i < 12; i++)
        {
            s = AllSayYes(Do(s, new StartRound(T0, ParlorGames.MindTheButler.Id, Pace.Normal)));
            boards.Add(R(s).Doors.Select(d => d.Word).ToList());
            s = Open(Clue(s), A(s, DoorKind.Butler));
        }
        Assert.Equal([10, 2, 0], boards.Take(3).Select(b => b.Count(deck.MindTheButler.Contains)));
        Assert.DoesNotContain(ours, boards.SelectMany(b => b));
        Assert.All(boards, b => Assert.Equal(20, b.Distinct().Count()));
    }

    // ------------------------------------------------------------------ who may know what

    /// <summary>The same evening, had these two doors been each other's.</summary>
    private static ParlorState Swapped(ParlorState s, int one, int two)
    {
        var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        var (a, b) = (other.Butler!.Doors[one], other.Butler.Doors[two]);
        (a.Kind, a.Side, b.Kind, b.Side) = (b.Kind, b.Side, a.Kind, a.Side);
        return other;
    }

    /// <summary>
    /// What's behind the doors isn't a text to search the screens for. Instead: had two closed doors been each other's,
    /// would this screen be any different? If not, nobody can read from it which is which.
    /// </summary>
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(11)] // and a latecomer makes a full table
    public void No_screen_depends_on_a_door_it_should_not_know(int players)
    {
        var s = Dealt(players);
        var late = Guid.NewGuid();
        s = Do(s, new AddParlorPlayer(T0, late, "Late", false, false));
        Check(s);
        s = AllSayYes(s);
        for (var i = 0; i < 6; i++)
        {
            Check(s);
            s = Clue(s, count: 2);
            s = Point(s, MindTheButler.Openers(R(s))[0], Theirs(s));
            Check(s);
            s = Open(s, Theirs(s));
            Check(s);
            s = i % 2 == 0 ? StopHere(s) : Open(s, A(s, DoorKind.Empty));
        }

        void Check(ParlorState now)
        {
            var closed = Enumerable.Range(0, 20).Where(i => !R(now).Doors[i].Open).ToList();
            var knows = now.Players.ToDictionary(p => p.SeatId, p => MindTheButler.KnownTo(R(now), p.SeatId).ToHashSet());
            foreach (var one in closed)
                foreach (var two in closed.Where(x => x > one && (R(now).Doors[x].Kind, R(now).Doors[x].Side) != (R(now).Doors[one].Kind, R(now).Doors[one].Side)))
                {
                    var other = Swapped(now, one, two);
                    Assert.Equal(Tv(now), Tv(other));
                    foreach (var (seat, known) in knows)
                        if (!known.Contains(one) && !known.Contains(two)) Assert.Equal(Phone(now, seat), Phone(other, seat));
                }
            // And who knows what is as it should be: in teams everything or nothing, together only your own.
            foreach (var (seat, known) in knows)
            {
                var side = MindTheButler.SideOf(R(now), seat);
                var expected = side is null ? 0 : R(now).Together ? R(now).Doors.Count(d => d.Side == side)
                    : R(now).Sides[side.Value] is { Ready: true } x && x.ClueGiver == seat ? 20 : 0;
                Assert.Equal(expected, known.Count);
                Assert.Equal(expected, Part(now, seat)?.Plan.Count ?? 0);
            }
            Assert.Null(Part(now, late));
        }
    }

    [Fact]
    public void Once_the_round_is_over_every_door_says_what_was_behind_it()
    {
        var s = Started(4);
        s = Open(Clue(s), A(s, DoorKind.Butler));
        Assert.All(View(s).Doors, d => Assert.NotNull(d.Kind));
        Assert.Equal(1, View(s).Doors.Count(d => d.Open));
        Assert.All(s.Players, p => Assert.Null(Part(s, p.SeatId)));
    }

    // ------------------------------------------------------------------ who gives the clues

    [Fact]
    public void Nobody_sees_the_floor_plan_before_saying_yes_and_whoever_says_no_can_guess()
    {
        var s = Dealt(6);
        Assert.Equal((ButlerStage.Choosing, (DateTimeOffset?)null), (View(s).Stage, ParlorEngine.NextDueAt(s)));
        var (first, other) = (R(s).Sides[0].ClueGiver, R(s).Sides[1].ClueGiver);
        Assert.Equal((true, 0), (Part(s, first)!.Asked, Part(s, first)!.Plan.Count));

        // Someone who wasn't asked can't take it, or pass it on.
        var bystander = R(s).Sides[0].Seats[1];
        Assert.Same(s, Do(s, new TakeFloorPlan(T0, bystander, s.Round)));
        Assert.Same(s, Do(s, new PassFloorPlan(T0, bystander, s.Round)));

        s = Do(s, new PassFloorPlan(T0, first, s.Round));
        Assert.Equal((false, 0), (Part(s, first)!.Asked, Part(s, first)!.Plan.Count));
        Assert.Equal(bystander, R(s).Sides[0].ClueGiver);
        Assert.Same(s, Do(s, new PassFloorPlan(T0, first, s.Round))); // a double tap
        // It goes round the whole team, and back.
        s = Do(Do(s, new PassFloorPlan(T0, bystander, s.Round)), new PassFloorPlan(T0, R(s).Sides[0].Seats[2], s.Round));
        Assert.Equal(first, R(s).Sides[0].ClueGiver);

        s = Do(s, new TakeFloorPlan(T0, first, s.Round));
        Assert.Equal((ButlerStage.Choosing, true, false), (View(s).Stage, View(s).Sides[0].Ready, View(s).Sides[1].Ready));
        Assert.Same(s, Do(s, new PassFloorPlan(T0, first, s.Round))); // they've seen it now
        s = Do(s, new TakeFloorPlan(T0, other, s.Round));
        Assert.Equal((ButlerStage.Clue, T0.AddMinutes(2)), (View(s).Stage, View(s).Deadline!.Value));
    }

    [Fact]
    public void Giving_the_clues_gets_round_over_an_evening()
    {
        var s = Evening(4);
        for (var i = 0; i < 8; i++)
        {
            s = AllSayYes(Do(s, new StartRound(T0, ParlorGames.MindTheButler.Id, Pace.Normal)));
            s = Open(Clue(s), A(s, DoorKind.Butler));
        }
        var times = s.Players.Select(p => s.GaveClues.Count(x => x == p.SeatId)).ToList();
        Assert.Equal(16, times.Sum());
        Assert.InRange(times.Max() - times.Min(), 0, 2); // teams are shuffled, so it can't always be exactly fair
    }

    // ------------------------------------------------------------------ clues

    [Fact]
    public void A_clue_is_one_word_that_is_not_on_a_closed_door_and_a_number()
    {
        var s = Started(4);
        ParlorCommand Give(string? text, int count = 1, Guid? by = null) => new GiveDoorClue(T0, by ?? Speaker(s), s.Round, R(s).Turn, text, count);
        var mine = R(s).Doors[Theirs(s)].Word;
        Assert.Equal("Write a word first.", Refused(s, Give(" ")));
        Assert.Equal("Just one word!", Refused(s, Give("two words")));
        Assert.Contains("under 24", Refused(s, Give(new string('x', 25))));
        Assert.Contains("on the board", Refused(s, Give(mine.ToUpperInvariant() + "s")));
        Assert.Contains("how many", Refused(s, Give("fine", 0)));
        Assert.Contains("how many", Refused(s, Give("fine", 8)));
        // Nobody else can give it: not their team, and not the other team's.
        Assert.Contains("your turn", Refused(s, Give("fine", by: MindTheButler.Openers(R(s))[0])));
        Assert.Contains("your turn", Refused(s, Give("fine", by: R(s).Sides[1].ClueGiver)));

        s = Do(s, Give(" fine ", 2));
        Assert.Equal(("fine", 2, 0, 0), (View(s).Clues[0].Text, View(s).Clues[0].Count, View(s).Clues[0].Side, View(s).Clues[0].Found));
        Assert.Same(s, Do(s, new GiveDoorClue(T0, Speaker(s), s.Round, R(s).Turn, "again", 1)));

        // Once a door is open, its word is free to use.
        s = StopHere(Open(s, A(s, DoorKind.Find, 0)));
        s = StopHere(Clue(s));
        var open = R(s).Doors.First(d => d.Open).Word;
        if (!open.Contains(' ')) Assert.Equal(open, View(Clue(s, text: open)).Clues[^1].Text);

        s = Do(s, new HideDoorClue(T0, s.Round, 0, true));
        Assert.Equal((null, true, 2), (View(s).Clues[0].Text, View(s).Clues[0].Hidden, View(s).Clues[0].Count));
        Assert.DoesNotContain("\"fine\"", Tv(s));
        Assert.Equal("fine", View(Do(s, new HideDoorClue(T0, s.Round, 0, false))).Clues[0].Text);
    }

    // ------------------------------------------------------------------ opening doors

    [Theory]
    [InlineData(4, 1)] // 2 + 2: one opens alone
    [InlineData(6, 2)]
    [InlineData(7, 2)] // four in the first team, so three open
    [InlineData(12, 3)]
    public void A_door_opens_once_more_than_half_of_them_point_at_it(int players, int needed)
    {
        var s = Clue(Started(players), count: 2);
        var (openers, door) = (MindTheButler.Openers(R(s)), Theirs(s));
        Assert.Equal(needed, View(s).Needed);
        for (var i = 0; i < needed; i++)
        {
            Assert.Contains("point at it first", Refused(s, new OpenDoor(T0, openers[0], s.Round, 0, 0, door)));
            Assert.False(Part(s, openers[0])!.CanOpen);
            s = Point(s, openers[i], door);
            Assert.Equal(door, View(s).Sides[0].Seats.Single(x => x.SeatId == openers[i]).Pointing);
        }
        Assert.True(Part(s, openers[0])!.CanOpen);
        // Pointing somewhere else takes it back, and someone who points elsewhere doesn't get to open this one.
        Assert.Contains("point at it first", Refused(Point(s, openers[0], A(s, DoorKind.Empty)), new OpenDoor(T0, openers[0], s.Round, 0, 0, door)));

        s = OpenIt(s, openers[0], door);
        Assert.Equal((true, DoorKind.Find, 1, 1), (View(s).Doors[door].Open, View(s).Doors[door].Kind!.Value, View(s).Opened, View(s).Clues[0].Found));
        Assert.All(View(s).Sides[0].Seats, x => Assert.Null(x.Pointing));
    }

    [Fact]
    public void Only_the_team_that_is_up_opens_doors_and_late_taps_do_nothing()
    {
        var s = Clue(Started(6), count: 2);
        var (door, opener) = (Theirs(s), MindTheButler.Openers(R(s))[0]);
        foreach (var seat in new[] { Speaker(s), R(s).Sides[1].ClueGiver, R(s).Sides[1].Seats[2] })
        {
            Assert.Contains("your turn", Refused(s, new PointAtDoor(T0, seat, s.Round, 0, 0, door)));
            Assert.Contains("your turn", Refused(s, new OpenDoor(T0, seat, s.Round, 0, 0, door)));
        }
        Assert.Contains("still closed", Refused(s, new PointAtDoor(T0, opener, s.Round, 0, 0, 20)));
        Assert.Contains("still closed", Refused(s, new PointAtDoor(T0, opener, s.Round, 0, 0, -2)));

        var after = Open(s, door);
        Assert.Contains("still closed", Refused(after, new PointAtDoor(T0, opener, s.Round, 0, 1, door)));
        // A second "open it" from someone who hadn't seen the first isn't about the next door.
        Assert.Same(after, Do(after, new OpenDoor(T0, opener, s.Round, 0, 0, door)));
        Assert.Same(after, Do(after, new PointAtDoor(T0, opener, s.Round, 0, 0, door)));
        // Neither is one for another turn or round.
        Assert.Same(after, Do(after, new PointAtDoor(T0, opener, s.Round, 1, 1, door)));
        Assert.Same(after, Do(after, new PointAtDoor(T0, opener, s.Round + 1, 0, 1, door)));
    }

    [Fact]
    public void They_go_on_for_their_own_doors_up_to_one_more_than_the_clue_said()
    {
        var s = Clue(Started(4), count: 2);
        s = Open(s, Theirs(s));
        s = Open(s, Theirs(s));
        Assert.Equal((0, ButlerStage.Opening), (View(s).Up, View(s).Stage)); // one more, for an earlier clue
        s = Open(s, Theirs(s));
        Assert.Equal((1, ButlerStage.Clue, 1, 4, 3), (View(s).Up, View(s).Stage, View(s).Turn, View(s).Sides[0].Left, View(s).Clues[0].Found));

        // An empty door ends the turn.
        s = Open(Clue(s, count: 3), A(s, DoorKind.Empty));
        Assert.Equal((0, 6), (View(s).Up, View(s).Sides[1].Left));
        // So does one of the other team's, and it counts for them.
        s = Open(Clue(s, count: 3), A(s, DoorKind.Find, 1));
        Assert.Equal((1, 4, 5, 0), (View(s).Up, View(s).Sides[0].Left, View(s).Sides[1].Left, View(s).Clues[^1].Found));
        // And they can stop when they aren't sure, even before the first door.
        s = StopHere(Clue(s, count: 3));
        Assert.Equal((0, 4), (View(s).Up, View(s).Turn));
    }

    // ------------------------------------------------------------------ how it ends

    [Fact]
    public void The_team_that_finds_everything_first_wins()
    {
        var s = Started(4);
        for (var i = 0; i < 7; i++)
        {
            Assert.False(R(s).IsOver);
            if (R(s).Up == 1) s = StopHere(Clue(s));
            if (R(s).Stage == ButlerStage.Clue) s = Clue(s);
            s = Open(s, Theirs(s));
        }
        Assert.Equal((ButlerOutcome.AllFound, 0, true), (View(s).Outcome!.Value, View(s).Winner!.Value, s.BetweenRounds));
        Assert.Equal(7, R(s).Clues.Where(c => c.Side == 0).Sum(c => c.Found)); // the door that won it is its clue's too
        Assert.All(R(s).Sides[0].Seats, x => Assert.Equal(3, Score(s, x)));
        Assert.All(R(s).Sides[1].Seats, x => Assert.Equal(1, Score(s, x)));
        Assert.Equal([3, 3, 1, 1], View(s).Sides.SelectMany(x => x.Seats).Select(x => x.Points!.Value));
    }

    [Fact]
    public void Opening_the_other_teams_last_door_wins_it_for_them()
    {
        var s = Started(4);
        while (View(s).Sides[1].Left > 1)
        {
            s = StopHere(Clue(s)); // the first team, each time
            s = StopHere(Open(Clue(s), Theirs(s)));
        }
        s = Open(Clue(s), A(s, DoorKind.Find, 1));
        Assert.Equal((ButlerOutcome.AllFound, 1), (View(s).Outcome!.Value, View(s).Winner!.Value));
        Assert.Equal([1, 1, 3, 3], View(s).Sides.SelectMany(x => x.Seats).Select(x => x.Points!.Value));
    }

    [Fact]
    public void Opening_the_butlers_door_loses_on_the_spot()
    {
        var s = Started(5);
        s = Open(Clue(s), A(s, DoorKind.Butler));
        Assert.Equal((ButlerOutcome.Caught, 1), (View(s).Outcome!.Value, View(s).Winner!.Value));
        Assert.All(R(s).Sides[0].Seats, x => Assert.Equal(0, Score(s, x)));
        Assert.All(R(s).Sides[1].Seats, x => Assert.Equal(3, Score(s, x)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void Playing_together_everyone_gives_clues_in_turn_and_wins_or_loses_together(int players)
    {
        var s = Dealt(players);
        // Your own doors are for the others to find.
        var up = Speaker(s);
        s = Clue(s, count: 2);
        Assert.DoesNotContain(up, MindTheButler.Openers(R(s)));
        Assert.Equal(players - 1, View(s).Needed); // one opens alone, and two have to agree
        var opener = MindTheButler.Openers(R(s))[0];
        var own = Part(s, opener)!.Plan;
        Assert.All(own, d => Assert.Contains("You know what's behind", Refused(s, new PointAtDoor(T0, opener, s.Round, 0, 0, d.Door))));

        var speakers = new List<Guid>();
        while (!R(s).IsOver)
        {
            if (R(s).Stage == ButlerStage.Clue)
            {
                speakers.Add(Speaker(s));
                s = Clue(s, count: Math.Min(2, View(s).Sides[R(s).Up].Left));
            }
            s = Open(s, Theirs(s));
        }
        Assert.Equal((ButlerOutcome.AllFound, (int?)null), (View(s).Outcome!.Value, View(s).Winner));
        Assert.All(s.Players, p => Assert.Equal(3, p.Score));
        Assert.Equal(players, speakers.Append(up).Distinct().Count());
        // Whoever has everything found gives no more clues.
        Assert.Equal(2, View(s).Clues.GroupBy(c => c.Side).Max(g => g.Count()));
    }

    [Fact]
    public void Playing_together_the_clues_run_out()
    {
        ParlorState Play(int find)
        {
            var s = Dealt(2);
            for (var turn = 0; turn < 7; turn++)
            {
                Assert.Equal(7 - turn, View(s).TurnsLeft);
                s = Clue(s);
                if (turn < find) s = Open(s, Theirs(s));
                s = StopHere(s);
            }
            return s;
        }
        var five = Play(5);
        Assert.Equal((ButlerOutcome.OutOfClues, (int?)null), (View(five).Outcome!.Value, View(five).TurnsLeft));
        Assert.All(five.Players, p => Assert.Equal(1, p.Score)); // half of the ten
        Assert.All(Play(4).Players, p => Assert.Equal(0, p.Score));

        // Either of the two butlers ends it, and nobody gets anything.
        var s = Dealt(2);
        s = Open(Clue(s), A(s, DoorKind.Butler, R(s).Up));
        Assert.Equal(ButlerOutcome.Caught, View(s).Outcome);
        Assert.All(s.Players, p => Assert.Equal(0, p.Score));
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    [Fact]
    public void When_the_time_runs_out_the_turn_passes()
    {
        var s = Started(4);
        // A phone that sends a half-written clue as the time runs out is in time; an empty one isn't told off.
        var late = T0.AddMinutes(2).AddSeconds(2);
        Assert.Equal(ButlerStage.Opening, View(Clue(s, text: "almost", at: late)).Stage);
        Assert.Equal(ButlerStage.Clue, View(Do(s, new GiveDoorClue(late, Speaker(s), s.Round, 0, "", 1))).Stage);
        Assert.Equal(T0.AddMinutes(2).AddSeconds(4), ParlorEngine.NextDueAt(s));
        s = Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
        Assert.Equal((1, 1, 0), (View(s).Up, View(s).Turn, View(s).Clues.Count));

        // While doors are opened there's nothing to hand in, so the turn just ends.
        s = Clue(s, count: 2, at: T0);
        var (door, opener) = (Theirs(s), MindTheButler.Openers(R(s))[0]);
        s = Point(s, opener, door);
        Assert.Same(s, OpenIt(s, opener, door, T0.AddMinutes(2).AddSeconds(1)));
        s = Do(s, new ParlorTick(T0.AddMinutes(2).AddSeconds(1)));
        Assert.Equal((0, 2, ButlerStage.Clue), (View(s).Up, View(s).Turn, View(s).Stage));

        // The host can end a turn that goes nowhere, also without a clock.
        var slow = Clue(Started(4, Pace.NoClock));
        Assert.Null(ParlorEngine.NextDueAt(slow));
        slow = Do(slow, new CallTime(T0));
        slow = Do(slow, new ParlorTick(ParlorEngine.NextDueAt(slow)!.Value));
        Assert.Equal((1, ButlerStage.Clue), (View(slow).Up, View(slow).Stage));
    }

    [Fact]
    public void When_someone_leaves_their_team_carries_on_with_who_is_left()
    {
        var s = Clue(Started(8), count: 2);
        var (giver, openers, door) = (Speaker(s), MindTheButler.Openers(R(s)), Theirs(s));
        // Someone who's guessing: two of the two that are left have to agree.
        s = Point(Point(s, openers[0], door), openers[1], door);
        s = Do(s, new RemoveParlorPlayer(T0, openers[0]));
        Assert.Equal((2, 2, false), (View(s).Needed, MindTheButler.Openers(R(s)).Count, Part(s, openers[1])!.CanOpen));

        // Who gives the clues: the next one has the floor plan now, and can't guess any more.
        s = Do(s, new RemoveParlorPlayer(T0, giver));
        var next = Speaker(s);
        Assert.Contains(next, openers);
        Assert.Equal((ButlerRole.Hints, 20, ButlerStage.Opening), (Part(s, next)!.Role, Part(s, next)!.Plan.Count, View(s).Stage));
        Assert.DoesNotContain(next, R(s).Pointing.Keys);

        // Two are needed: one to give a clue, and one to hear it.
        s = Do(s, new RemoveParlorPlayer(T0, next));
        Assert.Equal((ButlerOutcome.CalledOff, true), (View(s).Outcome!.Value, s.BetweenRounds));
        Assert.All(s.Players, p => Assert.Equal(0, p.Score));
    }

    [Fact]
    public void Someone_who_was_asked_and_leaves_is_replaced_by_someone_who_is_asked()
    {
        var s = Dealt(6);
        var giver = R(s).Sides[1].ClueGiver;
        s = Do(s, new RemoveParlorPlayer(T0, giver));
        var next = R(s).Sides[1].ClueGiver;
        Assert.NotEqual(giver, next);
        Assert.Equal((true, 0, ButlerStage.Choosing), (Part(s, next)!.Asked, Part(s, next)!.Plan.Count, View(s).Stage));
    }

    [Fact]
    public void Playing_together_the_doors_of_someone_who_leaves_are_just_doors()
    {
        var s = Dealt(3);
        var gone = Speaker(s);
        s = Open(Clue(s), Theirs(s)); // one of theirs is found, and stays found
        s = Do(s, new RemoveParlorPlayer(T0, gone));
        Assert.Equal((0, 2), (View(s).Sides[0].Left, R(s).Doors.Count(d => d.Kind == DoorKind.Butler)));
        Assert.Equal((1, ButlerStage.Clue, 1, 7), (View(s).Up, View(s).Stage, View(s).Needed, View(s).TurnsLeft!.Value));
        while (!R(s).IsOver) s = Open(R(s).Stage == ButlerStage.Clue ? Clue(s) : s, Theirs(s));
        Assert.Equal((ButlerOutcome.AllFound, 2), (View(s).Outcome!.Value, s.Players.Count(p => p.Score == 3)));

        s = Dealt(3);
        s = Do(Do(s, new RemoveParlorPlayer(T0, s.Players[0].SeatId)), new RemoveParlorPlayer(T0, s.Players[1].SeatId));
        Assert.Equal(ButlerOutcome.CalledOff, View(s).Outcome);
    }

    // ------------------------------------------------------------------ the deck

    [Fact]
    public void Grown_ups_get_both_lists_and_a_broken_deck_is_refused()
    {
        Assert.Empty(Decks.MindTheButler.Problems());
        Assert.Equal(Decks.MindTheButler.Family.Concat(Decks.MindTheButler.Mature), Decks.MindTheButler.For(ContentRating.Mature));
        Assert.Empty(Decks.MindTheButler.For(ContentRating.Family).Intersect(Decks.MindTheButler.Mature));

        var problems = string.Join("\n", new WordDeck { Family = ["Beer", "Star", " Wave", new string('x', 17)], Mature = ["Stars"] }.Problems());
        foreach (var expected in new[] { "at least 300 words, and has 4", "“Star” and “Stars” in the deck are the same word", "no spaces around it", "isn't right for a Family party", "1–16 characters" })
            Assert.Contains(expected, problems);
    }
}
