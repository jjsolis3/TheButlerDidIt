using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Game.Tests;

/// <summary>Loads the real /content folder so a broken scenario file fails CI, not a party.</summary>
public class ContentTests
{
    private static string ContentRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "content", "themes"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("content/ not found"), "content");
    }

    [Fact]
    public void All_content_loads_and_validates()
    {
        var themes = ContentLibrary.Load(ContentRoot());
        Assert.True(themes.Count >= 9);
        Assert.Contains(themes, t => t.Theme.Slug == "the-butler-did-it" && t.Scenarios.Count >= 1);
        Assert.Equal(themes.Count, themes.Select(t => t.Theme.Slug).Distinct().Count());
    }

    [Fact]
    public void The_Halloween_filter_finds_the_four_Halloween_themes_and_nothing_else()
    {
        var halloween = ContentLibrary.Load(ContentRoot())
            .Where(t => t.Theme.Seasons.Contains("halloween"))
            .Select(t => t.Theme.Slug)
            .Order();
        Assert.Equal(["camp-blackwater", "hollow-hill-house", "hollowmere", "hotel-mortimer"], halloween);
    }

    /// <summary>Every hand-written mystery, by id, for the theory below. New files are picked up automatically.</summary>
    public static TheoryData<string> ScenarioIds()
    {
        var data = new TheoryData<string>();
        foreach (var s in ContentLibrary.Load(ContentRoot()).SelectMany(t => t.Scenarios)) data.Add(s.Id);
        return data;
    }

    private static Scenario Load(string id) => ContentLibrary.Load(ContentRoot()).SelectMany(t => t.Scenarios).Single(s => s.Id == id);

    [Theory]
    [MemberData(nameof(ScenarioIds))]
    public void Every_mystery_plays_from_start_to_finish_with_minimum_players(string id)
    {
        var scenario = Load(id);
        var now = TestScenario.T0;
        var seats = Enumerable.Range(1, scenario.MinPlayers).Select(_ => Guid.NewGuid()).ToList();

        var s = GameEngine.NewGame();
        foreach (var (seat, i) in seats.Select((x, i) => (x, i)))
        {
            s = GameEngine.Apply(s, scenario, new AddPlayer(now, seat, $"Player {i + 1}", i == 0, false));
        }
        s = GameEngine.Apply(s, scenario, new StartGame(now));

        // Every required character is present, either played or as an NPC.
        var inPlay = GameEngine.CharactersInPlay(s, scenario).Select(c => c.Id).ToHashSet();
        Assert.All(scenario.Characters.Where(c => c.Required), c => Assert.Contains(c.Id, inPlay));

        while (s.Phase != Phase.Finished)
        {
            s = GameEngine.Apply(s, scenario, new Advance(now));
            // Views must build in every phase for every seat.
            ViewProjector.Stage(s, scenario, now);
            foreach (var seat in seats) ViewProjector.Player(s, scenario, seat, now);
        }

        Assert.Equal(scenario.Clues.Count, s.DroppedClues.Count);
        ViewProjector.Recap(s, scenario, now);
    }

    /// <summary>Three goals each, so nobody has more points to win than anybody else, and a killer who must get away with it (#184).</summary>
    [Theory]
    [MemberData(nameof(ScenarioIds))]
    public void Everybody_has_three_goals_and_the_killer_s_first_is_not_to_be_caught(string id)
    {
        var scenario = Load(id);
        Assert.All(scenario.Characters, c => Assert.True(c.Private.Objectives.Count == 3, $"{c.Id} has {c.Private.Objectives.Count} goals."));
        Assert.Equal(GoalCheck.NotCaught, scenario.FindCharacter(scenario.Solution.MurdererId)!.Private.Objectives[0].Check);
        // The table gets something to vote on for most of the cast: that's where the goals round is fun.
        Assert.True(scenario.Characters.Count(c => c.Private.Objectives.Any(g => g.Check is GoalCheck.Table or GoalCheck.KeepsSecret)) >= 6);
    }

    [Fact]
    public void There_is_a_hand_written_mystery_on_both_the_family_and_the_adult_shelf()
    {
        var all = ContentLibrary.Load(ContentRoot()).SelectMany(t => t.Scenarios).ToList();
        Assert.Contains(all, s => s.ContentRating == ContentRating.Family);
        Assert.Contains(all, s => s.ContentRating == ContentRating.Mature);
    }

    [Fact]
    public void Every_version_of_a_story_has_a_different_killer_in_the_same_setting_with_the_same_cast()
    {
        var all = ContentLibrary.Load(ContentRoot()).SelectMany(t => t.Scenarios).ToList();
        foreach (var story in all.Where(s => s.VariantOf is null))
        {
            var versions = all.Where(s => s.Id == story.Id || s.VariantOf == story.Id).ToList();
            Assert.Equal(versions.Count, versions.Select(v => v.Solution.MurdererId).Distinct().Count());
            Assert.All(versions, v =>
            {
                Assert.Equal(story.Title, v.Title);
                Assert.Equal(story.Setting.Place, v.Setting.Place);
                Assert.Equal(story.Victim.Name, v.Victim.Name);
                Assert.Equal(story.Characters.Select(c => c.Name), v.Characters.Select(c => c.Name));
                Assert.Equal(story.ContentRating, v.ContentRating);
            });
        }
    }

    [Theory]
    [MemberData(nameof(ScenarioIds))]
    public void Family_mysteries_never_mention_alcohol(string id)
    {
        var scenario = Load(id);
        if (scenario.ContentRating != ContentRating.Family) return;
        // The rule itself lives in ScenarioValidator, so AI and editor text is held to it too.
        Assert.Empty(ScenarioValidator.AlcoholWordsIn(scenario));
    }
}
