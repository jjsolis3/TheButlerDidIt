using System.Text.Json.Nodes;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Decks;
using Microsoft.Extensions.AI;

namespace ButlerDidIt.Ai.Tests;

/// <summary>A host's own deck, written by the AI (#164): what it's asked, what's kept, and what happens when it writes too little.</summary>
public class ParlorDeckWriterTests
{
    private static readonly ParlorDeckRequest Request = new("Our trip to Mexico. Dad lost the keys.", ContentRating.Family);

    private static string FakeDeck() =>
        new StreamReader(typeof(ParlorDeckWriter).Assembly.GetManifestResourceStream("ButlerDidIt.Ai.Fake.FakeParlorDeck.json")!).ReadToEnd();

    private static string Edit(Action<JsonObject> change)
    {
        var node = JsonNode.Parse(FakeDeck())!.AsObject();
        change(node);
        return node.ToJsonString();
    }

    private static Task<ParlorDeckResult> Write(TestAi ai, ParlorDeckRequest? request = null) =>
        new ParlorDeckWriter(ai.Gateway()).WriteAsync(request ?? Request, TestAi.Context, null, CancellationToken.None);

    [Fact]
    public async Task One_call_writes_a_deck_for_every_game()
    {
        var ai = new TestAi();
        var (deck, warnings) = await Write(ai);

        Assert.Equal(("The Fake Vacation", ContentRating.Family), (deck.Title, deck.Rating));
        Assert.Empty(deck.Problems());
        Assert.Empty(warnings);
        // Nothing was lost in tidying, so the canned deck is as long as a real one should be.
        Assert.Equal(GameJson.Deserialize<PersonalDeck>(FakeDeck()).Count, deck.Count);
        var use = Assert.Single(ai.Usage);
        Assert.Equal((AiRole.Storyteller, "generate-parlor-deck", "host-1"), (use.Role, use.Context.Purpose, use.Context.HostUserId));
    }

    [Fact]
    public async Task The_host_s_words_and_the_shelf_reach_the_writer()
    {
        var client = new ScriptedChatClient(FakeDeck());
        await Write(new TestAi { Client = client });
        var (system, user) = (client.Calls[0][0].Text, client.Calls[0][1].Text);
        Assert.StartsWith($"TASK: {ParlorDeckWriter.WriteTask}", user);
        Assert.Contains("Our trip to Mexico. Dad lost the keys.", user);
        Assert.Contains("Children are playing", system);
        Assert.DoesNotContain("office gossip", system);

        client = new ScriptedChatClient(FakeDeck());
        var (deck, _) = await Write(new TestAi { Client = client }, Request with { ContentRating = ContentRating.Mature });
        Assert.Contains("office gossip", client.Calls[0][0].Text);
        Assert.Equal(ContentRating.Mature, deck.Rating);
    }

    [Fact]
    public async Task A_few_bad_cards_are_dropped_without_asking_again()
    {
        var client = new ScriptedChatClient(Edit(d =>
        {
            d["rating"] = "mature"; // the host chose Family, whatever the model says
            d["doodleRelay"]!.AsArray().Add("Uncle Bob's beer fountain");
            d["mindTheButler"]!.AsArray().Add("Beaches"); // "Beach" is there already
            d["slipUp"]!.AsArray().Add("A phrase that goes on for much longer than thirty characters");
            d["blendIn"]!.AsArray().Add(JsonNode.Parse("""{"topic":"Too few","words":["Taco"]}"""));
        }));
        var (deck, warnings) = await Write(new TestAi { Client = client });
        Assert.Single(client.Calls);
        Assert.Empty(warnings);
        Assert.Equal((ContentRating.Family, GameJson.Deserialize<PersonalDeck>(FakeDeck()).Count), (deck.Rating, deck.Count));
    }

    [Fact]
    public async Task Only_what_is_missing_is_asked_for_again_and_the_good_cards_stay()
    {
        var first = Edit(d =>
        {
            var boards = d["blendIn"]!.AsArray();
            while (boards.Count > 1) boards.RemoveAt(1);
        });
        // The second answer repeats the board that was kept, and brings four new ones.
        var second = """{"title":"Another name","blendIn":""" + JsonNode.Parse(FakeDeck())!["blendIn"]!.ToJsonString() + "}";
        var client = new ScriptedChatClient(first, second);
        var ai = new TestAi { Client = client };
        var (deck, warnings) = await Write(ai);

        Assert.Equal(2, client.Calls.Count);
        var asked = client.Calls[1].Last().Text;
        Assert.StartsWith($"TASK: {ParlorDeckWriter.WriteTask}", asked);
        Assert.Contains("\"blendIn\": 7 more boards", asked);
        Assert.DoesNotContain("doodleRelay", asked);
        Assert.Equal(ChatRole.Assistant, client.Calls[1][^2].Role); // it sees what it wrote before
        Assert.Equal(("The Fake Vacation", 5), (deck.Title, deck.BlendIn.Count));
        Assert.Equal(GameJson.Deserialize<PersonalDeck>(FakeDeck()).Count, deck.Count);
        Assert.Empty(warnings);
        Assert.Equal(["generate-parlor-deck", "repair-parlor-deck"], ai.Usage.Select(u => u.Context.Purpose));
    }

    [Fact]
    public async Task A_deck_that_stays_short_is_still_a_deck()
    {
        var little = """{"title":"","doodleRelay":["Dad looking for the keys"],"flockTogether":[],"blendIn":[],"slipUp":["Lost keys"]}""";
        var client = new ScriptedChatClient(little);
        var (deck, warnings) = await Write(new TestAi { Client = client });
        Assert.Equal(1 + ParlorDeckWriter.MaxRepairs, client.Calls.Count);
        Assert.Equal(("Our trip to Mexico. Dad lost the keys.", 2), (deck.Title, deck.Count)); // no name came back, so the host's words are its name
        Assert.Empty(deck.Problems());
        Assert.Equal(10, warnings.Count);
        Assert.Contains(warnings, w => w.Contains($"{ParlorGames.BlendIn.Title} got no cards"));
        Assert.Contains(warnings, w => w.Contains($"{ParlorGames.SlipUp.Title} got only 1"));
    }

    [Fact]
    public async Task Nothing_usable_is_an_honest_failure()
    {
        var client = new ScriptedChatClient("Sorry, here are some ideas!", """{"title":"Empty"}""", "[1,2,3]");
        var ex = await Assert.ThrowsAsync<AiCallFailedException>(() => Write(new TestAi { Client = client }));
        Assert.Contains("couldn't write a usable deck", ex.Message);
        Assert.Equal(3, client.Calls.Count);
        Assert.Contains("Write the whole deck again", client.Calls[1].Last().Text);
    }

    [Fact]
    public async Task Over_budget_stops_before_the_first_call_and_keeps_what_there_is_after_it()
    {
        await Assert.ThrowsAsync<AiBudgetExceededException>(() => Write(new TestAi { OverBudget = true }));

        var ai = new TestAi();
        var client = new OutOfMoney(ai, """{"title":"Half a deck","slipUp":["Lost keys"]}""");
        ai.Client = client;
        var (deck, warnings) = await Write(ai);
        Assert.Equal(("Half a deck", 1, 10), (deck.Title, deck.Count, warnings.Count));
    }

    /// <summary>Answers once, and that answer uses up the month's budget.</summary>
    private sealed class OutOfMoney(TestAi ai, string reply) : IChatClient
    {
        private readonly ScriptedChatClient _inner = new(reply);
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) => _inner.GetResponseAsync(messages, options, cancellationToken);
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            ai.OverBudget = true;
            return _inner.GetStreamingResponseAsync(messages, options, cancellationToken);
        }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
