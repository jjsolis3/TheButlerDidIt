using System.Text.Json;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using static ButlerDidIt.Game.Tests.TestScenario;

namespace ButlerDidIt.Game.Tests;

/// <summary>Goals that count (#184): how they're written, who decides them, and what they're worth.</summary>
public class GoalsTests
{
    /// <summary>A scenario in which one character has just these goals, and the others the usual one each.</summary>
    private static Scenario With(string characterId, params Objective[] goals)
    {
        var scenario = Create();
        var theirs = scenario.FindCharacter(characterId)!.Private.Objectives;
        theirs.Clear();
        theirs.AddRange(goals);
        return scenario;
    }

    private static Objective Goal(GoalCheck check, params string[] about) => new() { Text = "GOAL", Check = check, About = [.. about] };

    /// <summary>The evening up to the accusations. Alice plays the maid, Bob the cook (the killer), Cara the butler.</summary>
    private static GameState AtTheAccusations(Scenario scenario, Action<Action<Command>>? duringActOne = null)
    {
        var (s, _) = StartedGame();
        s = AdvanceTimes(s, scenario, 3);
        duringActOne?.Invoke(c => s = GameEngine.Apply(s, scenario, c));
        while (s.Phase != Phase.Accusation) s = GameEngine.Apply(s, scenario, new Advance(T0));
        return s;
    }

    private static GameState Accuse(GameState s, Scenario scenario, params (Guid Seat, string Suspect)[] accusations)
    {
        foreach (var (seat, suspect) in accusations) s = GameEngine.Apply(s, scenario, new SubmitAccusation(T0, seat, suspect, "love", "knife"));
        return s;
    }

    private static GameState ToTheGoals(GameState s, Scenario scenario)
    {
        while (s.Phase != Phase.Goals) s = GameEngine.Apply(s, scenario, new Advance(T0));
        return s;
    }

    private static GoalResult Result(GameState s, Scenario scenario, Guid seat) => Assert.Single(Goals.Judge(s, scenario, s.FindPlayer(seat)!));

    [Fact]
    public void A_goal_is_plain_text_or_an_object_in_the_file_and_is_saved_as_short_as_it_can_be()
    {
        const string json = """["Dance.",{"text":"Find out.","check":"namesKiller"},{"text":"Hush.","check":"keepsSecret","about":["s1"]}]""";
        var goals = GameJson.Deserialize<List<Objective>>(json);

        Assert.Equal([("Dance.", GoalCheck.Table), ("Find out.", GoalCheck.NamesKiller), ("Hush.", GoalCheck.KeepsSecret)], goals.Select(g => (g.Text, g.Check)));
        Assert.Equal(["s1"], goals[2].About);
        Assert.Equal(json, GameJson.Serialize(goals));
        Assert.Throws<JsonException>(() => GameJson.Deserialize<List<Objective>>("""[{"text":"Find out.","check":"luck"}]"""));
    }

    [Fact]
    public void Naming_the_killer_is_decided_by_your_own_accusation()
    {
        var scenario = With("maid", Goal(GoalCheck.NamesKiller));
        var s = AtTheAccusations(scenario);
        Assert.False(Result(s, scenario, Alice).Done);
        Assert.Equal((false, "Named Mr. Butler."), (Result(Accuse(s, scenario, (Alice, "butler")), scenario, Alice).Done, Result(Accuse(s, scenario, (Alice, "butler")), scenario, Alice).Why));
        Assert.True(Result(Accuse(s, scenario, (Alice, "cook")), scenario, Alice).Done);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)] // one of two is half the room, and that's too many
    [InlineData(2, false)]
    public void The_killer_gets_away_with_it_when_fewer_than_half_of_the_others_name_them(int named, bool done)
    {
        var scenario = With("cook", Goal(GoalCheck.NotCaught));
        var s = Accuse(AtTheAccusations(scenario), scenario, (Alice, named > 0 ? "cook" : "butler"), (Cara, named > 1 ? "cook" : "maid"), (Bob, "cook"));
        Assert.Equal(done, Result(s, scenario, Bob).Done);
        Assert.Equal($"Named by {named} of the other 2.", Result(s, scenario, Bob).Why); // the killer's own bluff doesn't count
    }

    [Fact]
    public void A_secret_you_tell_loses_the_goal_and_one_you_keep_goes_to_the_table()
    {
        var scenario = With("maid", Goal(GoalCheck.KeepsSecret, "maid-s1"));
        var kept = ToTheGoals(AtTheAccusations(scenario), scenario);
        Assert.Equal((null, true), (Result(kept, scenario, Alice).Done, Result(kept, scenario, Alice).ByTable));

        var told = AtTheAccusations(scenario, apply => apply(new RevealSecret(T0, Alice, "maid-s1")));
        Assert.Equal((false, false), (Result(told, scenario, Alice).Done, Result(told, scenario, Alice).ByTable));
    }

    [Fact]
    public void Pointing_the_finger_and_protecting_somebody_look_at_what_the_others_accused()
    {
        var blame = With("maid", Goal(GoalCheck.Accused, "butler"));
        var s = Accuse(AtTheAccusations(blame), blame, (Alice, "butler"));
        Assert.Equal((false, "Nobody accused Mr. Butler."), (Result(s, blame, Alice).Done, Result(s, blame, Alice).Why)); // her own doesn't count
        s = Accuse(s, blame, (Bob, "butler"));
        Assert.Equal((true, "Bob accused Mr. Butler."), (Result(s, blame, Alice).Done, Result(s, blame, Alice).Why));

        var protect = With("maid", Goal(GoalCheck.NotAccused, "maid"));
        s = AtTheAccusations(protect);
        Assert.Equal((true, "Nobody accused them."), (Result(s, protect, Alice).Done, Result(s, protect, Alice).Why));
        Assert.Equal((false, "2 guests accused them."), (Result(Accuse(s, protect, (Bob, "maid"), (Cara, "maid")), protect, Alice).Done,
            Result(Accuse(s, protect, (Bob, "maid"), (Cara, "maid")), protect, Alice).Why));
    }

    [Fact]
    public void A_goal_about_somebody_who_never_came_goes_to_the_table()
    {
        var scenario = With("maid", Goal(GoalCheck.Accused, "guest")); // nobody plays the guest, and the narrator doesn't either
        Assert.True(Result(AtTheAccusations(scenario), scenario, Alice).ByTable);
    }

    [Fact]
    public void The_others_vote_on_the_rest_and_a_tie_goes_to_the_guest()
    {
        var scenario = Create();
        var s = ToTheGoals(AtTheAccusations(scenario), scenario); // Alice is first
        Assert.Null(Result(s, scenario, Alice).Done);

        s = GameEngine.Apply(s, scenario, new CastGoalVote(T0, Bob, Alice, 0, Done: false));
        Assert.False(Result(s, scenario, Alice).Done);
        Assert.Equal((1, 2), (ViewProjector.Stage(s, scenario, T0).Goals!.Voted, ViewProjector.Stage(s, scenario, T0).Goals!.Voters));
        s = GameEngine.Apply(s, scenario, new CastGoalVote(T0, Cara, Alice, 0, Done: true));
        Assert.True(Result(s, scenario, Alice).Done);

        // Changing your mind replaces your vote.
        s = GameEngine.Apply(s, scenario, new CastGoalVote(T0, Cara, Alice, 0, Done: false));
        Assert.Equal((false, 0, 2), (Result(s, scenario, Alice).Done, Result(s, scenario, Alice).Yes, Result(s, scenario, Alice).No));
        Assert.Equal([false], ViewProjector.Player(s, scenario, Cara, T0).GoalBallot!);
        Assert.Null(ViewProjector.Player(s, scenario, Alice, T0).GoalBallot);
    }

    [Fact]
    public void You_vote_on_the_guest_on_the_screen_and_never_on_yourself()
    {
        var scenario = With("maid", "GOAL", Goal(GoalCheck.NamesKiller));
        var s = ToTheGoals(AtTheAccusations(scenario), scenario);
        void Refused(Guid voter, Guid owner, int goal) => Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new CastGoalVote(T0, voter, owner, goal, true)));

        Refused(Alice, Alice, 0); // her own
        Refused(Bob, Cara, 0);    // not her turn yet
        Refused(Bob, Alice, 1);   // the game decided that one
        Refused(Bob, Alice, 2);   // no such goal
        Refused(Guid.NewGuid(), Alice, 0);
        s = GameEngine.Apply(s, scenario, new Advance(T0));
        Refused(Bob, Alice, 0);   // too late
    }

    [Fact]
    public void Every_goal_pulled_off_is_a_point_on_top_of_the_detective_work()
    {
        var scenario = With("maid", "GOAL", Goal(GoalCheck.NamesKiller), Goal(GoalCheck.NotAccused, "maid"));
        var s = ToTheGoals(Accuse(AtTheAccusations(scenario), scenario, (Alice, "cook"), (Cara, "maid")), scenario);
        s = GameEngine.Apply(s, scenario, new CastGoalVote(T0, Bob, Alice, 0, true));

        var alice = Scoring.Compute(s, scenario).Single(l => l.SeatId == Alice);
        Assert.Equal(Scoring.CorrectSuspect + 2, alice.Points); // named the killer, plus the vote and the killer goal; Cara accused her
        Assert.Contains("Pulled off 2 goals (+2)", alice.Breakdown);
    }

    [Fact]
    public void A_mystery_without_goals_goes_straight_to_the_awards()
    {
        var scenario = Create();
        foreach (var c in scenario.Characters) c.Private.Objectives.Clear();
        var s = AtTheAccusations(scenario);
        while (s.Phase is Phase.Accusation or Phase.Reveal) s = GameEngine.Apply(s, scenario, new Advance(T0));
        Assert.Equal(Phase.Awards, s.Phase);
    }

    [Fact]
    public void Your_own_sheet_says_how_each_goal_is_decided_and_which_secret_is_worth_keeping()
    {
        var scenario = With("maid", "Dance.", Goal(GoalCheck.KeepsSecret, "maid-s1"), Goal(GoalCheck.NotAccused, "maid", "butler"));
        var (s, _) = StartedGame();
        var dossier = ViewProjector.Player(s, scenario, Alice, T0).Dossier!;
        Assert.Equal("The table votes on this one at the end.", dossier.Objectives[0].Rule);
        Assert.Equal("You do it if no other guest accuses you or Mr. Butler.", dossier.Objectives[2].Rule);
        Assert.True(Assert.Single(dossier.Secrets).CostsGoal);
        Assert.False(ViewProjector.Player(s, scenario, Cara, T0).Dossier!.Secrets[0].CostsGoal);
    }

    [Fact]
    public void The_recap_shows_how_every_guest_s_goals_turned_out()
    {
        var scenario = With("maid", Goal(GoalCheck.NamesKiller));
        var s = Accuse(AtTheAccusations(scenario), scenario, (Alice, "cook"));
        while (s.Phase != Phase.Finished) s = GameEngine.Apply(s, scenario, new Advance(T0));
        Assert.True(Assert.Single(ViewProjector.Recap(s, scenario, T0).Cast.Single(c => c.CharacterId == "maid").Goals).Done);
    }

    /// <summary>Recaps are worked out again when somebody opens one, and the scores must still be the ones people went home with.</summary>
    [Fact]
    public void An_evening_played_before_goals_counted_keeps_its_scores()
    {
        var scenario = With("maid", Goal(GoalCheck.NamesKiller));
        var s = Accuse(AtTheAccusations(scenario), scenario, (Alice, "cook"));
        s.Phase = Phase.Finished; // how it was saved: no goals round, and no note of whom people suspected
        s.SuspicionsAfterAct.Clear();

        var recap = ViewProjector.Recap(s, scenario, T0);
        Assert.Equal(Scoring.CorrectSuspect, recap.Reveal.Scores.Single(l => l.SeatId == Alice).Points);
        Assert.Empty(recap.Cast.Single(c => c.CharacterId == "maid").Goals);
        Assert.Null(recap.Reveal.Close);
    }

    [Theory]
    [InlineData("cook", GoalCheck.NamesKiller, "", "they are the killer")]
    [InlineData("maid", GoalCheck.NotCaught, "", "aren't the killer")]
    [InlineData("maid", GoalCheck.KeepsSecret, "", "doesn't say what it's about")]
    [InlineData("maid", GoalCheck.KeepsSecret, "cook-s1", "isn't one of theirs")]
    [InlineData("maid", GoalCheck.Accused, "nobody", "isn't a character")]
    public void A_goal_the_game_cannot_decide_is_a_mistake_in_the_mystery(string character, GoalCheck check, string about, string problem)
    {
        var scenario = With(character, Goal(check, about == "" ? [] : [about]));
        Assert.Contains(ScenarioValidator.Validate(scenario), e => e.Contains(problem));
    }

    [Fact]
    public void An_AI_s_goal_about_something_that_does_not_exist_goes_to_the_table_instead()
    {
        var scenario = With("maid", Goal(GoalCheck.KeepsSecret, "made-up"), Goal(GoalCheck.KeepsSecret, "maid-s1"), Goal(GoalCheck.NotCaught));
        ScenarioValidator.RepairGoals(scenario);
        Assert.Equal([GoalCheck.Table, GoalCheck.KeepsSecret, GoalCheck.NotCaught], scenario.FindCharacter("maid")!.Private.Objectives.Select(g => g.Check));
        Assert.Single(ScenarioValidator.Validate(scenario), e => e.Contains("goal")); // an innocent who mustn't be caught is for the writer to fix
    }

    [Fact]
    public void Nobody_is_told_which_of_the_last_two_suspects_it_is()
    {
        var scenario = Create();
        var s = Accuse(AtTheAccusations(scenario), scenario, (Alice, "butler"), (Cara, "maid"), (Bob, "butler"));
        // The most accused innocent stands beside the killer to the end.
        Assert.Equal(["maid"], RevealPlan.CrossedOff(s, scenario));
    }
}
