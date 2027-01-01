using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ButlerDidIt.Ai.Generation;
using ButlerDidIt.Api.Ai;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButlerDidIt.Api.Tests;

/// <summary>Hosts' own parlor decks (#164), against the Fake AI: written, edited, played and deleted; and not dealing a group the same cards twice.</summary>
public class ParlorDeckTests(FakeAiFactory app) : IClassFixture<FakeAiFactory>
{
    private ParlorDecks Ours => app.Services.GetRequiredService<ParlorCatalog>().Decks;

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private static async Task<string> RefusedAsync(HttpResponseMessage res, HttpStatusCode expected = HttpStatusCode.BadRequest)
    {
        Assert.Equal(expected, res.StatusCode);
        return JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.GetProperty("detail").GetString()!;
    }

    private static Task<HttpResponseMessage> Write(HttpClient host, string? about = "Our trip to Mexico", ContentRating rating = ContentRating.Family) =>
        host.PostAsJsonAsync("/api/parlor-decks/write", new WriteParlorDeckRequest(about, rating), GameJson.Options);

    private static async Task<Guid> WrittenAsync(HttpClient host, ContentRating rating = ContentRating.Family)
    {
        var job = await Read<GenerationJobView>(await Write(host, rating: rating));
        for (var i = 0; i < 100 && job.Status is not (GenerationStatus.Succeeded or GenerationStatus.Failed); i++)
        {
            await Task.Delay(200);
            job = await Read<GenerationJobView>(await host.GetAsync($"/api/generation/{job.Id}"));
        }
        Assert.Equal((GenerationStatus.Succeeded, "\"The Fake Vacation\" is ready."), (job.Status, job.Progress));
        return Guid.Parse(job.ScenarioId!);
    }

    private static Task<HttpResponseMessage> Evening(HttpClient host, Guid? deck = null, ContentRating rating = ContentRating.Family) =>
        host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(rating, PartyMode.SharedScreen, DeckId: deck), GameJson.Options);

    private static async Task<ParlorShelf> ShelfAsync(HttpClient host) => await Read<ParlorShelf>(await host.GetAsync("/api/parlor-decks"));

    private async Task<ParlorState> StateAsync(string code)
    {
        using var scope = app.Services.CreateScope();
        return GameJson.Deserialize<ParlorState>(await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.Where(p => p.Code == code).Select(p => p.State).SingleAsync());
    }

    /// <summary>Three guests join, and the host starts a round of Doodle Relay. Returns the phrases that were dealt.</summary>
    private async Task<List<string>> DealtAsync(HubConnection tv, string code)
    {
        for (var i = 1; i <= 3; i++) await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{code}/join", new JoinRequest($"Guest {i}")));
        await tv.InvokeAsync("ParlorStart", code, ParlorGames.DoodleRelay.Id, Pace.NoClock);
        return (await StateAsync(code)).Relay!.Pads.Select(p => p.Phrase).ToList();
    }

    private static PersonalDeck Handmade => new() { Title = "  Ours ", Rating = ContentRating.Family, DoodleRelay = [" Dad asleep on a trampoline ", ""], SlipUp = ["Trampoline"] };

    [Fact]
    public async Task The_ai_writes_a_deck_and_an_evening_deals_from_it()
    {
        var (host, cookie) = await app.RegisterHostAsync($"deck{Guid.NewGuid():N}@example.com");
        var id = await WrittenAsync(host);

        var card = Assert.Single((await ShelfAsync(host)).Decks);
        Assert.Equal((id, "The Fake Vacation", ContentRating.Family), (card.Id, card.Title, card.Rating));
        Assert.Equal(30, card.Cards["mind-the-butler"]);
        Assert.Equal((26, 14, 5, 32), (card.Cards["doodle-relay"], card.Cards["flock-together"], card.Cards["blend-in"], card.Cards["slip-up"]));
        var deck = (await Read<ParlorDeckDetail>(await host.GetAsync($"/api/parlor-decks/{id}"))).Deck;

        var party = await Read<PartyInfo>(await Evening(host, id));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var lobby = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
        Assert.Equal("The Fake Vacation", lobby.Deck);
        // Its name is all the TV gets: not one of its cards.
        var raw = (await tv.InvokeAsync<JsonElement>("WatchParty", party.Code)).ToString();
        Assert.DoesNotContain(deck.DoodleRelay.Concat(deck.FlockTogether).Concat(deck.SlipUp), raw.Contains);

        Assert.All(await DealtAsync(tv, party.Code), p => Assert.Contains(p, deck.DoodleRelay));
        // Our own decks weren't touched, so there's nothing for the next evening to avoid.
        Assert.Equal(0, (await ShelfAsync(host)).Seen);

        // Deleting the deck doesn't reach the party that's playing it.
        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync($"/api/parlor-decks/{id}")).StatusCode);
        Assert.Equal("The Fake Vacation", (await StateAsync(party.Code)).Deck!.Title);
        Assert.Empty((await ShelfAsync(host)).Decks);
        // Once the evening is over, the party no longer holds it.
        await tv.InvokeAsync("ParlorCallTime", party.Code);
        var over = await Read<PartyInfo>(await Evening(host));
        await tv.InvokeAsync("ParlorEnd", over.Code);
        Assert.Null((await StateAsync(over.Code)).Deck);
    }

    [Fact]
    public async Task What_to_write_about_is_checked_before_anything_is_spent()
    {
        var (host, _) = await app.RegisterHostAsync($"deckask{Guid.NewGuid():N}@example.com");
        Assert.Contains("1–400", await RefusedAsync(await Write(host, "   ")));
        Assert.Contains("1–400", await RefusedAsync(await Write(host, null)));
        Assert.Contains("1–400", await RefusedAsync(await Write(host, new string('x', ParlorDeckWriter.MaxAbout + 1))));
        Assert.Contains("Adults or Family", await RefusedAsync(await Write(host, rating: (ContentRating)7)));

        // One thing at a time, and nothing once the shelf is full.
        Assert.True((await Write(host)).IsSuccessStatusCode);
        Assert.Contains("already have something being written", await RefusedAsync(await Write(host), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task A_deck_can_be_written_by_hand_changed_and_deleted()
    {
        var (host, _) = await app.RegisterHostAsync($"deckhand{Guid.NewGuid():N}@example.com");
        var made = await Read<ParlorDeckDetail>(await host.PostAsJsonAsync("/api/parlor-decks", Handmade, GameJson.Options));
        Assert.Equal("Ours", made.Deck.Title);
        Assert.Equal(["Dad asleep on a trampoline"], made.Deck.DoodleRelay);

        var changed = await Read<ParlorDeckDetail>(await host.PutAsJsonAsync($"/api/parlor-decks/{made.Id}", made.Deck with { Title = "Ours, again", FlockTogether = ["Name a cousin"] }, GameJson.Options));
        Assert.Equal(("Ours, again", 1), (changed.Deck.Title, changed.Deck.FlockTogether.Count));
        Assert.Equal(GameJson.Serialize(changed), GameJson.Serialize(await Read<ParlorDeckDetail>(await host.GetAsync($"/api/parlor-decks/{made.Id}"))));
        Assert.Equal("Ours, again", Assert.Single((await ShelfAsync(host)).Decks).Title);

        // What's wrong is named, and the saved deck stays as it was.
        var problem = await RefusedAsync(await host.PutAsJsonAsync($"/api/parlor-decks/{made.Id}", made.Deck with { BlendIn = [new("Cousins", ["Ana", "Luis"])] }, GameJson.Options));
        Assert.Contains("“Cousins” needs 16 words, and has 2", problem);
        Assert.Contains("empty", await RefusedAsync(await host.PostAsJsonAsync("/api/parlor-decks", new PersonalDeck { Title = "Nothing" }, GameJson.Options)));
        Assert.Equal("Ours, again", Assert.Single((await ShelfAsync(host)).Decks).Title);

        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync($"/api/parlor-decks/{made.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.DeleteAsync($"/api/parlor-decks/{made.Id}")).StatusCode);
        Assert.Contains("one of your own decks", await RefusedAsync(await Evening(host, made.Id)));
    }

    [Fact]
    public async Task A_shelf_has_room_for_so_many_decks()
    {
        var (host, _) = await app.RegisterHostAsync($"deckfull{Guid.NewGuid():N}@example.com");
        var me = (await Read<MeResponse>(await host.GetAsync("/api/auth/me"))).Id;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < ParlorDecksOfHosts.MaxDecks; i++) db.ParlorDecks.Add(ParlorDecksOfHosts.NewRow(me, Handmade with { Title = $"Deck {i}" }, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }
        Assert.Contains("50 decks already", await RefusedAsync(await Write(host), HttpStatusCode.Conflict));
        Assert.Contains("50 decks already", await RefusedAsync(await host.PostAsJsonAsync("/api/parlor-decks", Handmade, GameJson.Options), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task The_host_changes_decks_on_the_tv_and_a_grown_up_one_never_reaches_a_family_party()
    {
        var (host, cookie) = await app.RegisterHostAsync($"deckswap{Guid.NewGuid():N}@example.com");
        var mine = (await Read<ParlorDeckDetail>(await host.PostAsJsonAsync("/api/parlor-decks", Handmade, GameJson.Options))).Id;
        var cheeky = (await Read<ParlorDeckDetail>(await host.PostAsJsonAsync("/api/parlor-decks", Handmade with { Title = "After dark", Rating = ContentRating.Mature }, GameJson.Options))).Id;

        Assert.Contains("grown-ups", await RefusedAsync(await Evening(host, cheeky)));
        Assert.Equal(ContentRating.Mature, (await Read<PartyInfo>(await Evening(host, cheeky, ContentRating.Mature))).ContentLevel);

        var party = await Read<PartyInfo>(await Evening(host));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        async Task<string?> Deck() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Deck;
        Assert.Null(await Deck());
        await tv.InvokeAsync("ParlorUseDeck", party.Code, mine);
        Assert.Equal("Ours", await Deck());
        Assert.Contains("grown-ups", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorUseDeck", party.Code, cheeky))).Message);
        Assert.Contains("one of your own decks", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorUseDeck", party.Code, Guid.NewGuid()))).Message);
        Assert.Equal("Ours", await Deck());

        // Its one phrase is dealt, and ours make up the rest.
        var dealt = await DealtAsync(tv, party.Code);
        Assert.Contains("Dad asleep on a trampoline", dealt);
        Assert.Equal(2, dealt.Count(Ours.DoodleRelay.Family.Contains));
        Assert.Contains("Finish this round first", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorUseDeck", party.Code, (Guid?)null))).Message);
    }

    [Fact]
    public async Task The_next_evening_deals_what_this_host_has_not_seen()
    {
        var (host, cookie) = await app.RegisterHostAsync($"deckseen{Guid.NewGuid():N}@example.com");
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var all = Ours.DoodleRelay.Family;

        var first = await DealtAsync(tv, (await Read<PartyInfo>(await Evening(host))).Code);
        var shelf = await ShelfAsync(host);
        Assert.Equal(3, shelf.Seen);
        Assert.Equal(Ours.CardsFor(ContentRating.Family).Union(Ours.CardsFor(ContentRating.Mature)).Count(), shelf.InAll);

        // The next party knows them, and only the ones its own shelf can deal.
        var second = await Read<PartyInfo>(await Evening(host));
        Assert.Equal(first.Order(), (await StateAsync(second.Code)).UsedPrompts.Order());
        Assert.Empty((await StateAsync((await Read<PartyInfo>(await Evening(host, rating: ContentRating.Mature))).Code)).UsedPrompts);

        // With all but three seen, those three are what's dealt.
        var me = (await Read<MeResponse>(await host.GetAsync("/api/auth/me"))).Id;
        var fresh = all.Except(first).Take(3).ToList();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SeenCards.AddRange(all.Except(fresh).Concat(["A card we've since dropped"]).Select(t => new SeenCardEntity { HostUserId = me, Text = t }));
            await db.SaveChangesAsync();
        }
        Assert.Equal(all.Count - 3, (await ShelfAsync(host)).Seen);
        Assert.Equal(fresh.Order(), (await DealtAsync(tv, (await Read<PartyInfo>(await Evening(host))).Code)).Order());
        Assert.Equal(all.Count, (await ShelfAsync(host)).Seen);

        // Another host's parties start fresh, and so do this one's once they ask.
        var (other, _) = await app.RegisterHostAsync($"deckother{Guid.NewGuid():N}@example.com");
        Assert.Equal(0, (await ShelfAsync(other)).Seen);
        Assert.Equal(HttpStatusCode.NoContent, (await host.DeleteAsync("/api/parlor-decks/seen")).StatusCode);
        Assert.Equal(0, (await ShelfAsync(host)).Seen);
        Assert.Empty((await StateAsync((await Read<PartyInfo>(await Evening(host))).Code)).UsedPrompts);
    }

    [Fact]
    public async Task Decks_are_in_the_account_s_export_and_go_with_it()
    {
        var email = $"deckgone{Guid.NewGuid():N}@example.com";
        await app.RegisterHostAsync($"first{Guid.NewGuid():N}@example.com"); // the first account is the admin, who can't be deleted
        var (host, cookie) = await app.RegisterHostAsync(email);
        var me = (await Read<MeResponse>(await host.GetAsync("/api/auth/me"))).Id;
        await Read<ParlorDeckDetail>(await host.PostAsJsonAsync("/api/parlor-decks", Handmade, GameJson.Options));
        await using (var tv = await app.ConnectAsync(cookie: cookie)) await DealtAsync(tv, (await Read<PartyInfo>(await Evening(host))).Code);

        Assert.Equal(1, (await Read<AccountView>(await host.GetAsync("/api/account"))).Library.ParlorDecks);
        var export = JsonDocument.Parse(await host.GetStringAsync("/api/account/export")).RootElement;
        Assert.Equal("Dad asleep on a trampoline", export.GetProperty("parlorDecks")[0].GetProperty("document").GetProperty("doodleRelay")[0].GetString());
        Assert.Equal(3, export.GetProperty("parlorCardsSeen").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await host.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest("password123"))).StatusCode);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.ParlorDecks.AnyAsync(d => d.OwnerUserId == me) || await db.SeenCards.AnyAsync(c => c.HostUserId == me));
    }
}

/// <summary>Without an AI: a deck by hand still works, and asking for one to be written says what's missing.</summary>
public class ParlorDeckWithoutAiTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Writing_by_hand_needs_no_ai()
    {
        var (host, _) = await app.RegisterHostAsync($"deckplain{Guid.NewGuid():N}@example.com");
        var res = await host.PostAsJsonAsync("/api/parlor-decks/write", new WriteParlorDeckRequest("Our trip", ContentRating.Family), GameJson.Options);
        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("No Storyteller AI is set up", await res.Content.ReadAsStringAsync());
        Assert.True((await host.PostAsJsonAsync("/api/parlor-decks", new PersonalDeck { Title = "Ours", SlipUp = ["Trampoline"] }, GameJson.Options)).IsSuccessStatusCode);
    }
}
