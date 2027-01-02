using ButlerDidIt.Ai;
using ButlerDidIt.Ai.Media;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Ai.Prompts;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using Microsoft.Extensions.AI;

namespace ButlerDidIt.Ai.Tests;

public class GatewayTests
{
    [Fact]
    public async Task Records_usage_for_every_call()
    {
        var ai = new TestAi();
        var reply = await ai.Gateway().CompleteAsync(AiRole.Actor, "TASK: ping", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context);

        Assert.Equal("OK", reply);
        var record = Assert.Single(ai.Usage);
        Assert.Equal(AiRole.Actor, record.Role);
        Assert.Equal(1000, record.InputTokens);
        Assert.True(record.Success);
    }

    [Fact]
    public async Task Streamed_text_is_reported_as_it_grows_and_a_failing_callback_does_not_break_the_call()
    {
        var ai = new TestAi();
        var seen = new List<string>();
        var reply = await ai.Gateway().CompleteAsync(AiRole.Inspector, $"TASK: {InspectorPrompts.HintTask}", [new ChatMessage(ChatRole.User, "hint?")], TestAi.Context,
            onText: text =>
            {
                seen.Add(text);
                if (seen.Count == 2) throw new InvalidOperationException("the screen went away");
                return Task.CompletedTask;
            });

        Assert.True(seen.Count > 2, "one report per streamed piece");
        Assert.All(seen.Zip(seen.Skip(1)), pair => Assert.StartsWith(pair.First, pair.Second));
        Assert.Equal(reply, seen[^1].Trim());
        Assert.Equal(1000, Assert.Single(ai.Usage).InputTokens); // usage survives streaming
    }

    [Fact]
    public async Task Budget_is_checked_before_calling()
    {
        var ai = new TestAi { OverBudget = true };
        await Assert.ThrowsAsync<AiBudgetExceededException>(() =>
            ai.Gateway().CompleteAsync(AiRole.Actor, "x", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context));
        Assert.Empty(ai.Usage); // nothing was spent
    }

    [Fact]
    public async Task Unconfigured_role_gives_a_friendly_error()
    {
        var ai = new TestAi { Configured = false };
        var ex = await Assert.ThrowsAsync<AiUnavailableException>(() =>
            ai.Gateway().CompleteAsync(AiRole.Storyteller, "x", [], TestAi.Context));
        Assert.Contains("Admin", ex.Message);
    }

    [Theory]
    [InlineData(400, 4_400)] // a guest's answer: short, but the model may think for a while first
    [InlineData(12_000, 24_000)]
    [InlineData(32_000, 48_000)] // a whole mystery
    public void Thinking_gets_room_of_its_own_on_top_of_the_answer(int answer, int limit)
    {
        var role = new AiRoleSettings(AiRole.Actor, new AiProviderSettings(Guid.Empty, "Claude", AiProviderKind.Anthropic, null, "k"), "m", null, null);
        Assert.Equal(limit, AiGateway.BuildOptions(role, answer, jsonOutput: false).MaxOutputTokens);
        // The admin's own limit still wins.
        Assert.Equal(1_000, AiGateway.BuildOptions(role with { MaxOutputTokens = 1_000 }, answer, jsonOutput: false).MaxOutputTokens);
    }

    [Theory]
    [InlineData("I was in the pantry. \"Alone!\" I heard a cra", "I was in the pantry. \"Alone!\"")]
    [InlineData("Was I? Yes… and then the li", "Was I? Yes…")]
    public async Task An_answer_cut_off_by_the_limit_ends_at_its_last_whole_sentence(string reply, string shown)
    {
        var ai = new TestAi { Client = new ScriptedChatClient(reply) { FinishReason = ChatFinishReason.Length } };
        Assert.Equal(shown, await ai.Gateway().CompleteAsync(AiRole.Actor, "x", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context));
        var usage = Assert.Single(ai.Usage);
        Assert.True(usage.Success); // its tokens were paid for, so they count towards the budget
        Assert.Contains("Cut off", usage.Error);
    }

    [Theory]
    [InlineData("", false)] // all of it went on thinking
    [InlineData("I was in the", false)]
    [InlineData("{\"title\": \"Death at the.", true)]
    public async Task An_answer_cut_off_before_it_says_anything_useful_is_a_clear_failure(string reply, bool json)
    {
        var ai = new TestAi { Client = new ScriptedChatClient(reply) { FinishReason = ChatFinishReason.Length } };
        var error = await Assert.ThrowsAsync<AiCallFailedException>(() =>
            ai.Gateway().CompleteAsync(AiRole.Actor, "x", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context, jsonOutput: json));
        Assert.Contains("ran out of room", error.Message);
    }

    [Fact]
    public async Task A_service_that_hangs_is_given_up_on_and_counts_as_an_ai_failure()
    {
        // Not as a cancellation: background workers take that to mean the server is shutting down, and stop.
        var ai = new TestAi { Client = new HangingChatClient() };
        var error = await Assert.ThrowsAsync<AiCallFailedException>(() =>
            ai.Gateway().CompleteAsync(AiRole.Actor, "x", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context, timeout: TimeSpan.FromMilliseconds(50)));
        Assert.Contains("took too long", error.Message);
        Assert.False(Assert.Single(ai.Usage).Success);
    }

    [Fact]
    public async Task A_caller_who_goes_away_still_cancels_the_call()
    {
        var ai = new TestAi { Client = new HangingChatClient() };
        using var gone = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ai.Gateway().CompleteAsync(AiRole.Actor, "x", [new ChatMessage(ChatRole.User, "hi")], TestAi.Context, ct: gone.Token, timeout: TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void Json_is_extracted_from_chatty_replies()
    {
        var parsed = JsonExtraction.Parse<Dictionary<string, int>>("Sure! Here it is:\n```json\n{\"a\": 1}\n```\nEnjoy.");
        Assert.Equal(1, parsed["a"]);
        Assert.Throws<AiCallFailedException>(() => JsonExtraction.Parse<Dictionary<string, int>>("no json here"));
    }

    [Fact]
    public void Cost_is_computed_per_million_tokens()
    {
        var price = new AiModelPrice(5m, 25m); // e.g. Claude Opus 5
        Assert.Equal(0.0075m, price.Cost(1000, 100));
        Assert.Equal(0m, new AiModelPrice(0, 0).Cost(1_000_000, 1_000_000)); // Ollama
    }
}

public class GeneratorTests
{
    private static GenerationRequest Request(ContentRating rating = ContentRating.Family) =>
        new(TestAi.Theme, Players: 4, rating, MysteryLength.Short, Twist: "a missing parrot");

    [Fact]
    public async Task Fake_provider_produces_a_valid_scenario_for_the_theme()
    {
        var ai = new TestAi();
        var progress = new List<string>();
        var result = await new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, new SyncProgress(progress), CancellationToken.None);

        var s = result.Scenario;
        Assert.Empty(ScenarioValidator.Validate(s));
        Assert.Equal("speakeasy", s.ThemeSlug);
        Assert.StartsWith("ai-speakeasy-", s.Id);
        Assert.Equal(ContentRating.Family, s.ContentRating);
        Assert.NotEmpty(progress);
        Assert.Contains(ai.Usage, u => u.Context.Purpose == "blind-solve");
    }

    [Fact]
    public async Task Validation_errors_are_sent_back_and_fixed()
    {
        var good = new StreamReader(typeof(MysteryGenerator).Assembly.GetManifestResourceStream("ButlerDidIt.Ai.Fake.FakeScenario.json")!).ReadToEnd();
        var broken = good.Replace("\"murdererId\": \"colonel\"", "\"murdererId\": \"nobody\"");
        var client = new ScriptedChatClient("{\"title\":\"x\"}", broken, good, "{\"suspectId\":\"colonel\"}");
        var ai = new TestAi { Client = client };

        var result = await new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, null, CancellationToken.None);

        Assert.Equal("colonel", result.Scenario.Solution.MurdererId);
        // The repair request quoted the validator's complaint back to the model.
        var repair = client.Calls[2].Last().Text;
        Assert.Contains("nobody", repair);
    }

    /// <summary>The goals a model writes are checked like everything else, but a made-up id isn't worth a second call (#184).</summary>
    [Fact]
    public async Task A_goal_about_a_secret_that_does_not_exist_goes_to_the_table_without_a_repair()
    {
        var good = new StreamReader(typeof(MysteryGenerator).Assembly.GetManifestResourceStream("ButlerDidIt.Ai.Fake.FakeScenario.json")!).ReadToEnd();
        var client = new ScriptedChatClient("{\"title\":\"x\"}", good.Replace("\"about\": [\"niece-will\"]", "\"about\": [\"made-up\"]"), "{\"suspectId\":\"colonel\"}");
        var ai = new TestAi { Client = client };

        var result = await new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, null, CancellationToken.None);

        Assert.Equal(3, client.Calls.Count); // the outline, the mystery and the test player: nothing was sent back
        Assert.Contains("keepsSecret", string.Join("\n", client.Calls[1].Select(m => m.Text))); // and the writer was told how goals work
        var goals = result.Scenario.Characters.SelectMany(c => c.Private.Objectives).ToList();
        Assert.Equal(GoalCheck.Table, goals.Single(g => g.Text == "Hide that you read the will.").Check);
        Assert.Contains(goals, g => g.Check == GoalCheck.NotCaught);
    }

    [Fact]
    public async Task Gives_up_cleanly_after_repeated_failures()
    {
        var ai = new TestAi { Client = new ScriptedChatClient("{\"title\":\"x\"}", "not json at all") };
        await Assert.ThrowsAsync<AiCallFailedException>(() =>
            new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, null, CancellationToken.None));
    }

    [Fact]
    public async Task Unsolvable_mysteries_get_one_strengthening_pass_then_a_warning()
    {
        var good = new StreamReader(typeof(MysteryGenerator).Assembly.GetManifestResourceStream("ButlerDidIt.Ai.Fake.FakeScenario.json")!).ReadToEnd();
        var wrongGuess = "{\"suspectId\":\"gardener\"}";
        var client = new ScriptedChatClient("{\"title\":\"x\"}", good, wrongGuess, good, wrongGuess);
        var ai = new TestAi { Client = client };

        var result = await new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, null, CancellationToken.None);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public async Task A_mystery_nobody_could_test_is_kept_but_says_so()
    {
        var good = new StreamReader(typeof(MysteryGenerator).Assembly.GetManifestResourceStream("ButlerDidIt.Ai.Fake.FakeScenario.json")!).ReadToEnd();
        var ai = new TestAi { Client = new ScriptedChatClient("{\"title\":\"x\"}", good, "I'd rather not say.") };

        var result = await new MysteryGenerator(ai.Gateway()).GenerateAsync(Request(), TestAi.Context, null, CancellationToken.None);
        Assert.Equal([BlindSolver.Untested], result.Warnings);
    }

    private sealed class SyncProgress(List<string> sink) : IProgress<string>
    {
        public void Report(string value) => sink.Add(value);
    }
}

public class PromptTests
{
    private static Scenario Blackwood()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "content"))) dir = dir.Parent;
        return ContentLibrary.Load(Path.Combine(dir!.FullName, "content")).SelectMany(t => t.Scenarios).Single(s => s.Id == "death-at-blackwood-manor");
    }

    /// <summary>A started game where nobody plays anyone except one guest as Violet, so the rest are NPCs.</summary>
    private static GameState GameWithNpcs(Scenario scenario)
    {
        var now = DateTimeOffset.UtcNow;
        var seat = Guid.NewGuid();
        var s = GameEngine.NewGame();
        s = GameEngine.Apply(s, scenario, new AddPlayer(now, seat, "Alice", true, false));
        s = GameEngine.Apply(s, scenario, new AddPlayer(now, Guid.NewGuid(), "Bob", false, false));
        s = GameEngine.Apply(s, scenario, new AddPlayer(now, Guid.NewGuid(), "Cara", false, false));
        s = GameEngine.Apply(s, scenario, new ChooseCharacter(now, seat, "violet"));
        s = GameEngine.Apply(s, scenario, new StartGame(now));
        return s;
    }

    [Fact]
    public void Innocent_npc_prompt_contains_no_solution_or_other_secrets()
    {
        var scenario = Blackwood();
        var state = GameWithNpcs(scenario);
        var (system, conversation) = NpcPrompt.Build(scenario, state, "hargrove", "Alice", "Where were you?", ContentRating.Mature);
        var all = system + string.Join("\n", conversation.Select(m => m.Text));

        Assert.Contains("half-brother", all); // his own secret
        Assert.DoesNotContain("YOU ARE THE MURDERER", all);
        Assert.DoesNotContain("never confess", all, StringComparison.OrdinalIgnoreCase);
        foreach (var paragraph in scenario.Solution.Explanation) Assert.DoesNotContain(paragraph, all);
        foreach (var other in scenario.Characters.Where(c => c.Id != "hargrove"))
        {
            Assert.DoesNotContain(other.Private.Backstory, all);
            foreach (var secret in other.Private.Secrets) Assert.DoesNotContain(secret.Text, all);
        }
        // Clues that haven't dropped yet aren't mentioned either.
        foreach (var clue in scenario.Clues) Assert.DoesNotContain(clue.Text, all);
    }

    [Fact]
    public void Murderer_npc_is_told_to_never_confess()
    {
        var scenario = Blackwood();
        var (system, _) = NpcPrompt.Build(scenario, GameWithNpcs(scenario), "finch", "Alice", "Did you do it?", ContentRating.Mature);
        Assert.Contains("Never confess", system);
    }

    [Fact]
    public void Npc_secrets_unlock_with_the_acts()
    {
        var scenario = Blackwood();
        var (system, _) = NpcPrompt.Build(scenario, GameWithNpcs(scenario), "hargrove", "Alice", "?", ContentRating.Mature);
        var act2Secret = scenario.FindCharacter("hargrove")!.Private.Secrets.Single(x => x.UnlockAct == 2).Text;
        Assert.DoesNotContain(act2Secret, system);
    }

    [Fact]
    public void The_hosts_tone_changes_how_the_ai_speaks_within_the_mysterys_rating()
    {
        var scenario = Blackwood();
        string Prompt(ContentRating level, Tone tone) => NpcPrompt.Build(scenario, GameWithNpcs(scenario), "hargrove", "Alice", "?", level, tone).System;

        Assert.Contains("drinking", Prompt(ContentRating.Mature, Tone.Standard));
        Assert.Contains("PG-13", Prompt(ContentRating.Mature, Tone.Clean));
        Assert.DoesNotContain("drinking", Prompt(ContentRating.Mature, Tone.Clean));
        Assert.Contains("silly and funny", Prompt(ContentRating.Family, Tone.Playful));
        Assert.Contains("family-friendly", Prompt(ContentRating.Family, Tone.Playful));
        // "Clean" can't loosen a Family mystery: it stays family-friendly.
        Assert.Contains("family-friendly", Prompt(ContentRating.Family, Tone.Clean));
    }

    [Fact]
    public void Hint_safety_catches_any_part_of_the_killers_name()
    {
        var finch = Blackwood().FindCharacter("finch")!;
        Assert.True(HintSafety.MentionsCharacter("Watch the doctor Finch closely", finch));
        Assert.True(HintSafety.MentionsCharacter("Cornelius seems nervous", finch));
        Assert.False(HintSafety.MentionsCharacter("Look at the port glass again", finch));
        Assert.False(HintSafety.MentionsCharacter("Dr. Watson would check the clock", finch)); // titles don't count
    }

    [Fact]
    public void Verdict_prompt_numbers_every_player()
    {
        var scenario = Blackwood();
        var state = GameWithNpcs(scenario);
        var (system, seats) = InspectorPrompts.Verdicts(scenario, state, ContentRating.Mature);
        Assert.Equal(3, seats.Count);
        Assert.Contains("3. Cara", system);
    }
}

public class MediaPlanTests
{
    private static Scenario Load(string id)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "content"))) dir = dir.Parent;
        return ContentLibrary.Load(Path.Combine(dir!.FullName, "content")).SelectMany(t => t.Scenarios).Single(s => s.Id == id);
    }

    [Fact]
    public void Every_clue_gets_a_picture_drawn_from_its_title_alone()
    {
        var s = Load("death-at-blackwood-manor");
        var plan = MediaPlan.For(s, TestAi.Theme, voices: false, images: true);

        foreach (var clue in s.Clues)
        {
            var item = Assert.Single(plan, i => i.Key == MediaOverlay.ClueImage(clue.Id, clue.Title));
            Assert.Equal(AiRole.Illustrator, item.Role);
            Assert.Contains(clue.Title, item.Text);
            // Nothing from the clue's text: it can differ between versions and give the game away.
            Assert.DoesNotContain(clue.Text[..Math.Min(40, clue.Text.Length)], item.Text);
        }
        Assert.DoesNotContain(plan, i => i.Key.StartsWith("clue/", StringComparison.Ordinal) && i.Text.Contains(s.FindCharacter(s.Solution.MurdererId)!.Name));
        Assert.DoesNotContain(MediaPlan.For(s, TestAi.Theme, voices: true, images: false), i => i.Key.StartsWith("clue/", StringComparison.Ordinal));
    }

    [Fact]
    public void Renaming_a_clue_changes_its_picture_key()
    {
        Assert.Equal(MediaOverlay.ClueImage("c1", "Muddy boots"), MediaOverlay.ClueImage("c1", " Muddy boots "));
        Assert.NotEqual(MediaOverlay.ClueImage("c1", "Muddy boots"), MediaOverlay.ClueImage("c1", "Clean boots"));
        Assert.NotEqual(MediaOverlay.ClueImage("c1", "Muddy boots"), MediaOverlay.ClueImage("c2", "Muddy boots"));
    }
}

public class ImageSizeTests
{
    [Theory]
    [InlineData("dall-e-3", ImageShape.Portrait, 1024, 1792)]
    [InlineData("dall-e-3", ImageShape.Landscape, 1792, 1024)]
    [InlineData("dall-e-2", ImageShape.Portrait, 1024, 1024)]
    [InlineData("gpt-image-1", ImageShape.Portrait, 1024, 1536)]
    [InlineData("gpt-image-1-mini", ImageShape.Landscape, 1536, 1024)]
    public void Each_model_gets_a_size_it_accepts(string model, ImageShape shape, int width, int height) =>
        Assert.Equal((width, height), ImageSizes.For(model, shape));
}
