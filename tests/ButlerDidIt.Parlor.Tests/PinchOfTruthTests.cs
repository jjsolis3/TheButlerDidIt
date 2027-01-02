using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>A Pinch of Truth (#179): making things up, finding what's true, and nothing that says which is which.</summary>
public class PinchOfTruthTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, ContentRating rating = ContentRating.Family, PersonalDeck? deck = null)
    {
        var s = ParlorEngine.NewEvening(seed, rating, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.PinchOfTruth.Id, pace));
    }

    private static PinchView View(ParlorState s) => ParlorProjector.Stage(s, T0).Pinch!;
    private static PinchPartView? Part(ParlorState s, int player) => ParlorProjector.Player(s, Seat(player), T0).Pinch;
    private static ParlorState Write(ParlorState s, int player, string? text) => Do(s, new MakeUp(T0, Seat(player), s.Round, s.Pinch!.Index, text));
    private static ParlorState Pick(ParlorState s, int player, int option) => Do(s, new Believe(T0, Seat(player), s.Round, s.Pinch!.Index, option));
    private static ParlorState Next(ParlorState s) => Do(s, new GoOn(T0, null, s.Round, s.Pinch!.Index));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    private static int Truth(ParlorState s) => s.Pinch!.Options.FindIndex(o => o.True);
    private static int Of(ParlorState s, int player) => s.Pinch!.Options.FindIndex(o => o.By.Contains(Seat(player)));

    /// <summary>Everyone has made something up, each something else.</summary>
    private static ParlorState AllWritten(ParlorState s)
    {
        for (var i = 0; i < s.Players.Count; i++) s = Write(s, i, $"Fib number {i + 1}");
        return s;
    }

    // ------------------------------------------------------------------ writing

    [Fact]
    public void Everyone_makes_something_up_and_then_it_is_all_on_the_TV()
    {
        var s = Started(4);
        Assert.Equal((PinchStage.Writing, 0, 5, T0.AddSeconds(55)), (View(s).Stage, View(s).Number, View(s).Count, View(s).Deadline));
        Assert.Equal(s.Pinch!.Questions[0].Question, View(s).Question);
        Assert.Empty(View(s).Options);
        Assert.Equal((true, false), (Part(s, 0)!.CanWrite, Part(s, 0)!.CanPick));
        Assert.Throws<GameRuleException>(() => Write(s, 0, new string('a', PinchOfTruth.MaxAnswer + 1)));

        s = Write(s, 0, "  a   purple cow. ");
        Assert.Equal((false, "A purple cow"), (Part(s, 0)!.CanWrite, Part(s, 0)!.Wrote)); // dressed like all the others
        Assert.Same(s, Write(s, 0, "Something better"));
        Assert.Equal([true, false, false, false], View(s).Seats.Select(x => x.Done));
        s = Write(Write(Write(s, 1, "Two cows"), 2, "Three cows"), 3, "Four cows");

        Assert.Equal((PinchStage.Picking, 5, T0.AddSeconds(30)), (View(s).Stage, View(s).Options.Count, View(s).Deadline));
        Assert.Contains(View(s).Options, o => o.Text == s.Pinch!.Questions[0].Answer);
        Assert.Equal(Of(s, 0), Part(s, 0)!.Mine);
        Assert.True(Part(s, 0)!.CanPick);
        Assert.All(View(s).Seats, x => Assert.False(x.Done));
    }

    [Fact]
    public void Writing_the_truth_is_sent_back_however_it_is_put()
    {
        foreach (var card in Decks.PinchOfTruth.For(ContentRating.Mature))
        {
            var s = Started(3);
            s.Pinch!.Questions[0] = new(card.Question, card.Answer, card.Also ?? [], card.Wrong, card.Note);
            foreach (var true_ in (card.Also ?? []).Append(card.Answer))
                if (true_.Length <= PinchOfTruth.MaxAnswer) Assert.Contains("close to the truth", Assert.Throws<GameRuleException>(() => Write(s, 1, $" {true_.ToUpperInvariant()}!")).Message);
            Assert.NotSame(s, Write(s, 1, card.Wrong[0])); // but not what's only as odd
        }
    }

    [Fact]
    public void The_same_idea_is_shared_and_the_house_fills_up_the_rest()
    {
        var s = Started(4);
        s = Write(Write(Write(Write(s, 0, "An umbrella"), 1, "umbrellas!"), 2, null), 3, "  ");
        // Two had the same idea and two had none, so with the truth that's two. The house adds another two.
        Assert.Equal(PinchOfTruth.FewestOptions, View(s).Options.Count);
        Assert.Equal(Of(s, 0), Of(s, 1));
        Assert.Equal((null, null), (Part(s, 2)!.Mine, Part(s, 2)!.Wrote));
        Assert.All(s.Pinch!.Options.Where(o => o is { True: false, By.Count: 0 }), o => Assert.Contains(o.Text, s.Pinch.Questions[0].Wrong));

        // Whoever falls for it does it to both.
        s = Pick(Pick(Pick(Pick(s, 0, Truth(s)), 1, Truth(s)), 2, Of(s, 0)), 3, Of(s, 0));
        Assert.Equal([4, 4, 0, 0], View(s).Seats.Select(x => x.Pinches));
        Assert.Equal(["Player 1", "Player 2"], View(s).Options[Of(s, 0)].By);
        Assert.Equal(["Player 3", "Player 4"], View(s).Options[Of(s, 0)].Believers);

        // And when the house's own is what somebody came up with, it isn't there twice.
        var t = Started(3);
        var house = t.Pinch!.Questions[0].Wrong[0];
        t = Write(Write(Write(t, 0, house), 1, null), 2, null);
        Assert.Equal(4, View(t).Options.Select(o => o.Text).Distinct().Count());
        Assert.Equal(house, t.Pinch!.Options[Of(t, 0)].Text);
    }

    [Fact]
    public void Nobody_writing_anything_is_still_a_question()
    {
        var s = TimeUp(Started(3, Pace.Quick));
        Assert.Equal((PinchStage.Picking, 4), (View(s).Stage, View(s).Options.Count));
        s = TimeUp(s);
        Assert.Equal((PinchStage.Told, 1), (View(s).Stage, View(s).Options.Count(o => o.True == true)));
        for (var i = 1; i < 5; i++) s = TimeUp(TimeUp(TimeUp(s)));
        s = TimeUp(s);
        Assert.Equal((PinchStage.Scores, 0), (View(s).Stage, s.Players.Sum(p => p.Score)));
        Assert.Empty(s.Notes.Single().Moments);
    }

    // ------------------------------------------------------------------ picking

    [Fact]
    public void Two_for_the_truth_and_one_for_everybody_who_falls_for_yours()
    {
        var s = AllWritten(Started(4));
        Assert.Contains("yourself", Assert.Throws<GameRuleException>(() => Pick(s, 0, Of(s, 0))).Message);
        Assert.Throws<GameRuleException>(() => Pick(s, 0, 5));
        Assert.Throws<GameRuleException>(() => Pick(s, 0, -1));
        s = Pick(s, 0, Truth(s));
        Assert.Equal((Truth(s), false), (Part(s, 0)!.Pick, Part(s, 0)!.CanPick));
        Assert.Same(s, Pick(s, 0, Of(s, 1))); // once
        s = Pick(Pick(Pick(s, 1, Of(s, 0)), 2, Of(s, 0)), 3, Of(s, 2));

        Assert.Equal((PinchStage.Told, T0.AddSeconds(14)), (View(s).Stage, View(s).Deadline));
        Assert.Equal([4, 0, 1, 0], View(s).Seats.Select(x => x.Pinches));
        Assert.Equal(s.Pinch!.Questions[0].Note, View(s).Note);
        var told = View(s).Options[Truth(s)];
        Assert.Equal((true, 0, "Player 1"), (told.True, told.By.Count, Assert.Single(told.Believers)));

        // On to the next by itself, with a clean sheet.
        s = TimeUp(s);
        Assert.Equal((PinchStage.Writing, 1, 0), (View(s).Stage, View(s).Number, View(s).Options.Count));
        Assert.Equal((true, null), (Part(s, 0)!.CanWrite, Part(s, 0)!.Wrote));
        Assert.Same(s, Do(s, new Believe(T0, Seat(1), 1, 0, 0))); // a tap from the question before
        Assert.Same(s, Do(s, new MakeUp(T0, Seat(1), 1, 0, "Late")));
    }

    [Fact]
    public void The_most_pinches_take_the_points_and_the_best_fibs_are_kept()
    {
        var s = Started(5, rating: ContentRating.Mature);
        // Player 1 always finds the truth, and everybody else falls for Player 2, who doesn't find anything.
        for (var q = 0; q < PinchOfTruth.Questions; q++)
        {
            s = AllWritten(s);
            s = Pick(Pick(s, 0, Truth(s)), 1, Of(s, 2));
            for (var i = 2; i < 5; i++) s = Pick(s, i, Of(s, 1));
            s = Next(s);
        }
        Assert.Equal([10, 15, 5, 0, 0], View(s).Seats.Select(x => x.Pinches));
        Assert.Equal([2, 3, 1, 0, 0], s.Players.Select(p => p.Score));
        Assert.Equal([2, 3, 1, 0, 0], View(s).Seats.Select(x => x.Points!.Value));
        Assert.Null(View(s).Question);
        var note = Assert.Single(s.Notes);
        Assert.Equal(["Player 2 fooled somebody 15 times.", "Player 1 found the truth 5 times."], note.Moments.Select(m => m.Text));
        Assert.Equal(3, s.Keepsakes.Count);
        Assert.All(s.Keepsakes, k => Assert.Equal(("Player 2", "Fib number 2", "Fooled 3 of you"), (k.By, k.Text, k.Foot)));
        // What guests write is only ever a keepsake, and never what the butler hears about.
        Assert.DoesNotContain(note.Moments, m => m.Text.Contains("Fib number"));
    }

    [Fact]
    public void The_host_can_hide_an_answer_and_it_stays_out_of_the_recap()
    {
        var s = AllWritten(Started(4));
        var (fib, text) = (Of(s, 1), "Fib number 2");
        s = Pick(s, 0, fib);
        var hidden = Do(s, new HideFib(T0, 1, 0, fib, true));
        foreach (var i in new[] { 0, 2, 3 }) Assert.DoesNotContain(text, GameJson.Serialize(ParlorProjector.Player(hidden, Seat(i), T0)));
        Assert.Equal((true, (string?)null), (View(hidden).Options[fib].Hidden, View(hidden).Options[fib].Text));
        Assert.Throws<GameRuleException>(() => Pick(hidden, 2, fib));
        Assert.Throws<GameRuleException>(() => Do(s, new HideFib(T0, 1, 0, 9, true)));
        Assert.Equal(text, View(Do(hidden, new HideFib(T0, 1, 0, fib, false))).Options[fib].Text);
        Assert.Same(hidden, Do(hidden, new HideFib(T0, 1, 1, fib, true)));

        var told = TimeUp(hidden);
        Assert.Equal(1, View(told).Seats[1].Pinches); // what it had, it keeps
        Assert.DoesNotContain(text, GameJson.Serialize(View(told)));
        // Also when it's hidden only now, or brought back.
        Assert.Equal([text], Evening(Do(told, new HideFib(T0, 1, 0, fib, false))));
        Assert.Empty(Evening(told));
        Assert.Empty(Evening(Do(TimeUp(s), new HideFib(T0, 1, 0, fib, true))));

        static IEnumerable<string?> Evening(ParlorState s)
        {
            while (!s.BetweenRounds) s = TimeUp(s);
            return s.Keepsakes.Select(k => k.Text);
        }
    }

    [Fact]
    public void The_truth_comes_out_even_if_it_was_hidden()
    {
        var s = AllWritten(Started(3));
        s = Do(s, new HideFib(T0, 1, 0, Truth(s), true));
        Assert.Null(View(s).Options[Truth(s)].Text);
        s = TimeUp(s);
        Assert.Equal((s.Pinch!.Questions[0].Answer, true), (View(s).Options[Truth(s)].Text, View(s).Options[Truth(s)].True));
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    [Fact]
    public void Without_a_clock_anyone_in_the_round_can_go_on()
    {
        var s = AllWritten(Started(3, Pace.NoClock));
        Assert.Null(ParlorEngine.NextDueAt(s));
        for (var i = 0; i < 3; i++) { Assert.False(Part(s, i)!.CanGoOn); s = Pick(s, i, Truth(s)); }
        Assert.True(Part(s, 0)!.CanGoOn);
        s = Do(s, new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Null(Part(s, 9));
        Assert.Throws<GameRuleException>(() => Do(s, new GoOn(T0, Seat(9), 1, 0)));
        var next = Do(s, new GoOn(T0, Seat(0), 1, 0));
        Assert.Equal(1, View(next).Number);
        Assert.Same(next, Do(next, new GoOn(T0, Seat(1), 1, 0))); // both tapped at once
    }

    [Fact]
    public void Somebody_who_leaves_holds_nobody_up()
    {
        // While writing: the others were done, and what they wrote goes with them.
        var s = Started(4);
        for (var i = 0; i < 3; i++) s = Write(s, i, $"Fib number {i + 1}");
        s = Do(s, new RemoveParlorPlayer(T0, Seat(3)));
        Assert.Equal((PinchStage.Picking, 4), (View(s).Stage, View(s).Options.Count));

        // While picking: theirs stays up, or everyone would know that it isn't true. It's nobody's in the end.
        s = AllWritten(Started(4));
        var (fib, before) = (Of(s, 3), GameJson.Serialize(View(s).Options));
        s = Pick(s, 0, fib);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(3)));
        Assert.Equal((PinchStage.Picking, before), (View(s).Stage, GameJson.Serialize(View(s).Options)));
        s = Pick(Pick(s, 1, Truth(s)), 2, Truth(s));
        Assert.Equal((PinchStage.Told, "Someone who left"), (View(s).Stage, Assert.Single(View(s).Options[fib].By)));
        while (!s.BetweenRounds) s = TimeUp(s);
        Assert.Equal([0, 3, 3], s.Players.Select(p => p.Score));
        Assert.Empty(s.Keepsakes);
        Assert.DoesNotContain(s.Notes.Single().Moments, m => m.Icon == "🧂");

        // Two can still play. One can't.
        s = Do(AllWritten(Started(3)), new RemoveParlorPlayer(T0, Seat(2)));
        Assert.Equal(PinchStage.Picking, View(s).Stage);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(1)));
        Assert.Equal((PinchStage.Scores, true), (View(s).Stage, View(s).CutShort));
    }

    // ------------------------------------------------------------------ which one is true

    [Fact]
    public void Nothing_says_which_is_true_or_whose_it_is_before_it_is_told()
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = AllWritten(Started(4, seed: seed));
            s = Pick(s, 0, Of(s, 1));
            var (a, b) = (Of(s, 1), Truth(s));

            // Were the truth what Player 2 had made up, and theirs the truth: would anybody else see a difference?
            var swapped = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
            var options = swapped.Pinch!.Options;
            (options[a].True, options[b].True) = (true, false);
            (options[a].By, options[b].By) = (options[b].By, options[a].By);
            Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(s, T0)), GameJson.Serialize(ParlorProjector.Stage(swapped, T0)));
            foreach (var i in new[] { 0, 2, 3 })
                Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, Seat(i), T0)), GameJson.Serialize(ParlorProjector.Player(swapped, Seat(i), T0)));

            // And when it's the house's own instead of a guest's.
            (options[a].True, options[b].True) = (false, true);
            (options[a].By, options[b].By) = ([], []);
            Assert.Equal(GameJson.Serialize(View(s)), GameJson.Serialize(View(swapped)));
        }
    }

    [Fact]
    public void While_they_write_nobody_sees_the_truth_or_what_anyone_else_has()
    {
        var s = Write(Started(4), 0, "Zebra crossing");
        var screens = Enumerable.Range(1, 3).Select(i => GameJson.Serialize(ParlorProjector.Player(s, Seat(i), T0))).Append(GameJson.Serialize(ParlorProjector.Stage(s, T0)));
        foreach (var screen in screens)
        {
            Assert.DoesNotContain("Zebra", screen);
            Assert.DoesNotContain(GameJson.Serialize(s.Pinch!.Questions[0].Answer), screen);
            Assert.All(s.Pinch.Questions.Skip(1), q => Assert.DoesNotContain(GameJson.Serialize(q.Question), screen)); // nor what's still to come
        }
    }

    [Fact]
    public void The_truth_is_anywhere_in_the_list()
    {
        var places = Enumerable.Range(1, 200).Select(seed => Truth(AllWritten(Started(4, seed: seed)))).ToList();
        for (var i = 0; i < 5; i++) Assert.InRange(places.Count(p => p == i), 20, 65);
    }

    // ------------------------------------------------------------------ the questions

    [Fact]
    public void The_hosts_own_questions_come_first_and_grown_ups_get_both_lists()
    {
        var own = new PersonalDeck { Title = "Ours", PinchOfTruth = [new("What did Dad leave at the gas station?", "The dog", ["His hat", "A trombone", "The keys"], "He noticed after an hour")] };
        var s = Started(4, deck: own);
        var ours = Assert.Single(s.Pinch!.Questions, q => q.Question.Contains("Dad"));
        Assert.Equal(("The dog", 3, 0), (ours.Answer, ours.Wrong.Count, ours.Also.Count));
        Assert.Equal(PinchOfTruth.Questions, s.Pinch.Questions.Select(q => q.Question).Distinct().Count());

        Assert.Equal(Decks.PinchOfTruth.Count, Decks.PinchOfTruth.For(ContentRating.Mature).Count);
        Assert.Equal(Decks.PinchOfTruth.Family.Count, Decks.PinchOfTruth.For(ContentRating.Family).Count);
        for (var seed = 1; seed <= 30; seed++)
            Assert.Empty(Started(3, seed: seed).Pinch!.Questions.Select(q => q.Question).Intersect(Decks.PinchOfTruth.Mature.Select(c => c.Question)));
    }

    [Fact]
    public void The_deck_check_finds_what_would_spoil_a_question()
    {
        var good = Decks.PinchOfTruth;
        TruthDeck With(TruthCard card) => good with { Family = [card, .. good.Family.Skip(1)] };
        var fine = good.Family[0];
        Assert.Empty(With(fine).Problems());
        Assert.Contains(With(fine with { Source = null }).Problems(), p => p.Contains("is it true?"));
        Assert.Contains(With(fine with { Also = [fine.Wrong[1].ToUpperInvariant()] }).Problems(), p => p.Contains("both true and false"));
        Assert.Contains(With(fine with { Wrong = ["One", "Two"] }).Problems(), p => p.Contains("needs 3 wrong answers"));
        Assert.Contains((good with { Family = [fine] }).Problems(), p => p.Contains("needs at least 60"));
        // Quotation marks or a full stop would be the book's, and give it away.
        Assert.All(good.For(ContentRating.Mature), c => Assert.Matches(@"^[A-Z][^.“”""]*$", c.Answer));
        Assert.All(good.For(ContentRating.Mature).SelectMany(c => c.Wrong), w => Assert.Matches(@"^[A-Z][^.“”""]*$", w));
    }

    [Fact]
    public void No_screen_shows_where_it_was_looked_up()
    {
        var s = AllWritten(Started(3));
        while (!s.BetweenRounds)
        {
            Assert.DoesNotContain("source", GameJson.Serialize(ParlorProjector.Player(s, Seat(0), T0)), StringComparison.OrdinalIgnoreCase);
            s = TimeUp(s);
        }
    }
}
