using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using ButlerDidIt.Tests.Shared;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Flock Together (#157): what counts as the same answer, feathers, the Odd Duck, and what each screen may know.</summary>
public class FlockTogetherTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));
    private static readonly string[] Names = ["Ada", "Ben", "Cleo", "Dev", "Eve", "Finn"];

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(int players, Pace pace = Pace.Normal)
    {
        var s = ParlorEngine.NewEvening(7, ContentRating.Family);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), Names[i], IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.FlockTogether.Id, pace));
    }

    private static Guid Seat(ParlorState s, string name) => s.Flock!.Seats.Single(x => x.Name == name).SeatId;
    private static FlockView View(ParlorState s) => ParlorProjector.Stage(s, T0).Flock!;
    private static FlockSeatView SeatOf(ParlorState s, string name) => View(s).Seats.Single(x => x.Name == name);
    private static int FlockOf(ParlorState s, string name) => View(s).Flocks.Single(f => f.Members.Any(m => m.Name == name)).Id;

    /// <summary>Everyone answers, in the order they sit; null for someone who doesn't.</summary>
    private static ParlorState Answer(ParlorState s, params string?[] answers)
    {
        foreach (var (i, text) in answers.Index())
            if (text is not null) s = Do(s, new HandInAnswer(T0, s.Flock!.Seats[i].SeatId, s.Round, s.Flock.Index, text));
        if (s.Flock!.Stage == FlockStage.Answering) s = Do(s, new ParlorTick(T0.AddHours(1)));
        return s;
    }

    private static ParlorState Count(ParlorState s) => Do(s, new CountFlocks(T0, s.Flock!.Index));
    private static ParlorState Next(ParlorState s) => Do(s, new NextQuestion(T0, s.Flock!.Index));

    // ------------------------------------------------------------------ the same answer

    [Theory]
    [InlineData("a dog", "Dogs!", true)]
    [InlineData("The Beach", "beach", true)]
    [InlineData("cherry", "Cherries", true)]
    [InlineData("box", "boxes", true)]
    [InlineData("ice-cream", "Ice Cream", true)]
    [InlineData("dog", "puppy", false)]
    [InlineData("plane", "planet", false)]
    [InlineData("7", "7s", false)]
    [InlineData("as", "a", false)]
    public void Answers_are_the_same_but_for_capitals_punctuation_an_article_or_a_plural(string one, string other, bool same) =>
        Assert.Equal((same, same), (LooseText.SameThing(one, other), LooseText.SameThing(other, one)));

    // ------------------------------------------------------------------ feathers and the Odd Duck

    [Fact]
    public void The_biggest_flock_earns_feathers_and_the_only_odd_one_out_gets_the_duck()
    {
        var s = Answer(Started(4), "Dog", "a dog", "DOGS", "Cat");
        var flocks = View(s).Flocks;
        Assert.Equal([3, 1], flocks.Select(f => f.Members.Count));
        Assert.Equal(["Dog", "DOGS"], flocks[0].Answers); // "a dog" and "Dog" are one way of putting it
        Assert.All(flocks, f => Assert.False(f.Feather || f.Merged)); // nothing's counted yet

        s = Count(s);
        Assert.Equal([true, false], View(s).Flocks.Select(f => f.Feather));
        Assert.Equal([1, 1, 1, 0], View(s).Seats.Select(x => x.Feathers));
        Assert.Equal((Seat(s, "Dev"), true), (View(s).NewDuck, SeatOf(s, "Dev").Duck));
    }

    [Theory]
    [InlineData(new[] { "Cat", "Cat", "Dog", "Dog" }, new[] { 1, 1, 1, 1 }, null)]        // flocks tied for the biggest all earn one
    [InlineData(new[] { "Cat", "Cat", "Cat", "Dog", "Dog" }, new[] { 1, 1, 1, 0, 0 }, null)] // smaller, but not alone: no duck
    [InlineData(new[] { "Cat", "Cat", "Dog", "Cow" }, new[] { 1, 1, 0, 0 }, null)]        // two alone: nobody's the odd one
    [InlineData(new[] { "Cat", "Dog", "Cow" }, new[] { 0, 0, 0 }, null)]                  // everyone alone: no flock at all
    [InlineData(new[] { "Cat", "Cat", "Cat" }, new[] { 1, 1, 1 }, null)]                  // everyone together
    [InlineData(new[] { "Cat", "Dog", null, null }, new[] { 0, 0, 0, 0 }, null)]          // no answer is no flock, and not odd either
    [InlineData(new[] { "Cat", "Cat", "Dog", null }, new[] { 1, 1, 0, 0 }, "Cleo")]
    [InlineData(new string?[] { null, null, null }, new[] { 0, 0, 0 }, null)]
    public void Ties_loners_and_silence(string?[] answers, int[] feathers, string? duck)
    {
        var s = Count(Answer(Started(answers.Length), answers));
        Assert.Equal(feathers, View(s).Seats.Select(x => x.Feathers));
        Assert.Equal(duck, View(s).Seats.SingleOrDefault(x => x.Duck)?.Name);
        Assert.Equal(answers.Count(a => a is null), View(s).Silent.Count);
    }

    [Fact]
    public void The_duck_stays_until_someone_else_is_the_odd_one_out()
    {
        var s = Count(Answer(Started(4), "Cat", "Cat", "Cat", "Dog"));
        s = Count(Answer(Next(s), "Cat", "Cat", "Dog", "Dog"));
        Assert.Equal((true, (Guid?)null), (SeatOf(s, "Dev").Duck, View(s).NewDuck)); // nobody new, so Dev keeps it
        s = Count(Answer(Next(s), "Dog", "Cat", "Cat", "Cat"));
        Assert.Equal((true, false), (SeatOf(s, "Ada").Duck, SeatOf(s, "Dev").Duck));
    }

    [Fact]
    public void After_the_last_question_places_become_points_and_the_ducks_holder_gets_none()
    {
        var s = Started(5);
        // Ada and Ben flock every time; Cleo misses one; Dev only once; Eve flocks most of the time but ends with the duck.
        string?[][] rounds =
        [
            ["X", "X", "X", "Y", "X"], ["X", "X", "X", "Y", "X"], ["X", "X", "X", "Y", "X"],
            ["X", "X", "X", "X", "X"], ["X", "X", "Z", "Y", "X"], ["X", "X", "X", "X", "Y"],
        ];
        Assert.Equal(FlockTogether.QuestionsPerRound, rounds.Length);
        foreach (var (i, answers) in rounds.Index())
        {
            Assert.Equal((i, FlockStage.Answering), (View(s).Number, View(s).Stage));
            s = Count(Answer(s, answers));
            s = Next(s);
        }
        Assert.Equal(FlockStage.Scores, View(s).Stage);
        Assert.Equal([6, 6, 5, 2, 5], View(s).Seats.Select(x => x.Feathers));
        Assert.Equal([3, 3, 2, 1, 0], View(s).Seats.Select(x => x.Points!.Value)); // Ada and Ben share first; Eve has the duck
        Assert.Equal([3, 3, 2, 1, 0], s.Players.Select(p => p.Score));
        Assert.True(s.BetweenRounds);

        // The evening goes on, with any game: points add up.
        s = Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick));
        Assert.Equal((true, true, 2, 9), (s.Flock is null, s.Relay is not null, s.Round, s.Players.Sum(p => p.Score)));
    }

    // ------------------------------------------------------------------ the host sorts

    [Fact]
    public void The_host_puts_answers_together_and_can_take_them_apart_again()
    {
        var s = Answer(Started(5), "Dog", "Puppy", "Dogs", "Cat", "Doggy");
        Assert.Equal(4, View(s).Flocks.Count);
        s = Do(s, new MergeFlocks(T0, 0, FlockOf(s, "Ben"), FlockOf(s, "Ada")));
        s = Do(s, new MergeFlocks(T0, 0, FlockOf(s, "Eve"), FlockOf(s, "Ada")));
        var big = View(s).Flocks[0];
        Assert.Equal((4, true), (big.Members.Count, big.Merged));
        Assert.Equal(["Dog", "Puppy", "Dogs", "Doggy"], big.Answers);

        // Taken apart: each answer that isn't the same stands alone again, and "Dog" and "Dogs" stay together.
        s = Do(s, new SplitFlock(T0, 0, big.Id));
        Assert.Equal([2, 1, 1, 1], View(s).Flocks.Select(f => f.Members.Count));
        Assert.Equal(4, View(s).Flocks.Select(f => f.Id).Distinct().Count());

        Assert.Throws<GameRuleException>(() => Do(s, new MergeFlocks(T0, 0, FlockOf(s, "Ada"), FlockOf(s, "Ada"))));
        Assert.Throws<GameRuleException>(() => Do(s, new MergeFlocks(T0, 0, 99, FlockOf(s, "Ada"))));
        s = Do(s, new MergeFlocks(T0, 0, FlockOf(s, "Ben"), FlockOf(s, "Ada")));
        Assert.Equal([1, 1, 1, 0, 0], View(Count(s)).Seats.Select(x => x.Feathers));
    }

    [Fact]
    public void A_hidden_answer_is_on_no_screen_but_still_counts()
    {
        var s = Answer(Started(3), "Something rude", "something rude", "Cat");
        s = Do(s, new HideFlock(T0, 0, FlockOf(s, "Ada"), true));
        Assert.Equal((true, 0), (View(s).Flocks[0].Hidden, View(s).Flocks[0].Answers.Count));
        Assert.DoesNotContain("rude", GameJson.Serialize(ParlorProjector.Stage(s, T0)));
        Assert.DoesNotContain("rude", GameJson.Serialize(ParlorProjector.Player(s, Seat(s, "Cleo"), T0)));
        Assert.Equal([1, 1, 0], View(Count(s)).Seats.Select(x => x.Feathers));
        Assert.Equal(["Something rude"], View(Do(s, new HideFlock(T0, 0, FlockOf(s, "Ada"), false))).Flocks[0].Answers);
    }

    // ------------------------------------------------------------------ what screens may know

    [Fact]
    public void Until_the_question_closes_an_answer_is_on_no_screen_but_its_owners_and_later_questions_never_are()
    {
        var s = Started(4);
        string[] secrets = ["Aardvark pie", "Banjo soup", "Crayon stew", "Dustpan cake"];
        for (var i = 0; i < 3; i++)
        {
            s = Do(s, new HandInAnswer(T0, s.Flock!.Seats[i].SeatId, 1, 0, secrets[i]));
            Assert.All(secrets, x => Assert.DoesNotContain(x, GameJson.Serialize(ParlorProjector.Stage(s, T0))));
            foreach (var (j, seat) in s.Flock!.Seats.Index())
            {
                var screen = ParlorProjector.Player(s, seat.SeatId, T0);
                Assert.All(secrets.Where((_, k) => k != j), x => Assert.DoesNotContain(x, GameJson.Serialize(screen)));
                Assert.Equal((j <= i ? secrets[j] : null, j > i), (screen.Answer!.Text, screen.Answer.CanAnswer));
            }
        }
        Assert.Equal([true, true, true, false], View(s).Seats.Select(x => x.Done));
        var all = ViewText.Decoded(GameJson.Serialize(ParlorProjector.Player(s, Seat(s, "Ada"), T0)));
        Assert.Contains(s.Flock!.Questions[0], all);
        Assert.All(s.Flock.Questions.Skip(1), q => Assert.DoesNotContain(q, all));
    }

    // ------------------------------------------------------------------ the clock, late taps and people coming and going

    [Fact]
    public void The_question_closes_when_everyone_is_in_or_when_the_time_is_up()
    {
        var s = Started(3);
        var ada = Seat(s, "Ada");
        Assert.Contains("Write something", Assert.Throws<GameRuleException>(() => Do(s, new HandInAnswer(T0, ada, 1, 0, " ?! "))).Message);
        Assert.Contains("under 40", Assert.Throws<GameRuleException>(() => Do(s, new HandInAnswer(T0, ada, 1, 0, new string('x', 41)))).Message);
        var due = ParlorEngine.NextDueAt(s)!.Value;
        Assert.Equal(T0 + FlockTogether.TimeFor(Pace.Normal) + ParlorEngine.Grace, due);
        s = Do(s, new HandInAnswer(due.AddSeconds(-2), ada, 1, 0, "Cat")); // sent as the time ran out: it counts
        s = Do(s, new HandInAnswer(due.AddSeconds(-2), Seat(s, "Ben"), 1, 0, "")); // and a phone with nothing on it isn't told off
        s = Do(s, new ParlorTick(due));
        Assert.Equal((FlockStage.Sorting, 2), (View(s).Stage, View(s).Silent.Count));
        Assert.Null(ParlorEngine.NextDueAt(s));

        var quick = Answer(Started(3), "Cat", "Cat", "Dog");
        Assert.Equal(FlockStage.Sorting, View(quick).Stage);
    }

    [Fact]
    public void Without_a_clock_the_host_calls_time_and_taps_that_come_too_late_change_nothing()
    {
        var s = Started(3, Pace.NoClock);
        Assert.Null(ParlorEngine.NextDueAt(s));
        s = Do(s, new HandInAnswer(T0, Seat(s, "Ada"), 1, 0, "Cat"));
        Assert.Same(s, Do(s, new HandInAnswer(T0, Seat(s, "Ada"), 1, 0, "Dog"))); // one answer each
        Assert.Same(s, Do(s, new CountFlocks(T0, 0)));
        s = Do(s, new CallTime(T0));
        s = Do(s, new ParlorTick(T0 + ParlorEngine.Grace));
        Assert.Same(s, Do(s, new HandInAnswer(T0, Seat(s, "Ben"), 1, 0, "Cat")));
        Assert.Same(s, Do(s, new NextQuestion(T0, 0))); // not counted yet
        s = Count(s);
        Assert.Same(s, Do(s, new CountFlocks(T0, 0)));
        Assert.Same(s, Do(s, new MergeFlocks(T0, 0, 1, 2)));
        s = Next(s);
        Assert.Same(s, Do(s, new NextQuestion(T0, 0)));
        Assert.Equal(1, View(s).Number);
    }

    [Fact]
    public void Someone_leaving_is_not_waited_for_and_takes_the_duck_with_them()
    {
        var s = Count(Answer(Started(4), "Cat", "Cat", "Cat", "Dog"));
        s = Next(s);
        foreach (var name in new[] { "Ada", "Ben", "Cleo" }) s = Do(s, new HandInAnswer(T0, Seat(s, name), 1, 1, "Cat"));
        Assert.Equal(FlockStage.Answering, View(s).Stage);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(s, "Dev")));
        Assert.Equal(FlockStage.Sorting, View(s).Stage);
        Assert.DoesNotContain(View(s).Seats, x => x.Duck);
        // A latecomer watches until the next round.
        var late = Guid.NewGuid();
        s = Do(s, new AddParlorPlayer(T0, late, "Zed", false, false));
        Assert.Null(ParlorProjector.Player(s, late, T0).Answer);
        s = Next(Count(s));
        Assert.Contains("next round", Assert.Throws<GameRuleException>(() => Do(s, new HandInAnswer(T0, late, 1, 2, "Cat"))).Message);
    }

    [Fact]
    public void Someone_removed_while_the_host_sorts_takes_their_answer_with_them()
    {
        // Dev would have been the odd one out: gone before the count, so nobody is.
        var s = Answer(Started(4), "Cat", "Cat", "Cat", "Something rude");
        s = Do(s, new RemoveParlorPlayer(T0, Seat(s, "Dev")));
        Assert.DoesNotContain("rude", GameJson.Serialize(ParlorProjector.Stage(s, T0)));
        Assert.Equal((3, 1, 0), (View(s).Seats.Count, View(s).Flocks.Count, View(s).Silent.Count));
        Assert.Null(View(Count(s)).NewDuck);
    }

    [Fact]
    public void Someone_removed_after_the_count_changes_nothing_counted_and_is_not_waited_for()
    {
        var s = Count(Answer(Started(4), "Cat", "Cat", "Cat", "Dog"));
        s = Do(s, new RemoveParlorPlayer(T0, Seat(s, "Dev")));
        Assert.Equal(((Guid?)null, 2), (View(s).NewDuck, View(s).Flocks.Count)); // the duck is free again, and the TV doesn't say they have it
        s = Do(s, new RemoveParlorPlayer(T0, Seat(s, "Cleo")));
        Assert.True(View(s).Flocks[0].Feather);
        s = Next(s);
        Assert.Equal(["Ada", "Ben"], View(s).Seats.Select(x => x.Name));
        s = Answer(s, "Cat", "Cat");
        Assert.Equal((FlockStage.Sorting, 0), (View(s).Stage, View(s).Silent.Count));
    }

    [Fact]
    public void Each_games_actions_are_refused_while_the_other_is_played()
    {
        var flock = Started(3);
        Assert.Same(flock, Do(flock, new TurnPage(T0, null, 0, 0)));
        Assert.Throws<GameRuleException>(() => Do(flock, new HidePage(T0, 0, 0, true)));
        var relay = ParlorEngine.NewEvening(7, ContentRating.Mature);
        foreach (var name in Names.Take(3)) relay = Do(relay, new AddParlorPlayer(T0, Guid.NewGuid(), name, false, false));
        relay = Do(relay, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Normal));
        Assert.Same(relay, Do(relay, new CountFlocks(T0, 0)));
        Assert.Same(relay, Do(relay, new HandInAnswer(T0, relay.Players[0].SeatId, 1, 0, "Cat")));
    }
}
