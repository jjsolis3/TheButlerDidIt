using System.Net;
using System.Net.Http.Json;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Hubs;
using ButlerDidIt.Api.Insights;
using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButlerDidIt.Api.Tests;

/// <summary>How the parlor games are doing (#194): a record for each round, stars for each game, and the admin's numbers.</summary>
public class ParlorStatsTests(AdminHubFactory app) : IClassFixture<AdminHubFactory>
{
    private static readonly string Game = ParlorGames.Blackjack.Id;

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private HttpClient Seat(string token)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Seat-Token", token);
        return client;
    }

    private async Task<List<PlayRecord>> RecordsAsync(string code)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var party = await db.Parties.AsNoTracking().SingleAsync(p => p.Code == code);
        return await db.PlayRecords.AsNoTracking().Where(r => r.PartyId == party.Id).OrderBy(r => r.Round).ToListAsync();
    }

    /// <summary>One hand for these people, with a bot at the table too: bet the least, stand, and on to the scores.</summary>
    private static async Task PlayBlackjackAsync(HubConnection tv, string code, int round, params HubConnection[] phones)
    {
        await tv.InvokeAsync("ParlorStartWith", code, Game, Pace.NoClock, new RoundChoices(new CardTable(null, 6, false, 1)));
        await tv.InvokeAsync("HostLastHand", code, round);
        foreach (var phone in phones) await phone.InvokeAsync("BlackjackBet", round, 1, Blackjack.MinBet);
        var deadline = DateTime.UtcNow.AddSeconds(30); // the bot takes its time
        while ((await tv.InvokeAsync<ParlorStageView>("WatchParty", code)).Blackjack!.Stage != BlackjackStage.Settled)
        {
            Assert.True(DateTime.UtcNow < deadline, "The hand never ended.");
            foreach (var phone in phones)
                if ((await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Turn is { Moves.Count: > 0 } turn)
                    await phone.InvokeAsync("BlackjackPlay", round, 1, turn.Step, BlackjackMove.Stand);
            await Task.Delay(100);
        }
        await tv.InvokeAsync("HostNextHand", code, round, 1);
    }

    [Fact]
    public void A_round_is_as_long_as_from_the_deal_to_its_result()
    {
        var at = new DateTimeOffset(2027, 1, 2, 20, 0, 0, TimeSpan.Zero);
        var party = new Party { Id = Guid.NewGuid(), HostUserId = "host", Code = "STATS1", ScenarioId = "", State = "{}", Kind = GameKind.Parlor, UpdatedAt = at.AddHours(1) };
        var round = new RoundNote { Round = 3, GameId = Game, Played = [Guid.NewGuid(), Guid.NewGuid()], BeganAt = at, EndedAt = at.AddSeconds(95) };
        var record = PlayRecords.ForParlor(round, party);
        Assert.Equal((3, 2, 95, at.AddSeconds(95), "host"), (record.Round, record.PlayerCount, record.DurationSeconds, record.FinishedAt, record.HostUserId));
        // One that was already going when the times began to be kept: played, but nobody knows for how long.
        round.BeganAt = null;
        Assert.Equal(0, PlayRecords.ForParlor(round, party).DurationSeconds);
    }

    [Fact]
    public async Task Every_round_is_recorded_its_players_rate_it_and_the_admin_sees_how_it_does()
    {
        var admin = await app.AdminAsync();
        var (host, cookie) = await app.RegisterHostAsync($"stats-{Guid.NewGuid():N}@example.com");
        var party = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Mature, PartyMode.SharedScreen), GameJson.Options));
        async Task<SeatResponse> Join(string name) => await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest(name)));
        var (ada, ben) = (await Join("Ada"), await Join("Ben"));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        await using var adaPhone = await app.ConnectAsync(ada.Token);
        await using var benPhone = await app.ConnectAsync(ben.Token);

        await PlayBlackjackAsync(tv, party.Code, 1, adaPhone, benPhone);
        // It counts as soon as it's been played: many evenings are never ended, the TV is just switched off.
        var first = Assert.Single(await RecordsAsync(party.Code));
        Assert.Equal((GameKind.Parlor, Game, 1, 2), (first.Kind, first.ContentId, first.Round, first.PlayerCount)); // two people: bots don't count
        Assert.InRange(first.DurationSeconds, 0, 60);

        // A second round, which another guest arrives too late for.
        await PlayBlackjackAsync(tv, party.Code, 2, adaPhone, benPhone);
        var late = await Join("Cleo");
        var adas = Seat(ada.Token);
        Assert.Empty((await Read<ParlorFeedbackView>(await adas.GetAsync("/api/seat/parlor-feedback"))).Games);
        Assert.Equal(HttpStatusCode.Conflict, (await adas.PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, 5))).StatusCode);
        await tv.InvokeAsync("ParlorEnd", party.Code);
        Assert.Equal([1, 2], (await RecordsAsync(party.Code)).Select(r => r.Round));

        // ---- The evening is over: each game once, however often it was played, for those who played it.
        var asked = await Read<ParlorFeedbackView>(await adas.GetAsync("/api/seat/parlor-feedback"));
        Assert.Equal((true, new RatedGame(Game, ParlorGames.Blackjack.Title, ParlorGames.Blackjack.Icon, null)), (asked.Open, Assert.Single(asked.Games)));
        Assert.Empty((await Read<ParlorFeedbackView>(await Seat(late.Token).GetAsync("/api/seat/parlor-feedback"))).Games);
        Assert.Equal(HttpStatusCode.BadRequest, (await Seat(late.Token).PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await adas.PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(ParlorGames.Poker.Id, 5))).StatusCode);
        foreach (var stars in new[] { 0, 6 })
            Assert.Equal(HttpStatusCode.BadRequest, (await adas.PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, stars))).StatusCode);
        // Every tap is sent at once, so quick ones arrive together: none of them fails, and it stays one answer.
        var taps = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => adas.PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, 2))));
        Assert.All(taps, tap => Assert.Equal(HttpStatusCode.OK, tap.StatusCode));
        var changed = await Read<ParlorFeedbackView>(await adas.PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, 5)));
        Assert.Equal(5, Assert.Single(changed.Games).Rating); // a second tap changes it
        await Read<ParlorFeedbackView>(await Seat(ben.Token).PostAsJsonAsync("/api/seat/parlor-feedback", new RateGameRequest(Game, 4)));
        // The card of the other games has nothing to ask here.
        Assert.False((await Read<SeatFeedbackView>(await adas.GetAsync("/api/seat/feedback"))).Open);

        // ---- The admin: every game is in the list, and this one has its numbers.
        var games = (await Read<List<AdminGameRow>>(await admin.GetAsync("/api/admin/games"))).Where(g => g.Kind == GameKind.Parlor).ToList();
        Assert.Equal(ParlorGames.All.Select(g => g.Id).Order(), games.Select(g => g.Id).Order());
        var row = games.Single(g => g.Id == Game);
        Assert.Equal((2, 2, 4.5, 2, null), (row.Plays, row.RecentPlays, row.Rating, row.Ratings, row.SolveRate));
        Assert.Equal((0, 0, 0), (row.TooEasy, row.JustRight, row.TooHard));
        Assert.Equal((ContentRating.Mature, ContentRating.Family), (row.Shelf, games.Single(g => g.Id == ParlorGames.DoodleRelay.Id).Shelf));
        Assert.Equal((0, null, null), games.Where(g => g.Id == ParlorGames.DoodleRelay.Id).Select(g => (g.Plays, g.Rating, g.LastPlayed)).Single());

        var insights = await Read<InsightsView>(await admin.GetAsync($"/api/insights/parlor/{Game}"));
        Assert.Equal((GameKind.Parlor, 2, 2.0, 4.5), (insights.Kind, insights.Plays, insights.AveragePlayers, insights.Rating.Average));
        Assert.Equal(new ParlorInsights(Evenings: 1, Again: 1), insights.Parlor);
        Assert.Empty(insights.Comments);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/insights/parlor/charades")).StatusCode);
        // The games are ours, so how they do is the admin's to see, not the hosts'.
        Assert.Equal(HttpStatusCode.NotFound, (await host.GetAsync($"/api/insights/parlor/{Game}")).StatusCode);

        // The week's chart counts the evening once, and the month's rating has both answers.
        var overview = await Read<AdminOverview>(await admin.GetAsync("/api/admin/overview"));
        Assert.Equal(1, overview.Weeks.Sum(w => w.Parlor));
        Assert.Equal((4.5, 2, 0), (overview.Ratings.Average, overview.Ratings.Count, overview.Ratings.JustRight));
    }

    [Fact]
    public async Task A_round_that_is_called_off_is_no_play()
    {
        await app.AdminAsync(); // the first account runs the site
        var (host, cookie) = await app.RegisterHostAsync($"stats-{Guid.NewGuid():N}@example.com");
        var party = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen), GameJson.Options));
        foreach (var name in new[] { "Ada", "Ben", "Cleo" }) await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest(name));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.DoodleRelay.Id, Pace.Quick);
        await tv.InvokeAsync("ParlorEnd", party.Code);
        Assert.Empty(await RecordsAsync(party.Code));
    }
}
