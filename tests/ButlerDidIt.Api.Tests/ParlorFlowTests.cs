using System.Net;
using System.Net.Http.Json;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Parlor;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButlerDidIt.Api.Tests;

/// <summary>An evening of parlor games through the real server (#156): the TV and each phone on their own live connection.</summary>
public class ParlorFlowTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static readonly string Game = ParlorGames.DoodleRelay.Id;

    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private async Task<(HttpClient Host, string Cookie, PartyInfo Party)> EveningAsync(ContentRating rating = ContentRating.Family)
    {
        var (host, cookie) = await app.RegisterHostAsync($"parlor-{Guid.NewGuid():N}@example.com");
        var party = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(rating, PartyMode.SharedScreen), GameJson.Options));
        return (host, cookie, party);
    }

    private async Task<SeatResponse> JoinAsync(string code, string name) =>
        await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{code}/join", new JoinRequest(name)));

    private static Drawing Doodle(int points = 3) => new() { Strokes = [new Stroke(2, 1, Enumerable.Repeat(1000, points * 2).ToList())] };

    private static Task HandInAsync(HubConnection phone, RelayTaskView task) => task.Kind == RelayTask.Draw
        ? phone.InvokeAsync("ParlorHandInDrawing", task.Round, task.Step, Doodle())
        : phone.InvokeAsync("ParlorHandInGuess", task.Round, task.Step, $"A guess for step {task.Step}");

    [Fact]
    public async Task An_evening_from_the_invite_to_the_scores()
    {
        var (_, cookie, party) = await EveningAsync();
        Assert.Equal((GameKind.Parlor, ParlorGames.Title, ContentRating.Family, false, true), (party.Kind, party.Title, party.ContentLevel, party.SelfiesAllowed, party.CanJoin));

        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            Assert.Contains("at least 3", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorStart", party.Code, Game, Pace.Quick))).Message);
            var third = await JoinAsync(party.Code, "Cleo");
            phones[third.SeatId] = await app.ConnectAsync(third.Token);
            await tv.InvokeAsync("ParlorStart", party.Code, Game, Pace.Quick);

            // Every phone hands in its page, step after step, until the pads are opened.
            for (var step = 1; step <= 3; step++)
            {
                foreach (var phone in phones.Values)
                {
                    var task = (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Task!;
                    Assert.Equal((step, step % 2 == 1 ? RelayTask.Draw : RelayTask.Guess), (task.Step, task.Kind));
                    Assert.Equal(step == 2, task.Drawing is not null);
                    await HandInAsync(phone, task);
                }
            }
            var view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((RelayStage.Reveal, 0, 3), (view.Relay!.Stage, view.Relay.Pad!.Number, view.Relay.Pad.PageCount));

            for (var pad = 0; pad < 3; pad++)
            {
                var owner = phones[view.Relay!.Pad!.OwnerSeatId];
                // The TV and the owner's phone can both turn the page.
                await tv.InvokeAsync("ParlorHostTurn", party.Code, pad, 0);
                await owner.InvokeAsync("ParlorTurn", pad, 1);
                await owner.InvokeAsync("ParlorTurn", pad, 2);
                await owner.InvokeAsync("ParlorPickFavorite", pad, 1);
                await owner.InvokeAsync("ParlorTurn", pad, 3);
                view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            }
            Assert.Equal((RelayStage.Scores, 3, true), (view.Relay!.Stage, view.Players.Sum(p => p.Score), view.BetweenRounds));

            await tv.InvokeAsync("ParlorEnd", party.Code);
            view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal(ParlorPhase.Finished, view.Phase);
            Assert.Equal(HttpStatusCode.Conflict, (await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest("Zed"))).StatusCode);
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_flock_together_from_the_question_to_the_scores()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) phones.Add(await app.ConnectAsync((await JoinAsync(party.Code, name)).Token));
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.FlockTogether.Id, Pace.Quick);
            for (var question = 0; question < FlockTogether.QuestionsPerRound; question++)
            {
                foreach (var (i, text) in new[] { "Puppy", "Dogs", "Cat" }.Index()) await phones[i].InvokeAsync("FlockAnswer", 1, question, text);
                var view = (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Flock!;
                Assert.Equal((FlockStage.Sorting, 3, question), (view.Stage, view.Flocks.Count, view.Number));

                // Only the host can say a puppy is a dog: put together, taken apart, put together for good.
                var (puppy, dogs) = (view.Flocks.Single(f => f.Answers[0] == "Puppy").Id, view.Flocks.Single(f => f.Answers[0] == "Dogs").Id);
                await tv.InvokeAsync("FlockMerge", party.Code, question, puppy, dogs);
                await tv.InvokeAsync("FlockSplit", party.Code, question, dogs);
                view = (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Flock!;
                Assert.Equal(3, view.Flocks.Count);
                await tv.InvokeAsync("FlockMerge", party.Code, question, view.Flocks.Single(f => f.Answers[0] == "Puppy").Id, view.Flocks.Single(f => f.Answers[0] == "Dogs").Id);
                await tv.InvokeAsync("FlockCount", party.Code, question);
                var mine = (await phones[0].InvokeAsync<ParlorPlayerScreen>("JoinSeat"));
                Assert.Equal(("Puppy", false, "Cleo"), (mine.Answer!.Text, mine.Answer.CanAnswer, mine.Stage.Flock!.Seats.Single(s => s.Duck).Name));
                await tv.InvokeAsync("FlockNext", party.Code, question);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((FlockStage.Scores, true), (over.Flock!.Stage, over.BetweenRounds));
            Assert.Equal([3, 3, 0], over.Players.Select(p => p.Score));
        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task People_can_join_after_it_has_begun_and_a_mystery_still_closes_its_doors()
    {
        var (host, cookie, party) = await EveningAsync(ContentRating.Mature);
        Assert.True(party.SelfiesAllowed);
        foreach (var name in new[] { "Ada", "Ben", "Cleo" }) await JoinAsync(party.Code, name);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        await tv.InvokeAsync("ParlorStart", party.Code, Game, Pace.NoClock);

        var info = await Read<PartyInfo>(await app.CreateClient().GetAsync($"/api/parties/{party.Code}"));
        Assert.Equal((PartyStatus.InProgress, true), (info.Status, info.CanJoin));
        var late = await JoinAsync(party.Code, "Zed");
        await using var phone = await app.ConnectAsync(late.Token);
        Assert.Null((await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Task);

        // The start counts as a game for the refund policy, whichever plan paid for it.
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var partyId = (await db.Parties.SingleAsync(p => p.Code == party.Code)).Id;
        Assert.Equal(GameKind.Parlor, (await db.GameStarts.SingleAsync(s => s.PartyId == partyId)).Kind);

        var mystery = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties",
            new CreatePartyRequest("death-at-blackwood-manor", PartyMode.SharedScreen, null, UseAi: false), GameJson.Options));
        await db.Parties.Where(p => p.Code == mystery.Code).ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, PartyStatus.InProgress));
        Assert.False((await Read<PartyInfo>(await host.GetAsync($"/api/parties/{mystery.Code}"))).CanJoin);
        Assert.Equal(HttpStatusCode.Conflict, (await app.CreateClient().PostAsJsonAsync($"/api/parties/{mystery.Code}/join", new JoinRequest("Zed"))).StatusCode);
    }

    [Fact]
    public async Task Guests_cannot_run_the_evening_and_other_games_actions_are_refused()
    {
        var (host, cookie, party) = await EveningAsync();
        var seats = new List<SeatResponse>();
        foreach (var name in new[] { "Ada", "Ben", "Cleo" }) seats.Add(await JoinAsync(party.Code, name));
        await using var phone = await app.ConnectAsync(seats[0].Token);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        foreach (var (method, args) in new (string, object?[])[]
        {
            ("ParlorStart", [party.Code, Game, Pace.Normal]), ("ParlorEnd", [party.Code]), ("ParlorCallTime", [party.Code]),
            ("ParlorHostTurn", [party.Code, 0, 0]), ("ParlorHide", [party.Code, 0, 0, true]),
            ("FlockMerge", [party.Code, 0, 1, 2]), ("FlockSplit", [party.Code, 0, 1]), ("FlockCount", [party.Code, 0]), ("FlockNext", [party.Code, 0]),
            ("FlockHide", [party.Code, 0, 1, true]),
        })
            Assert.Contains("Only the host", (await Assert.ThrowsAsync<HubException>(() => phone.InvokeCoreAsync(method, typeof(object), args))).Message);
        Assert.Contains("isn't part", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("EscapeStart", party.Code))).Message);

        var room = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/escape", new CreateEscapePartyRequest("the-workshop", PartyMode.SharedScreen, UseAi: false), GameJson.Options));
        Assert.Contains("isn't part", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorStart", room.Code, Game, Pace.Normal))).Message);

        // One shared device can't play: everyone draws at once.
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.PassAndPlay), GameJson.Options)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.PostAsJsonAsync($"/api/parties/{party.Code}/seats", new AddSeatRequest("Kid", IsLocal: true))).StatusCode);
    }

    [Fact]
    public async Task The_biggest_drawing_allowed_gets_through_and_a_broken_one_does_not()
    {
        var (_, cookie, party) = await EveningAsync();
        var seats = new List<SeatResponse>();
        foreach (var name in new[] { "Ada", "Ben", "Cleo" }) seats.Add(await JoinAsync(party.Code, name));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        await tv.InvokeAsync("ParlorStart", party.Code, Game, Pace.NoClock);
        await using var phone = await app.ConnectAsync(seats[0].Token);

        var bad = new Drawing { Strokes = [new Stroke(99, 0, [1, 1])] };
        Assert.Contains("couldn't be read", (await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync("ParlorHandInDrawing", 1, 1, bad))).Message);

        // The most lines and points at once, every coordinate four digits long: the largest message a phone can send.
        var (lines, points) = (Drawing.MaxStrokes, Drawing.MaxPoints / Drawing.MaxStrokes);
        var big = new Drawing { Strokes = Enumerable.Range(0, lines).Select(_ => new Stroke(7, 2, Enumerable.Repeat(1000, points * 2).ToList())).ToList() };
        await phone.InvokeAsync("ParlorHandInDrawing", 1, 1, big);
        Assert.Null((await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Task);
    }

    [Fact]
    public async Task The_create_page_lists_the_games_and_starting_an_evening_needs_a_plan_with_parlor_games()
    {
        var games = GameJson.Deserialize<List<ParlorGameSummary>>(await app.CreateClient().GetStringAsync("/api/parlor-games"));
        Assert.Equal(ParlorGames.All.Select(g => (g.Id, g.Title)), games.Select(g => (g.Id, g.Title)));

        // The other games' plans don't give them (#161): the host is told, and an evening already made carries on.
        await app.CreateClient().PostAsJsonAsync("/api/auth/register", new RegisterRequest("owner@example.com", "password123", "Owner")); // the first account is the admin
        var (host, _, party) = await EveningAsync();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var me = await Read<MeResponse>(await host.GetAsync("/api/auth/me"));
        Task Plan(GameAccess plan) => db.AccessGrants.Where(g => g.UserId == me.Id).ExecuteUpdateAsync(u => u.SetProperty(g => g.Games, plan));
        Task<HttpResponseMessage> Start() => host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen), GameJson.Options);

        await Plan(GameAccess.Mysteries | GameAccess.EscapeRooms);
        var refused = await Start();
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("include parlor games", await refused.Content.ReadAsStringAsync());
        await JoinAsync(party.Code, "Ada");
        await Plan(GameAccess.Parlor);
        Assert.Equal(HttpStatusCode.OK, (await Start()).StatusCode);
    }
}
