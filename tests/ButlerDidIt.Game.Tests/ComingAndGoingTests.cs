using ButlerDidIt.Game.Engine;
using static ButlerDidIt.Game.Tests.TestScenario;

namespace ButlerDidIt.Game.Tests;

/// <summary>Real parties: somebody goes home early, somebody turns up late.</summary>
public class ComingAndGoingTests
{
    private static readonly Guid Lou = Guid.Parse("00000000-0000-0000-0000-00000000000d");

    [Fact]
    public void A_guest_who_goes_home_early_is_taken_over_by_the_narrator()
    {
        var (s, scenario) = StartedGame();
        s = AdvanceTimes(s, scenario, 3); // act 1, mingling
        s = GameEngine.Apply(s, scenario, new RemovePlayer(T0, Alice));

        Assert.Null(s.FindPlayer(Alice));
        Assert.Contains("maid", s.NpcCharacterIds);
        Assert.Null(s.DroppedClues.Single(d => d.ClueId == "c2").RecipientSeatId); // their private clue isn't lost
        Assert.True(ViewProjector.Stage(s, scenario, T0).Cast.Single(c => c.CharacterId == "maid").IsNpc);
    }

    [Fact]
    public void Nobody_is_handed_over_once_the_truth_is_out()
    {
        var (s, scenario) = StartedGame();
        while (s.Phase != Phase.Reveal) s = GameEngine.Apply(s, scenario, new Advance(T0));
        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new RemovePlayer(T0, Alice)));
    }

    [Fact]
    public void A_late_guest_takes_over_a_character_nobody_plays()
    {
        var (s, scenario) = StartedGame();
        s = AdvanceTimes(s, scenario, 3);
        s = GameEngine.Apply(s, scenario, new RemovePlayer(T0, Alice)); // the maid is the narrator's now
        Assert.True(ViewProjector.Stage(s, scenario, T0).LateGuestsWelcome); // the host is told so
        s = GameEngine.Apply(s, scenario, new AddPlayer(T0, Lou, "Lou", false, false));

        // Until they choose, they see who is free (public facts only) and nobody's secrets.
        var view = ViewProjector.Player(s, scenario, Lou, T0);
        Assert.Null(view.Dossier);
        Assert.Equal(["maid", "guest"], view.OpenCharacters.Select(c => c.CharacterId));
        var json = GameJson.Serialize(view);
        Assert.DoesNotContain("SECRET", json);
        Assert.DoesNotContain("BACKSTORY", json);

        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new ChooseCharacter(T0, Lou, "cook"))); // Bob's
        s = GameEngine.Apply(s, scenario, new ChooseCharacter(T0, Lou, "maid"));
        Assert.DoesNotContain("maid", s.NpcCharacterIds);
        Assert.Contains(s.Feed, f => f.Text.Contains("Lou"));

        view = ViewProjector.Player(s, scenario, Lou, T0);
        Assert.Equal("MAID_BACKSTORY", view.Dossier!.Backstory);
        Assert.Empty(view.OpenCharacters);
    }

    [Fact]
    public void Somebody_who_has_read_their_secrets_cannot_swap_characters()
    {
        var (s, scenario) = StartedGame();
        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new ChooseCharacter(T0, Bob, "guest")));
        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new ChooseCharacter(T0, Bob, null)));
        Assert.Empty(ViewProjector.Player(s, scenario, Bob, T0).OpenCharacters);
    }

    [Fact]
    public void The_door_closes_when_every_character_is_taken_or_the_accusations_begin()
    {
        var (s, scenario) = StartedGame();
        s = GameEngine.Apply(s, scenario, new AddPlayer(T0, Lou, "Lou", false, false)); // the one free character is theirs to take
        Assert.False(GameEngine.OpenToLatecomers(s, scenario));
        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new AddPlayer(T0, Guid.NewGuid(), "Max", false, false)));

        (s, scenario) = StartedGame();
        while (s.Phase != Phase.Accusation) s = GameEngine.Apply(s, scenario, new Advance(T0));
        Assert.False(GameEngine.OpenToLatecomers(s, scenario));
        Assert.Throws<GameRuleException>(() => GameEngine.Apply(s, scenario, new AddPlayer(T0, Lou, "Lou", false, false)));
    }

    [Fact]
    public void A_late_guest_who_never_chooses_can_still_play_detective()
    {
        var (s, scenario) = StartedGame();
        s = GameEngine.Apply(s, scenario, new AddPlayer(T0, Lou, "Lou", false, false));
        while (s.Phase != Phase.Accusation) s = GameEngine.Apply(s, scenario, new Advance(T0));
        s = GameEngine.Apply(s, scenario, new SubmitAccusation(T0, Lou, "cook", "money", "poison"));
        while (s.Phase != Phase.Finished) s = GameEngine.Apply(s, scenario, new Advance(T0));
        Assert.Equal(5, Scoring.Compute(s, scenario).Single(x => x.SeatId == Lou).Points);
        Assert.Null(ViewProjector.Recap(s, scenario, T0).Cast.SingleOrDefault(c => c.PlayedBy == "Lou"));
    }

    [Fact]
    public void The_host_is_not_left_waiting_for_somebody_who_went_home()
    {
        var (s, scenario) = StartedGame();
        while (s.Phase != Phase.Accusation) s = GameEngine.Apply(s, scenario, new Advance(T0));
        s = GameEngine.Apply(s, scenario, new SubmitAccusation(T0, Alice, "cook", "money", "poison"));
        s = GameEngine.Apply(s, scenario, new RemovePlayer(T0, Alice));
        var progress = ViewProjector.Stage(s, scenario, T0).Accusation!;
        Assert.Equal((0, 2), (progress.Submitted, progress.Total));
    }
}
