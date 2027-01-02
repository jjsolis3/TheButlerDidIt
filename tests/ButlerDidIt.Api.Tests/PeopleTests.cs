using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Hubs;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor;
using ButlerDidIt.Parlor.Engine;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ButlerDidIt.Api.Tests;

/// <summary>Losing your connection doesn't lose your seat (#188), in all three kinds of game, and the host always knows who's there.</summary>
public class PeopleTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private async Task<(HttpClient Host, PartyInfo Party, HubConnection Tv)> PartyAsync(GameKind kind)
    {
        var (host, cookie) = await app.RegisterHostAsync($"people{Guid.NewGuid():N}@example.com");
        var (url, body) = kind switch
        {
            GameKind.Parlor => ("/api/parties/parlor", (object)new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen)),
            GameKind.EscapeRoom => ("/api/parties/escape", new CreateEscapePartyRequest("the-workshop", PartyMode.SharedScreen, UseAi: false)),
            _ => ("/api/parties", new CreatePartyRequest("the-captains-last-cocoa", PartyMode.SharedScreen, null, UseAi: false)),
        };
        var party = await Read<PartyInfo>(await host.PostAsJsonAsync(url, body, GameJson.Options));
        var tv = await app.ConnectAsync(cookie: cookie);
        await tv.InvokeAsync<JsonElement>("WatchParty", party.Code);
        return (host, party, tv);
    }

    private Task<HttpResponseMessage> TryJoinAsync(string code, string name) => app.CreateClient().PostAsJsonAsync($"/api/parties/{code}/join", new JoinRequest(name));

    /// <summary>A guest who joined, with their phone on the line.</summary>
    private async Task<(SeatResponse Seat, HubConnection Phone)> GuestAsync(string code, string name)
    {
        var seat = await Read<SeatResponse>(await TryJoinAsync(code, name));
        return (seat, await PhoneAsync(seat.Token));
    }

    private async Task<HubConnection> PhoneAsync(string token)
    {
        var phone = await app.ConnectAsync(token);
        await phone.InvokeAsync<JsonElement>("JoinSeat");
        return phone;
    }

    private async Task<BackResponse> BackAsync(string code, string name) => await Read<BackResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{code}/back", new JoinRequest(name)));

    private async Task<BackAnswer> AnswerAsync(BackResponse back)
    {
        var phone = app.CreateClient();
        phone.DefaultRequestHeaders.Add("X-Seat-Token", back.Token);
        return (await Read<BackState>(await phone.GetAsync($"/api/parties/{back.Code}/back/{back.SeatId}"))).State;
    }

    private static async Task<List<PersonView>> PeopleAsync(HttpClient host, string code) => await Read<List<PersonView>>(await host.GetAsync($"/api/parties/{code}/people"));

    /// <summary>Hanging up is noticed at once, but by another thread.</summary>
    private static async Task<List<PersonView>> UntilAsync(HttpClient host, string code, Func<List<PersonView>, bool> done)
    {
        for (var i = 0; i < 100; i++)
        {
            var people = await PeopleAsync(host, code);
            if (done(people)) return people;
            await Task.Delay(100);
        }
        return await PeopleAsync(host, code);
    }

    private static Task Within(TaskCompletionSource source) => source.Task.WaitAsync(TimeSpan.FromSeconds(10));

    private static TaskCompletionSource On(HubConnection connection, string message)
    {
        var heard = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On(message, () => { heard.TrySetResult(); });
        return heard;
    }

    [Fact]
    public async Task A_player_whose_phone_dropped_out_gives_the_same_name_and_has_the_same_seat()
    {
        var (host, party, tv) = await PartyAsync(GameKind.Parlor);
        await using var _ = tv;
        var (ada, adas) = await GuestAsync(party.Code, "Ada");
        await using var __ = adas;
        var (ben, bens) = await GuestAsync(party.Code, "Ben Jones");
        Assert.All(await PeopleAsync(host, party.Code), p => Assert.True(p.Online));
        Assert.Empty(await Read<List<AwaySeat>>(await app.CreateClient().GetAsync($"/api/parties/{party.Code}/away")));
        await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.RingForService.Id, Pace.NoClock);

        // The phone goes to sleep in the middle of a round. The TV is told, and the seat stays.
        var told = On(tv, "people");
        await bens.DisposeAsync();
        await Within(told);
        var away = (await UntilAsync(host, party.Code, p => p.Any(x => !x.Online))).Single(p => !p.Online);
        Assert.Equal(("Ben Jones", false), (away.Name, away.WantsBack));
        Assert.InRange(away.AwaySeconds!.Value, 0, 30);
        Assert.Equal(["Ben Jones"], (await Read<List<AwaySeat>>(await app.CreateClient().GetAsync($"/api/parties/{party.Code}/away"))).Select(s => s.Name));

        // It forgot everything. Joining with that name asks whether it's them, rather than making a second Ben.
        var refused = await TryJoinAsync(party.Code, " ben  JONES ");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("\"reason\":\"nameTaken\"", await refused.Content.ReadAsStringAsync());
        var back = await BackAsync(party.Code, " ben  JONES ");
        Assert.Equal((ben.SeatId, "Ben Jones", true), (back.SeatId, back.Name, back.In));
        Assert.Equal(BackAnswer.In, await AnswerAsync(back));
        await using var again = await app.ConnectAsync(back.Token);
        var screen = await again.InvokeAsync<ParlorPlayerScreen>("JoinSeat");
        Assert.Equal((ben.SeatId, 2), (screen.SeatId, screen.Stage.Players.Count));
        Assert.NotNull(screen.Bell); // still in the round
        Assert.All(await PeopleAsync(host, party.Code), p => Assert.True(p.Online));
        // The token from before is worth nothing any more.
        await Assert.ThrowsAnyAsync<Exception>(() => app.ConnectAsync(ben.Token));
    }

    [Fact]
    public async Task While_the_first_phone_is_still_there_the_host_decides()
    {
        var (host, party, tv) = await PartyAsync(GameKind.EscapeRoom);
        await using var _ = tv;
        var (ada, first) = await GuestAsync(party.Code, "Ada");
        await using var __ = first;
        await tv.InvokeAsync("EscapeStart", party.Code);
        // The room has begun, so nobody new comes in. Somebody who was in it already still can.
        Assert.Contains("already started", await (await TryJoinAsync(party.Code, "Zed")).Content.ReadAsStringAsync());

        var someone = await BackAsync(party.Code, "ada");
        Assert.False(someone.In);
        Assert.Equal(BackAnswer.Waiting, await AnswerAsync(someone));
        Assert.True(Assert.Single(await PeopleAsync(host, party.Code)).WantsBack);
        await Assert.ThrowsAnyAsync<Exception>(() => app.ConnectAsync(someone.Token)); // not good for anything yet
        // "No": and Ada hasn't noticed a thing.
        await tv.InvokeAsync("LetBackIn", party.Code, ada.SeatId, false);
        Assert.Equal(BackAnswer.Refused, await AnswerAsync(someone));
        Assert.False(Assert.Single(await PeopleAsync(host, party.Code)).WantsBack);
        Assert.Equal(ada.SeatId, (await first.InvokeAsync<EscapePlayerView>("JoinSeat")).SeatId);

        // "Yes": the first phone is told, and hung up on if it stays on the line.
        var moved = On(first, "moved");
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        var really = await BackAsync(party.Code, "Ada");
        await tv.InvokeAsync("LetBackIn", party.Code, ada.SeatId, true);
        await Within(moved);
        Assert.Equal(BackAnswer.In, await AnswerAsync(really));
        await using var second = await PhoneAsync(really.Token);
        await app.Services.GetRequiredService<PresenceWorker>().RunOnceAsync(CancellationToken.None);
        await Within(closed);
        Assert.True(Assert.Single(await PeopleAsync(host, party.Code)).Online);
        Assert.Single((await tv.InvokeAsync<EscapeStageView>("WatchParty", party.Code)).Players);
    }

    [Fact]
    public async Task Once_a_mystery_has_begun_a_seat_has_secrets_in_it_so_the_host_is_always_asked()
    {
        var (host, party, tv) = await PartyAsync(GameKind.Mystery);
        await using var _ = tv;
        var (ada, adas) = await GuestAsync(party.Code, "Ada");
        await adas.DisposeAsync();
        await UntilAsync(host, party.Code, p => p.All(x => !x.Online));
        // In the lobby there's nothing to see yet.
        var back = await BackAsync(party.Code, "Ada");
        Assert.True(back.In);

        // (Begun without playing through the lobby: the rule looks at the party's status.)
        using (var scope = app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.Where(p => p.Code == party.Code).ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, PartyStatus.InProgress));
        var again = await BackAsync(party.Code, "Ada");
        Assert.Equal((ada.SeatId, false), (again.SeatId, again.In));
        await tv.InvokeAsync("LetBackIn", party.Code, ada.SeatId, true);
        Assert.Equal((BackAnswer.In, BackAnswer.Refused), (await AnswerAsync(again), await AnswerAsync(back)));
    }

    [Fact]
    public async Task The_hosts_own_seat_is_for_the_host_and_a_seat_on_their_device_is_nobodys_to_take()
    {
        var (host, party, tv) = await PartyAsync(GameKind.Mystery);
        await using var _ = tv;
        var mine = await Read<SeatResponse>(await host.PostAsJsonAsync($"/api/parties/{party.Code}/seats", new AddSeatRequest("Hana", IsLocal: false)));
        await Read<SeatResponse>(await host.PostAsJsonAsync($"/api/parties/{party.Code}/seats", new AddSeatRequest("Grandpa", IsLocal: true)));

        // Nobody is on that phone yet, and still a guest has to ask for it.
        Assert.False((await BackAsync(party.Code, "Hana")).In);
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/back", new JoinRequest("Grandpa"))).StatusCode);
        Assert.Equal(["Hana"], (await Read<List<AwaySeat>>(await app.CreateClient().GetAsync($"/api/parties/{party.Code}/away"))).Select(s => s.Name));
        Assert.True((await PeopleAsync(host, party.Code)).Single(p => p.IsLocal).Online);

        // The host, signed in on another device of theirs.
        var moved = await Read<SeatResponse>(await host.PostAsJsonAsync($"/api/parties/{party.Code}/seats", new AddSeatRequest("hana", IsLocal: false)));
        Assert.Equal(mine.SeatId, moved.SeatId);
        Assert.NotEqual(mine.Token, moved.Token);
        Assert.Equal(2, (await PeopleAsync(host, party.Code)).Count);
    }

    [Fact]
    public async Task The_host_goes_on_without_somebody_and_removes_somebody_who_came_in_the_middle_of_a_round()
    {
        var (host, party, tv) = await PartyAsync(GameKind.Parlor);
        await using var _ = tv;
        var phones = new List<(SeatResponse Seat, HubConnection Phone)>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) phones.Add(await GuestAsync(party.Code, name));
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.RingForService.Id, Pace.NoClock);
            // Cleo's phone has gone quiet in the middle of it.
            await tv.InvokeAsync("ParlorSitOut", party.Code, phones[2].Seat.SeatId);
            var view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((3, 2), (view.Players.Count, view.Ring!.Seats.Count));
            Assert.Null((await phones[2].Phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Bell);
            // And the next one can begin without Ben.
            await tv.InvokeAsync("RemoveSeat", party.Code, phones[2].Seat.SeatId);
            phones.Add(await GuestAsync(party.Code, "Eve"));
            await tv.InvokeAsync("ParlorSitOut", party.Code, phones[1].Seat.SeatId); // one left, so it's over
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.RingForService.Id, Pace.NoClock, new RoundChoices(Without: [phones[1].Seat.SeatId]));
            view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal(["Ada", "Eve"], view.Ring!.Seats.Select(x => x.Name));

            // Late, and not in the round. The host doesn't have to wait for the next one to remove them.
            phones.Add(await GuestAsync(party.Code, "Dev"));
            var gone = On(phones[4].Phone, "removed");
            await tv.InvokeAsync("RemoveSeat", party.Code, phones[4].Seat.SeatId);
            await Within(gone);
            Assert.Equal(["Ada", "Ben", "Eve"], (await PeopleAsync(host, party.Code)).Select(p => p.Name));
            // And then that name is free again.
            Assert.NotEqual(phones[4].Seat.SeatId, (await Read<SeatResponse>(await TryJoinAsync(party.Code, "Dev"))).SeatId);
        }
        finally
        {
            foreach (var (_, phone) in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_server_that_stopped_leaves_nobody_behind_who_looks_connected()
    {
        var (host, party, tv) = await PartyAsync(GameKind.Parlor);
        await using var _ = tv;
        var (ada, phone) = await GuestAsync(party.Code, "Ada");
        await using var __ = phone;
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Seats.Where(s => s.Id == ada.SeatId).ExecuteUpdateAsync(u => u.SetProperty(s => s.LastSeenAt, DateTimeOffset.UtcNow.AddMinutes(-2)));
        var away = Assert.Single(await PeopleAsync(host, party.Code));
        Assert.False(away.Online);
        Assert.InRange(away.AwaySeconds!.Value, 119, 150);

        // The server that does have the phone puts it right, and says so.
        var told = On(tv, "people");
        await app.Services.GetRequiredService<PresenceWorker>().RunOnceAsync(CancellationToken.None);
        await Within(told);
        Assert.True(Assert.Single(await PeopleAsync(host, party.Code)).Online);
    }

    [Fact]
    public async Task Only_the_host_sees_the_list_and_answers()
    {
        var (_, party, tv) = await PartyAsync(GameKind.Parlor);
        await using var _ = tv;
        var (ada, phone) = await GuestAsync(party.Code, "Ada");
        await using var __ = phone;
        var (other, cookie) = await app.RegisterHostAsync($"peopleo{Guid.NewGuid():N}@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/parties/{party.Code}/people")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync($"/api/parties/{party.Code}/people")).StatusCode);
        var asking = await BackAsync(party.Code, "Ada");
        await using var otherTv = await app.ConnectAsync(cookie: cookie);
        foreach (var caller in new[] { otherTv, phone })
            await Assert.ThrowsAsync<HubException>(() => caller.InvokeAsync("LetBackIn", party.Code, ada.SeatId, true));
        // Nor by asking about it in another party, or with somebody else's token.
        var (_, mine, mineTv) = await PartyAsync(GameKind.Parlor);
        await using var ___ = mineTv;
        await mineTv.InvokeAsync("LetBackIn", mine.Code, ada.SeatId, true);
        Assert.Equal(BackAnswer.Waiting, await AnswerAsync(asking));
        Assert.Equal(BackAnswer.Refused, await AnswerAsync(asking with { Token = "guess" }));
        Assert.Equal(BackAnswer.Refused, await AnswerAsync(asking with { Code = mine.Code }));
        Assert.Equal(HttpStatusCode.NotFound, (await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/back", new JoinRequest("Nobody"))).StatusCode);
    }
}
