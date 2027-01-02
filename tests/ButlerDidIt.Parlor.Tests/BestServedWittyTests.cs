using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Best Served Witty (#177): who gets which prompt, who may vote, and answers without a name until they're counted.</summary>
public class BestServedWittyTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, ContentRating rating = ContentRating.Family, PersonalDeck? deck = null)
    {
        var s = ParlorEngine.NewEvening(seed, rating, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.BestServedWitty.Id, pace));
    }

    private static WitView View(ParlorState s) => ParlorProjector.Stage(s, T0).Wit!;
    private static WitPartView? Part(ParlorState s, int player) => ParlorProjector.Player(s, Seat(player), T0).Wit;
    private static ParlorState Write(ParlorState s, Guid seat, int course, string? text) => Do(s, new ServeWit(T0, seat, s.Round, course, text));
    private static ParlorState Vote(ParlorState s, Guid seat, int answer) => Do(s, new LaughAt(T0, seat, s.Round, s.Wit!.Index, answer));
    private static ParlorState Next(ParlorState s) => Do(s, new GoOn(T0, null, s.Round, s.Wit!.Index));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));

    /// <summary>Everyone writes something for all of theirs, except for who's left out.</summary>
    private static ParlorState AllWritten(ParlorState s, params Guid[] except)
    {
        foreach (var seat in s.Wit!.Seats.Select(x => x.SeatId))
            foreach (var course in BestServedWitty.ToWrite(s.Wit!, seat).ToList())
                s = Write(s, seat, course, except.Contains(seat) ? "" : $"Answer {Array.IndexOf(s.Players.Select(p => p.SeatId).ToArray(), seat) + 1} to {course}");
        return s;
    }

    // ------------------------------------------------------------------ writing

    [Theory]
    [InlineData(3, 3)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(12, 2)]
    public void Everyone_gets_as_many_prompts_as_anybody_else(int players, int each)
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var r = Started(players, seed: seed).Wit!;
            Assert.Equal(players, r.Courses.Select(c => c.Prompt).Distinct().Count());
            Assert.All(r.Courses, c => Assert.Equal(each, c.Answers.Select(a => a.SeatId).Distinct().Count()));
            Assert.All(r.Seats, x => Assert.Equal(each, BestServedWitty.ToWrite(r, x.SeatId).Count()));
            // Nobody meets the same person twice, except with three, where everyone answers everything.
            if (each == 2) Assert.Equal(players, r.Courses.Select(c => string.Join(',', c.Answers.Select(a => a.SeatId).Order())).Distinct().Count());
        }
    }

    [Fact]
    public void The_first_course_is_served_once_everyone_has_written()
    {
        var s = Started(4);
        Assert.Equal((WitStage.Writing, -1, 4, T0.AddSeconds(90)), (View(s).Stage, View(s).Number, View(s).Count, View(s).Deadline));
        Assert.Equal((2, 2, null, false), (Part(s, 0)!.ToWrite.Count, Part(s, 0)!.Prompts, Part(s, 0)!.Mine, Part(s, 0)!.CanVote));
        var (one, two) = (Part(s, 0)!.ToWrite[0], Part(s, 0)!.ToWrite[1]);
        Assert.Equal(s.Wit!.Courses[one.Course].Prompt, one.Prompt);

        s = Write(s, Seat(0), one.Course, "  A goat  ");
        Assert.Equal(two, Assert.Single(Part(s, 0)!.ToWrite));
        Assert.Same(s, Write(s, Seat(0), one.Course, "Two goats")); // handed in is handed in
        var notMine = Enumerable.Range(0, 4).First(i => i != one.Course && i != two.Course);
        Assert.Same(s, Write(s, Seat(0), notMine, "A goat")); // nor is there an answer to somebody else's
        Assert.Throws<GameRuleException>(() => Write(s, Seat(0), two.Course, new string('a', BestServedWitty.MaxAnswer + 1)));
        Assert.All(View(s).Seats, x => Assert.False(x.Done));
        s = Write(s, Seat(0), two.Course, null); // nothing came to mind
        Assert.True(View(s).Seats[0].Done);

        s = AllWritten(s);
        Assert.Equal((WitStage.Voting, 0), (View(s).Stage, View(s).Number));
        Assert.All(View(s).Seats, x => Assert.False(x.Done));
    }

    [Fact]
    public void When_the_writing_time_is_up_it_goes_on_with_what_there_is()
    {
        var s = Started(5, Pace.Quick);
        Assert.Equal(T0.AddSeconds(60), View(s).Deadline);
        Assert.Equal(T0.AddSeconds(60) + ParlorEngine.Grace, ParlorEngine.NextDueAt(s));
        var mine = Part(s, 2)!.ToWrite[0].Course;
        s = TimeUp(Write(s, Seat(2), mine, "The only answer"));
        // The others' prompts have no answers, so they're not served at all. This one has a single one, which gets the laughs.
        Assert.Equal((WitStage.Counted, mine, true), (View(s).Stage, View(s).Number, View(s).Uncontested));
        Assert.Equal([0, 3], View(s).Answers.Select(a => a.Laughs!.Value).Order());
        var blank = Assert.Single(View(s).Answers, a => a.Blank);
        Assert.Equal((null, false), (blank.Text, blank.Hidden));
        Assert.NotNull(blank.By);
        s = TimeUp(s);
        Assert.Equal(WitStage.Scores, View(s).Stage);
        Assert.Equal([0, 0, 3, 0, 0], s.Players.Select(p => p.Score));
        Assert.DoesNotContain(s.Notes.Single().Moments, m => m.Icon == "👏"); // nobody voted for it

        // And nothing at all from anybody is the end of it.
        Assert.Equal(WitStage.Scores, View(TimeUp(Started(3))).Stage);
    }

    // ------------------------------------------------------------------ voting

    [Fact]
    public void Everyone_else_votes_and_every_vote_is_a_laugh()
    {
        var s = AllWritten(Started(5));
        var course = s.Wit!.Now!;
        var writers = course.Answers.Select(a => a.SeatId).ToList();
        var voters = s.Players.Select(p => p.SeatId).Except(writers).ToList();
        Assert.Equal((0, 3), (View(s).VotesIn, View(s).Voters));
        Assert.Same(s, Vote(s, writers[0], 1)); // the two who wrote don't vote
        s = Vote(s, voters[0], 1);
        Assert.Same(s, Vote(s, voters[0], 0)); // once
        Assert.Throws<GameRuleException>(() => Vote(s, voters[1], 2));
        Assert.Equal((1, 1), (View(s).VotesIn, Part(s, s.Players.FindIndex(p => p.SeatId == voters[0]))!.Vote));
        s = Vote(Vote(s, voters[1], 0), voters[2], 1);
        Assert.Equal((WitStage.Counted, T0.AddSeconds(10)), (View(s).Stage, View(s).Deadline));
        Assert.Equal([1, 2], View(s).Answers.Select(a => a.Laughs!.Value));
        Assert.Equal(s.Players.First(p => p.SeatId == writers[1]).Name, View(s).Answers[1].By);
        Assert.Equal(2, View(s).Seats.First(x => x.SeatId == writers[1]).Laughs);

        // On to the next by itself. Nobody votes, and nobody laughs.
        s = TimeUp(s);
        Assert.Equal((WitStage.Voting, 1), (View(s).Stage, View(s).Number));
        s = TimeUp(s);
        Assert.Equal((WitStage.Counted, 0), (View(s).Stage, View(s).Answers.Sum(a => a.Laughs!.Value)));
    }

    [Fact]
    public void With_three_everyone_answers_everything_and_votes_for_one_of_the_other_two()
    {
        var s = AllWritten(Started(3));
        Assert.Equal((3, 3), (View(s).Answers.Count, View(s).Voters));
        var own = s.Wit!.Now!.Answers.FindIndex(a => a.SeatId == Seat(0));
        Assert.Equal(own, Part(s, 0)!.Mine);
        Assert.Throws<GameRuleException>(() => Vote(s, Seat(0), own));

        // One of them had nothing to say: now only they have a choice.
        s = AllWritten(Started(3), except: Seat(1));
        Assert.Equal((2, 1), (View(s).Answers.Count, View(s).Voters));
        Assert.Equal([false, true, false], Enumerable.Range(0, 3).Select(i => Part(s, i)!.CanVote));
        s = Vote(s, Seat(1), View(s).Answers[0].Number);
        Assert.Equal((WitStage.Counted, 3), (View(s).Stage, View(s).Answers.Count));
    }

    [Fact]
    public void Most_laughs_take_the_points_and_the_best_answers_are_kept()
    {
        var s = AllWritten(Started(6, rating: ContentRating.Mature));
        // Everybody thinks Player 1 is hilarious, and otherwise goes for the first answer.
        while (View(s).Stage != WitStage.Scores)
        {
            var best = Math.Max(0, s.Wit!.Now!.Answers.FindIndex(a => a.SeatId == Seat(0)));
            foreach (var seat in BestServedWitty.Voters(s.Wit).ToList()) s = Vote(s, seat, best);
            s = Next(s);
        }
        Assert.Equal(6 * 4, View(s).Seats.Sum(x => x.Laughs));
        Assert.Equal(8, View(s).Seats[0].Laughs);
        Assert.Equal(3, s.Players[0].Score);
        Assert.Equal(s.Players.Select(p => p.Score), View(s).Seats.Select(x => x.Points!.Value));
        var note = Assert.Single(s.Notes);
        Assert.Contains(note.Moments, m => m.Text.StartsWith("Player 1") && m.Text.Contains("8"));
        Assert.Contains(note.Moments, m => m.Icon == "👏");
        // What guests wrote is only ever a keepsake, and never what the butler hears about.
        Assert.Equal(3, s.Keepsakes.Count);
        Assert.All(s.Keepsakes, k => Assert.StartsWith("Answer ", k.Text));
        Assert.DoesNotContain(note.Moments, m => m.Text.Contains("Answer "));
    }

    [Fact]
    public void The_host_can_hide_an_answer_and_it_stays_out_of_the_recap()
    {
        var s = AllWritten(Started(5));
        var voters = BestServedWitty.Voters(s.Wit!).ToList();
        s = Vote(s, voters[0], 0);
        var hidden = Do(s, new HideWit(T0, 1, 0, 0, true));
        var secret = s.Wit!.Now!.Answers[0].Text!;
        for (var i = 0; i < 5; i++) Assert.DoesNotContain(secret, GameJson.Serialize(ParlorProjector.Player(hidden, Seat(i), T0)));
        Assert.Equal((true, (string?)null), (View(hidden).Answers[0].Hidden, View(hidden).Answers[0].Text));
        Assert.Throws<GameRuleException>(() => Vote(hidden, voters[1], 0));
        Assert.Throws<GameRuleException>(() => Do(s, new HideWit(T0, 1, 0, 2, true)));
        Assert.Equal(secret, View(Do(hidden, new HideWit(T0, 1, 0, 0, false))).Answers[0].Text);
        Assert.Same(hidden, Do(hidden, new HideWit(T0, 1, 1, 0, true))); // about a course that isn't there yet

        var over = TimeUp(hidden);
        Assert.Equal(1, View(over).Answers[0].Laughs); // what it had, it keeps
        while (!over.BetweenRounds) over = TimeUp(over);
        Assert.DoesNotContain(over.Keepsakes, k => k.Text == secret);
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    [Fact]
    public void Without_a_clock_anyone_in_the_round_can_go_on()
    {
        var s = AllWritten(Started(4, Pace.NoClock));
        Assert.Null(ParlorEngine.NextDueAt(s));
        Assert.False(Part(s, 0)!.CanGoOn);
        foreach (var seat in BestServedWitty.Voters(s.Wit!).ToList()) s = Vote(s, seat, 0);
        Assert.True(Part(s, 0)!.CanGoOn);
        s = Do(s, new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Null(Part(s, 9));
        Assert.Throws<GameRuleException>(() => Do(s, new GoOn(T0, Seat(9), 1, 0)));
        var next = Do(s, new GoOn(T0, Seat(0), 1, 0));
        Assert.Equal(1, View(next).Number);
        Assert.Same(next, Do(next, new GoOn(T0, Seat(1), 1, 0))); // both tapped at once

        // With one, only the host can hurry.
        var timed = TimeUp(AllWritten(Started(4)));
        Assert.Throws<GameRuleException>(() => Do(timed, new GoOn(T0, Seat(0), 1, 0)));
        Assert.Equal(1, View(Next(timed)).Number);
    }

    [Fact]
    public void Somebody_who_leaves_holds_nobody_up()
    {
        // While writing: the others were done, so it goes on, and what they wrote goes with them.
        var s = Started(5);
        var leaver = s.Wit!.Seats[4].SeatId;
        foreach (var seat in s.Wit.Seats.Take(4).Select(x => x.SeatId))
            foreach (var course in BestServedWitty.ToWrite(s.Wit!, seat).ToList()) s = Write(s, seat, course, "Something");
        s = Write(s, leaver, BestServedWitty.ToWrite(s.Wit!, leaver).First(), "Mine");
        var gone = Do(s, new RemoveParlorPlayer(T0, leaver));
        Assert.NotEqual(WitStage.Writing, View(gone).Stage);
        Assert.DoesNotContain(gone.Wit!.Courses.SelectMany(c => c.Answers), a => a.Text == "Mine");

        // While voting: the last vote we were waiting for.
        s = AllWritten(Started(5));
        var voters = BestServedWitty.Voters(s.Wit!).ToList();
        s = Vote(Vote(s, voters[0], 0), voters[1], 0);
        Assert.Equal(WitStage.Counted, View(Do(s, new RemoveParlorPlayer(T0, voters[2]))).Stage);

        // One of the two who wrote: their answer stays up, since taking it away would say whose it was.
        s = AllWritten(Started(5));
        var writer = s.Wit!.Now!.Answers[0].SeatId;
        var left = Do(s, new RemoveParlorPlayer(T0, writer));
        Assert.Equal(GameJson.Serialize(View(s).Answers), GameJson.Serialize(View(left).Answers));
        Assert.Equal(WitStage.Voting, View(left).Stage);

        // Down to two, nobody could vote.
        s = Do(AllWritten(Started(3)), new RemoveParlorPlayer(T0, Seat(2)));
        Assert.Equal((WitStage.Scores, true), (View(s).Stage, View(s).CutShort));
    }

    // ------------------------------------------------------------------ who wrote it

    [Fact]
    public void Nothing_says_who_wrote_an_answer_before_it_is_counted()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = AllWritten(Started(6, seed: seed));
            s = Vote(s, BestServedWitty.Voters(s.Wit!).First(), 0);
            // Had the two written each other's answers, would any of the others' screens be different?
            var swapped = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
            var answers = swapped.Wit!.Now!.Answers;
            (answers[0].SeatId, answers[1].SeatId) = (answers[1].SeatId, answers[0].SeatId);
            Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(s, T0)), GameJson.Serialize(ParlorProjector.Stage(swapped, T0)));
            foreach (var voter in BestServedWitty.Voters(s.Wit!))
                Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, voter, T0)), GameJson.Serialize(ParlorProjector.Player(swapped, voter, T0)));

            // Nor does the TV, when it's two other people who wrote them.
            var others = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
            var free = BestServedWitty.Voters(s.Wit!).Skip(1).ToList();
            (others.Wit!.Now!.Answers[0].SeatId, others.Wit.Now.Answers[1].SeatId) = (free[0], free[1]);
            Assert.Equal(GameJson.Serialize(View(s)), GameJson.Serialize(View(others)));
        }
    }

    [Fact]
    public void While_they_write_nobody_sees_what_or_to_whom()
    {
        var s = Started(5);
        var (seat, course) = (s.Wit!.Courses[0].Answers[0].SeatId, 0);
        s = Write(s, seat, course, "Zebra crossing");
        var stage = GameJson.Serialize(ParlorProjector.Stage(s, T0));
        Assert.DoesNotContain("Zebra", stage);
        Assert.All(s.Wit!.Courses, c => Assert.DoesNotContain(c.Prompt, stage));
        foreach (var other in s.Wit.Seats.Where(x => x.SeatId != seat))
        {
            var phone = GameJson.Serialize(ParlorProjector.Player(s, other.SeatId, T0));
            Assert.DoesNotContain("Zebra", phone);
            foreach (var c in s.Wit.Courses) Assert.Equal(c.Answers.Any(a => a.SeatId == other.SeatId), phone.Contains(GameJson.Serialize(c.Prompt)));
        }
    }

    // ------------------------------------------------------------------ the prompts

    [Fact]
    public void The_hosts_own_prompts_are_dealt_first()
    {
        var own = new PersonalDeck { Title = "Ours", BestServedWitty = ["What Grandma says to the tent", "The worst thing to forget on a camping trip"] };
        var s = Started(4, deck: own);
        Assert.Superset(own.BestServedWitty.ToHashSet(), s.Wit!.Courses.Select(c => c.Prompt).ToHashSet());
        Assert.Equal(4, s.Wit.Courses.Select(c => c.Prompt).Distinct().Count());
        Assert.All(Decks.BestServedWitty.Family.Concat(Decks.BestServedWitty.Mature), p => Assert.InRange(p.Length, 1, WitDeck.MaxLength));
        Assert.Contains(new PersonalDeck { Title = "Long", BestServedWitty = [new string('a', WitDeck.MaxLength + 1)] }.Problems(), p => p.Contains("1–100"));
    }
}
