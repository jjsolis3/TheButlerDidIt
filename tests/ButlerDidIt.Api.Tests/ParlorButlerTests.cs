using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButlerDidIt.Api.Tests;

/// <summary>The butler, the AI host of a parlor evening (#168), with the Fake AI.</summary>
public class ParlorButlerTests(FakeAiFactory app) : IClassFixture<FakeAiFactory>
{
    private sealed record Evening(HttpClient Client, HubConnection Tv, string Code, Guid PartyId, List<SeatResponse> Seats, ConcurrentQueue<ParlorStageView> Pushed) : IAsyncDisposable
    {
        public Task<ParlorStageView> StageAsync() => Tv.InvokeAsync<ParlorStageView>("WatchParty", Code);
        public ValueTask DisposeAsync() => Tv.DisposeAsync();
    }

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private static async Task<Evening> EveningAsync(ApiFactory app, bool useAi)
    {
        var (client, cookie) = await app.RegisterHostAsync($"butler-{Guid.NewGuid():N}@example.com");
        var party = await Read<PartyInfo>(await client.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Mature, PartyMode.SharedScreen, UseAi: useAi), GameJson.Options));
        var seats = new List<SeatResponse>();
        foreach (var name in new[] { "Ada", "Ben" }) seats.Add(await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest(name))));
        var tv = await app.ConnectAsync(cookie: cookie);
        var pushed = new ConcurrentQueue<ParlorStageView>();
        tv.On<ParlorStageView>("stage", pushed.Enqueue);
        await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
        using var scope = app.Services.CreateScope();
        var id = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.Where(p => p.Code == party.Code).Select(p => p.Id).SingleAsync();
        return new(client, tv, party.Code, id, seats, pushed);
    }

    private static async Task<HostLineView> LineAsync(Evening e, string about)
    {
        for (var i = 0; i < 100; i++)
        {
            if ((await e.StageAsync()).AiHost?.Line is { } line && line.Text.Contains(about)) return line;
            await Task.Delay(100);
        }
        throw new Xunit.Sdk.XunitException($"The butler said nothing about the {about}.");
    }

    private ParlorState StateOf(ApiFactory from, string code)
    {
        using var scope = from.Services.CreateScope();
        return GameJson.Deserialize<ParlorState>(scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.AsNoTracking().Single(p => p.Code == code).State);
    }

    /// <summary>A whole game of Blackjack where nobody takes a card: everyone bets, stands, and sees the next hand dealt.</summary>
    private static async Task PlayBlackjackAsync(ApiFactory app, Evening e)
    {
        var phones = new List<HubConnection>();
        foreach (var seat in e.Seats) phones.Add(await app.ConnectAsync(seat.Token));
        for (var i = 0; i < 200; i++)
        {
            var stage = await e.StageAsync();
            if (stage.BetweenRounds) break;
            var (round, hand) = (stage.Round, stage.Blackjack!.Hand);
            if (stage.Blackjack.Stage == BlackjackStage.Settled) await e.Tv.InvokeAsync("HostNextHand", e.Code, round, hand);
            else
                foreach (var phone in phones)
                {
                    if (stage.Blackjack.Stage == BlackjackStage.Betting) await phone.InvokeAsync("BlackjackBet", round, hand, 10);
                    else if ((await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Turn is { Step: var step, Moves.Count: > 0 }) await phone.InvokeAsync("BlackjackPlay", round, hand, step, BlackjackMove.Stand);
                }
        }
        foreach (var phone in phones) await phone.DisposeAsync();
        Assert.True((await e.StageAsync()).BetweenRounds);
    }

    [Fact]
    public async Task It_opens_a_round_reads_the_result_and_says_good_night_out_loud()
    {
        await using var e = await EveningAsync(app, useAi: true);
        Assert.Null((await e.StageAsync()).AiHost!.Line);

        await e.Tv.InvokeAsync("ParlorStart", e.Code, ParlorGames.Blackjack.Id, Pace.NoClock);
        // Without the quotation marks the (fake) AI put around it.
        Assert.Equal("Fake butler line for Opening: how splendid, I'm sure.", (await LineAsync(e, "Opening")).Text);
        await PlayBlackjackAsync(app, e);
        await LineAsync(e, "Result");
        await e.Tv.InvokeAsync("ParlorEnd", e.Code);
        var goodbye = await LineAsync(e, "Farewell");

        // Each time the words and the voice arrived together (#132), and the round was never held up for them.
        var heard = e.Pushed.Select(v => v.AiHost?.Line).OfType<HostLineView>().ToList();
        Assert.Equal(3, heard.Select(l => l.Id).Distinct().Count());
        Assert.All(heard, l => Assert.NotNull(l.AudioUrl));
        Assert.Contains(e.Pushed, v => v is { Phase: ParlorPhase.Playing, BetweenRounds: false, AiHost.Line: null });
        Assert.Equal(HttpStatusCode.OK, (await app.CreateClient().GetAsync(goodbye.AudioUrl)).StatusCode);

        using var scope = app.Services.CreateScope();
        var usage = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AiUsage.Where(u => u.PartyId == e.PartyId).Select(u => u.Purpose).ToListAsync();
        Assert.Equal((3, 3), (usage.Count(p => p == "parlor-host"), usage.Count(p => p == "parlor-host-voice")));
    }

    [Fact]
    public async Task The_host_sends_it_away_and_calls_it_back()
    {
        await using var e = await EveningAsync(app, useAi: false);
        Assert.Null((await e.StageAsync()).AiHost);
        await e.Tv.InvokeAsync("ParlorUseButler", e.Code, true);
        Assert.NotNull((await e.StageAsync()).AiHost);
        Assert.True(StateOf(app, e.Code).AiHost is { On: true, Voice: true });
        await e.Tv.InvokeAsync("ParlorUseButler", e.Code, false);
        Assert.Null((await e.StageAsync()).AiHost);
        await e.Tv.InvokeAsync("ParlorStart", e.Code, ParlorGames.Blackjack.Id, Pace.NoClock);
        Assert.Empty(StateOf(app, e.Code).Cues);

        // It's the host's switch alone: no guest's phone, and no other host.
        await using var phone = await app.ConnectAsync(e.Seats[0].Token);
        await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync("ParlorUseButler", e.Code, true));
        await using var other = await EveningAsync(app, useAi: false);
        await Assert.ThrowsAsync<HubException>(() => other.Tv.InvokeAsync("ParlorUseButler", e.Code, true));
        Assert.Null((await e.StageAsync()).AiHost);
    }

    [Fact]
    public async Task Its_recordings_say_names_so_they_go_with_the_party()
    {
        await using var kept = await EveningAsync(app, useAi: true);
        await using var old = await EveningAsync(app, useAi: true);
        await using var gone = await EveningAsync(app, useAi: true);
        var lines = new Dictionary<Evening, string>();
        foreach (var e in new[] { kept, old, gone })
        {
            await e.Tv.InvokeAsync("ParlorStart", e.Code, ParlorGames.Blackjack.Id, Pace.NoClock);
            lines[e] = (await LineAsync(e, "Opening")).AudioUrl!;
        }
        // The same words, and still a recording each: deleting one party's leaves the others theirs.
        Assert.Equal(3, lines.Values.Distinct().Count());

        await PlayBlackjackAsync(app, old);
        await old.Tv.InvokeAsync("ParlorEnd", old.Code);
        var goodbye = (await LineAsync(old, "Farewell")).AudioUrl;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Parties.Where(p => p.Id == old.PartyId).ExecuteUpdateAsync(u => u.SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        await RetentionWorker.DeletePartyAsync(scope.ServiceProvider, gone.PartyId, CancellationToken.None);
        await app.Services.GetRequiredService<RetentionWorker>().RunOnceAsync(CancellationToken.None);

        async Task<HttpStatusCode> Status(string? url) => (await app.CreateClient().GetAsync(url)).StatusCode;
        Assert.Equal(HttpStatusCode.NotFound, await Status(lines[gone]));
        Assert.Equal(HttpStatusCode.NotFound, await Status(lines[old]));
        Assert.Equal(HttpStatusCode.NotFound, await Status(goodbye));
        Assert.Equal(HttpStatusCode.OK, await Status(lines[kept]));
        Assert.Empty(StateOf(app, old.Code).Cues);
        Assert.Equal([kept.PartyId], await db.MediaAssets.Where(a => a.PartyId == kept.PartyId || a.PartyId == old.PartyId || a.PartyId == gone.PartyId).Select(a => a.PartyId!.Value).ToListAsync());
    }
}

/// <summary>The same evening on a server with no AI.</summary>
public class ParlorWithoutButlerTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Asking_for_the_butler_is_harmless_and_calling_it_says_why_not()
    {
        var (client, cookie) = await app.RegisterHostAsync($"nobutler-{Guid.NewGuid():N}@example.com");
        var res = await client.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen, UseAi: true), GameJson.Options);
        var party = GameJson.Deserialize<PartyInfo>(await res.Content.ReadAsStringAsync());
        await using var tv = await app.ConnectAsync(cookie: cookie);
        Assert.Null((await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).AiHost);
        var refused = await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorUseButler", party.Code, true));
        Assert.Contains("no AI set up", refused.Message);
        await tv.InvokeAsync("ParlorUseButler", party.Code, false); // off already: nothing to do, and nothing wrong
    }
}
