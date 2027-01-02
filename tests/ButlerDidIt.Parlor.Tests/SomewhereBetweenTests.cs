using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Somewhere Between (#180): clues for a hidden point, markers nobody else sees, and what being close is worth.</summary>
public class SomewhereBetweenTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, ContentRating rating = ContentRating.Family, PersonalDeck? deck = null)
    {
        var s = ParlorEngine.NewEvening(seed, rating, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.SomewhereBetween.Id, pace));
    }

    private static BetweenView View(ParlorState s) => ParlorProjector.Stage(s, T0).Between!;
    private static BetweenPartView? Part(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Between;
    private static ParlorState Write(ParlorState s, Guid seat, int turn, string? text) => Do(s, new DescribePoint(T0, seat, s.Round, turn, text));
    private static ParlorState Place(ParlorState s, Guid seat, int at) => Do(s, new PlaceMarker(T0, seat, s.Round, s.Between!.Index, at));
    private static ParlorState Next(ParlorState s) => Do(s, new GoOn(T0, null, s.Round, s.Between!.Index));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    private static BetweenTurn Turn(ParlorState s) => s.Between!.Now!;
    private static List<Guid> Seekers(ParlorState s) => s.Between!.Seats.Select(x => x.SeatId).Where(x => x != Turn(s).SeatId).ToList();

    /// <summary>A clue for every line, except for who's left out.</summary>
    private static ParlorState AllWritten(ParlorState s, params Guid[] except)
    {
        foreach (var seat in s.Between!.Seats.Select(x => x.SeatId))
            foreach (var turn in SomewhereBetween.ToWrite(s.Between!, seat).ToList()) s = Write(s, seat, turn, except.Contains(seat) ? " " : "Zebra");
        return s;
    }

    /// <summary>A place this far from the point, on whichever side there's room.</summary>
    private static int Off(ParlorState s, int by) => Turn(s).Point + by <= 100 ? Turn(s).Point + by : Turn(s).Point - by;

    // ------------------------------------------------------------------ writing

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(4, 2)]
    [InlineData(5, 1)]
    [InlineData(12, 1)]
    public void Everyone_gets_as_many_lines_as_anybody_else(int players, int each)
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var r = Started(players, seed: seed).Between!;
            Assert.Equal(players * each, r.Turns.Select(t => t.Scale).Distinct().Count());
            Assert.All(r.Seats, x => Assert.Equal(each, r.Turns.Count(t => t.SeatId == x.SeatId)));
            Assert.All(r.Turns, t => Assert.InRange(t.Point, 4, 96));
            Assert.All(r.Turns.Zip(r.Turns.Skip(1)), pair => Assert.NotEqual(pair.First.SeatId, pair.Second.SeatId)); // never twice in a row
        }
    }

    [Fact]
    public void The_points_are_all_over_the_line()
    {
        var points = Enumerable.Range(1, 100).SelectMany(seed => Started(6, seed: seed).Between!.Turns.Select(t => t.Point)).ToList();
        for (var tenth = 1; tenth < 9; tenth++) Assert.InRange(points.Count(p => p / 10 == tenth), 35, 100);
    }

    [Fact]
    public void The_first_clue_is_shown_once_everyone_has_written()
    {
        var s = Started(3);
        Assert.Equal((BetweenStage.Writing, -1, 6, T0.AddSeconds(110)), (View(s).Stage, View(s).Number, View(s).Count, View(s).Deadline));
        var part = Part(s, Seat(0))!;
        Assert.Equal((2, 2, null, false), (part.ToWrite.Count, part.Lines, part.Point, part.CanPlace));
        var (one, two) = (part.ToWrite[0], part.ToWrite[1]);
        Assert.Equal((s.Between!.Turns[one.Turn].Scale.Left, s.Between.Turns[one.Turn].Point), (one.Left, one.Point));

        s = Write(s, Seat(0), one.Turn, "  A cup of tea ");
        Assert.Equal("A cup of tea", s.Between!.Turns[one.Turn].Clue);
        Assert.Same(s, Write(s, Seat(0), one.Turn, "Two cups")); // handed in is handed in
        Assert.Same(s, Write(s, Seat(0), Part(s, Seat(1))!.ToWrite[0].Turn, "A cup of tea")); // nor is it theirs to write
        Assert.False(View(s).Seats[0].Done);
        s = Write(s, Seat(0), two.Turn, null);
        Assert.True(View(s).Seats[0].Done);
        s = AllWritten(s);
        Assert.Equal((BetweenStage.Placing, T0.AddSeconds(30)), (View(s).Stage, View(s).Deadline));
        Assert.Null(View(s).Turn!.Point);

        // The one without a clue isn't played.
        var seen = new List<int>();
        while (!s.BetweenRounds)
        {
            seen.Add(s.Between!.Index);
            s = TimeUp(TimeUp(s));
        }
        Assert.Equal(Enumerable.Range(0, 6).Where(i => i != two.Turn), seen);
    }

    [Fact]
    public void A_clue_is_words_of_their_own_and_no_number()
    {
        var s = Started(5);
        var mine = Part(s, Seat(0))!.ToWrite[0].Turn;
        s.Between!.Turns[mine].Scale = new("A bad gift", "A great gift");
        string Refused(string text) => Assert.Throws<GameRuleException>(() => Write(s, Seat(0), mine, text)).Message;
        Assert.Contains("No numbers", Refused("7 socks"));
        Assert.Contains("No numbers", Refused("Nearly 100%"));
        Assert.Contains("“great”", Refused("A really great book"));
        Assert.Contains("“Bad”", Refused("Bad!"));
        Assert.Contains("under 40", Refused(new string('a', 41)));
        // "Gift" is on both ends, so it gives nothing away.
        Assert.Equal("A gift from a cat", Write(s, Seat(0), mine, "A gift from a cat").Between!.Turns[mine].Clue);
    }

    [Fact]
    public void Words_on_the_line_are_found_however_they_are_written()
    {
        Assert.Equal("hot", new Scale("Cold", "Hot").WordIn("very, very hot"));
        Assert.Equal("Snacks", new Scale("A snack", "A feast").WordIn("Snacks?"));
        Assert.Null(new Scale("Cold", "Hot").WordIn("A hotel")); // not inside other words
        Assert.Null(new Scale("Not a sport", "A sport").WordIn("A sport for grandparents"));
        Assert.Equal("not", new Scale("Not a sport", "A sport").WordIn("Chess is not"));
    }

    [Fact]
    public void No_clue_is_sent_back_over_a_word_that_gives_nothing_away()
    {
        Assert.Null(new Scale("The worst chore", "Not a bad chore").WordIn("The moon at noon"));
        Assert.Equal("worst", new Scale("The worst chore", "Not a bad chore").WordIn("The worst thing"));
        foreach (var scale in Decks.SomewhereBetween.For(ContentRating.Mature).Select(Scale.Read))
        {
            Assert.Null(scale.WordIn("It's the one for you, with all that and a bit too much on the way"));
            // What makes the two ends opposites still counts, for every line there is.
            Assert.NotNull(scale.WordIn(scale.ToString()));
        }
    }

    // ------------------------------------------------------------------ placing

    [Fact]
    public void The_closer_the_more_and_the_clue_is_worth_what_the_others_got()
    {
        foreach (var (away, marks) in new[] { (0, 4), (5, 4), (6, 3), (12, 3), (13, 2), (20, 2), (21, 1), (30, 1), (31, 0), (90, 0) })
            Assert.Equal((marks, marks), (SomewhereBetween.MarksFor(5, 5 + away), SomewhereBetween.MarksFor(95, 95 - away)));

        var s = AllWritten(Started(4));
        var (giver, seekers) = (Turn(s).SeatId, Seekers(s));
        Assert.Equal((Turn(s).Point, false, null), (Part(s, giver)!.Point, Part(s, giver)!.CanPlace, Part(s, giver)!.Marker));
        Assert.Same(s, Place(s, giver, 50)); // it's their own
        Assert.Throws<GameRuleException>(() => Place(s, seekers[0], 101));
        Assert.Throws<GameRuleException>(() => Place(s, seekers[0], -1));
        var (right, near, lost) = (Turn(s).Point, Off(s, 10), Turn(s).Point > 50 ? 0 : 100);
        s = Place(s, seekers[0], right);
        Assert.Equal((right, false), (Part(s, seekers[0])!.Marker, Part(s, seekers[0])!.CanPlace));
        Assert.Same(s, Place(s, seekers[0], 1)); // it stays where it is
        Assert.Equal(1, View(s).Seats.Count(x => x.Done));
        s = Place(Place(s, seekers[1], near), seekers[2], lost);

        // 4, 3 and 0 (or nearly): that's 2 and a bit for the clue.
        Assert.Equal((BetweenStage.Shown, T0.AddSeconds(10), right, 2), (View(s).Stage, View(s).Deadline, View(s).Turn!.Point, View(s).Turn!.ForClue));
        Assert.Equal([(seekers[0], 4), (seekers[1], 3), (seekers[2], 0)], View(s).Turn!.Markers.Select(m => (m.SeatId, m.Marks)).OrderByDescending(m => m.Item2));
        Assert.Equal(2, View(s).Seats.First(x => x.SeatId == giver).Marks);

        s = TimeUp(s);
        Assert.Equal((BetweenStage.Placing, 1, 0), (View(s).Stage, View(s).Number, View(s).Turn!.Markers.Count));
        Assert.Same(s, Do(s, new PlaceMarker(T0, seekers[0], 1, 0, 50))); // a tap from the turn before
    }

    [Fact]
    public void Somebody_who_puts_nothing_down_says_nothing_about_the_clue()
    {
        var s = AllWritten(Started(4));
        s = TimeUp(Place(s, Seekers(s)[0], Turn(s).Point));
        Assert.Equal((4, 1), (View(s).Turn!.ForClue, View(s).Turn!.Markers.Count));
        s = TimeUp(TimeUp(s)); // and when nobody does
        Assert.Equal((0, 0), (View(s).Turn!.ForClue, View(s).Turn!.Markers.Count));
    }

    [Fact]
    public void The_most_marks_take_the_points_and_the_best_clues_are_kept()
    {
        var s = AllWritten(Started(5));
        // Player 1 is always right on it, Player 2 always near, and the others are nowhere.
        while (!s.BetweenRounds)
        {
            foreach (var seat in Seekers(s)) s = Place(s, seat, seat == Seat(0) ? Turn(s).Point : seat == Seat(1) ? Off(s, 15) : Turn(s).Point > 50 ? 0 : 100);
            s = Next(s);
        }
        var marks = View(s).Seats.Select(x => x.Marks).ToList();
        Assert.Equal((16 + 1, 8 + 1), (marks[0], marks[1])); // and a mark each for their own clues: two of four is a half
        Assert.Equal((3, 2), (s.Players[0].Score, s.Players[1].Score));
        Assert.Equal(s.Players.Select(p => p.Score), View(s).Seats.Select(x => x.Points!.Value));
        Assert.Null(View(s).Best);
        var note = Assert.Single(s.Notes);
        Assert.Contains(note.Moments, m => m.Text == "Player 1 put the marker right on it, 4 times.");
        Assert.All(s.Keepsakes, k => Assert.Equal("Zebra", k.Text));
        // What guests write is only ever a keepsake, and never what the butler hears about.
        Assert.DoesNotContain(note.Moments, m => m.Text.Contains("Zebra"));
    }

    [Fact]
    public void A_clue_that_everybody_understood_is_a_moment()
    {
        var s = AllWritten(Started(5));
        var giver = s.Players.First(p => p.SeatId == Turn(s).SeatId).Name;
        foreach (var seat in Seekers(s)) s = Place(s, seat, Off(s, 7));
        while (!s.BetweenRounds) s = TimeUp(s);
        Assert.Contains(s.Notes.Single().Moments, m => m.Text == $"Everybody understood {giver}’s clue.");
        Assert.Equal((giver, "3 of 4 marks"), (Assert.Single(s.Keepsakes).By, s.Keepsakes[0].Foot));
    }

    [Theory]
    [InlineData(0, 24, 3)]
    [InlineData(10, 18, 3)]
    [InlineData(15, 12, 2)]
    [InlineData(25, 6, 1)]
    [InlineData(35, 0, 0)]
    public void Two_play_together(int away, int marks, int points)
    {
        var s = AllWritten(Started(2));
        while (!s.BetweenRounds) s = Next(Place(s, Seekers(s).Single(), Off(s, away)));
        Assert.Equal(24, View(s).Best);
        Assert.Equal([marks, marks], View(s).Seats.Select(x => x.Marks));
        Assert.Equal([points, points], s.Players.Select(p => p.Score));
        Assert.Contains(s.Notes.Single().Moments, m => m.Text == $"Player 1 and Player 2 found {marks} of 24 marks together.");
    }

    [Fact]
    public void The_host_can_hide_a_clue_and_it_stays_out_of_the_recap()
    {
        var s = AllWritten(Started(4));
        var hidden = Do(s, new HidePointClue(T0, 1, 0, true));
        Assert.Equal((null, true), (View(hidden).Turn!.Clue, View(hidden).Turn!.Hidden));
        Assert.All(s.Players, p => Assert.DoesNotContain("Zebra", GameJson.Serialize(ParlorProjector.Player(hidden, p.SeatId, T0))));
        Assert.Equal("Zebra", View(Do(hidden, new HidePointClue(T0, 1, 0, false))).Turn!.Clue);
        Assert.Same(s, Do(s, new HidePointClue(T0, 1, 1, true))); // about a clue that isn't there yet
        foreach (var seat in Seekers(s)) { s = Place(s, seat, Turn(s).Point); hidden = Place(hidden, seat, Turn(hidden).Point); }
        while (!s.BetweenRounds) (s, hidden) = (TimeUp(s), TimeUp(hidden));
        Assert.Equal((1, 0), (s.Keepsakes.Count, hidden.Keepsakes.Count));
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    [Fact]
    public void Without_a_clock_anyone_in_the_round_can_go_on()
    {
        var s = AllWritten(Started(3, Pace.NoClock));
        Assert.Null(ParlorEngine.NextDueAt(s));
        foreach (var seat in Seekers(s)) { Assert.False(Part(s, seat)!.CanGoOn); s = Place(s, seat, 50); }
        Assert.True(Part(s, Seat(0))!.CanGoOn);
        s = Do(s, new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Null(Part(s, Seat(9)));
        Assert.Throws<GameRuleException>(() => Do(s, new GoOn(T0, Seat(9), 1, 0)));
        var next = Do(s, new GoOn(T0, Seat(0), 1, 0));
        Assert.Equal(1, View(next).Number);
        Assert.Same(next, Do(next, new GoOn(T0, Seat(1), 1, 0))); // both tapped at once
    }

    [Fact]
    public void Nobody_writing_anything_is_the_end_of_it()
    {
        var s = TimeUp(Started(3, Pace.Quick));
        Assert.Equal((BetweenStage.Scores, false, 0), (View(s).Stage, View(s).CutShort, s.Players.Sum(p => p.Score)));
        Assert.Empty(s.Notes.Single().Moments);
        Assert.Equal(0, TimeUp(Started(2)).Players.Sum(p => p.Score));
    }

    [Fact]
    public void Somebody_who_leaves_holds_nobody_up()
    {
        // While writing: the others were done, and their clues go with them.
        var s = Started(5);
        var leaver = s.Between!.Turns[0].SeatId;
        foreach (var turn in Enumerable.Range(1, 4)) s = Write(s, s.Between!.Turns[turn].SeatId, turn, "Zebra");
        s = Do(s, new RemoveParlorPlayer(T0, leaver));
        Assert.Equal((BetweenStage.Placing, 1), (View(s).Stage, View(s).Number));

        // While placing: the last marker we were waiting for.
        s = AllWritten(Started(4));
        var seekers = Seekers(s);
        s = Place(Place(s, seekers[0], 50), seekers[1], 50);
        s = Do(s, new RemoveParlorPlayer(T0, seekers[2]));
        Assert.Equal((BetweenStage.Shown, 2), (View(s).Stage, View(s).Turn!.Markers.Count));
        Assert.DoesNotContain(s.Between!.Turns.Skip(1), t => t.SeatId == seekers[2] && t.Clue is not null);

        // Whoever gave the clue: the others are thinking about it, so it stays.
        s = AllWritten(Started(4));
        s = Do(s, new RemoveParlorPlayer(T0, Turn(s).SeatId));
        Assert.Equal((BetweenStage.Placing, "Someone who left", "Zebra"), (View(s).Stage, View(s).Turn!.Name, View(s).Turn!.Clue));
        foreach (var seat in Seekers(s)) s = Place(s, seat, Turn(s).Point);
        Assert.Equal(BetweenStage.Shown, View(s).Stage);
        while (!s.BetweenRounds) s = TimeUp(s);
        Assert.Empty(s.Keepsakes);

        // Alone there's nobody to look for it.
        s = Do(AllWritten(Started(2)), new RemoveParlorPlayer(T0, Seat(1)));
        Assert.Equal((BetweenStage.Scores, true), (View(s).Stage, View(s).CutShort));
        Assert.DoesNotContain(s.Notes.Single().Moments, m => m.Icon == "🤝");
    }

    // ------------------------------------------------------------------ where it is

    [Fact]
    public void Nobody_but_who_gave_the_clue_can_tell_where_the_point_is()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = AllWritten(Started(4, seed: seed));
            s = Place(s, Seekers(s)[0], 40);
            // Were it somewhere else, and the marker too: would any other screen be different?
            var moved = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
            foreach (var turn in moved.Between!.Turns) turn.Point = 100 - turn.Point;
            moved.Between.Now!.Markers[Seekers(s)[0]] = 90;
            Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(s, T0)), GameJson.Serialize(ParlorProjector.Stage(moved, T0)));
            foreach (var seat in Seekers(s).Skip(1))
                Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, seat, T0)), GameJson.Serialize(ParlorProjector.Player(moved, seat, T0)));
            // Whoever gave the clue knows the point, and still not where the others are looking.
            moved.Between.Now.Point = Turn(s).Point;
            Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, Turn(s).SeatId, T0)), GameJson.Serialize(ParlorProjector.Player(moved, Turn(s).SeatId, T0)));
        }
    }

    [Fact]
    public void While_they_write_nobody_sees_anyone_elses_line_or_clue()
    {
        var s = Started(5);
        var (seat, turn) = (s.Between!.Turns[2].SeatId, 2);
        s = Write(s, seat, turn, "Zebra");
        var stage = GameJson.Serialize(ParlorProjector.Stage(s, T0));
        Assert.DoesNotContain("Zebra", stage);
        Assert.Null(View(s).Turn);
        foreach (var x in s.Between!.Seats.Where(x => x.SeatId != seat))
        {
            Assert.DoesNotContain("Zebra", GameJson.Serialize(ParlorProjector.Player(s, x.SeatId, T0)));
            Assert.Equal(s.Between.Turns.Where(t => t.SeatId == x.SeatId).Select(t => t.Scale.Left), Part(s, x.SeatId)!.ToWrite.Select(l => l.Left));
        }
    }

    // ------------------------------------------------------------------ the lines

    [Fact]
    public void The_hosts_own_lines_are_dealt_first()
    {
        var own = new PersonalDeck { Title = "Ours", SomewhereBetween = ["Dad would hate it / Dad would love it", "Useless in a tent / Vital in a tent"] };
        Assert.Empty(own.Problems());
        var s = Started(5, deck: own);
        Assert.Superset(new HashSet<string> { "Dad would hate it", "Useless in a tent" }, s.Between!.Turns.Select(t => t.Scale.Left).ToHashSet());
        for (var seed = 1; seed <= 20; seed++)
            Assert.Empty(Started(12, seed: seed).Between!.Turns.Select(t => t.Scale.ToString()).Intersect(Decks.SomewhereBetween.Mature));
    }

    [Theory]
    [InlineData("Cold")]
    [InlineData("Cold/Hot")]
    [InlineData("Cold / Warm / Hot")]
    [InlineData("Cold / ")]
    [InlineData("A dog / The dogs")]
    [InlineData("Cold / So hot that you can't believe it")]
    public void A_line_needs_two_different_ends(string line)
    {
        Assert.Null(Scale.TryRead(line));
        Assert.Contains(new PersonalDeck { Title = "Ours", SomewhereBetween = [line] }.Problems(), p => p.Contains("two opposites") || p.Contains("1–51"));
        Assert.Equal(["Cold / Hot"], new PersonalDeck { SomewhereBetween = [line, " cold  / Hot. ", "Cold / Hot"] }.Tidied().SomewhereBetween.Select(l => char.ToUpperInvariant(l[0]) + l[1..]));
    }
}
