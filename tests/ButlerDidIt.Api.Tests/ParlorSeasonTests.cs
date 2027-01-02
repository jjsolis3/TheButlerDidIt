using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Parlor;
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

/// <summary>The recap of an evening of parlor games, and the standings from one evening to the next (#167), through the real server.</summary>
public class ParlorSeasonTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<T> Read<T>(HttpResponseMessage res)
    {
        var body = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, $"{(int)res.StatusCode}: {body}");
        return GameJson.Deserialize<T>(body);
    }

    private sealed record Host(HttpClient Client, HubConnection Tv, string Cookie, string Email);

    private async Task<Host> HostAsync()
    {
        var email = $"season-{Guid.NewGuid():N}@example.com";
        var (client, cookie) = await app.RegisterHostAsync(email);
        return new(client, await app.ConnectAsync(cookie: cookie), cookie, email);
    }

    /// <summary>
    /// An evening where these players have these scores: joined through the server, and then given a played round and a
    /// drawing (the engine's tests play real ones).
    /// </summary>
    private async Task<(string Code, List<SeatResponse> Seats)> PlayedAsync(Host host, ContentRating rating, params (string Name, int Score)[] players)
    {
        var party = await Read<PartyInfo>(await host.Client.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(rating, PartyMode.SharedScreen), GameJson.Options));
        var seats = new List<SeatResponse>();
        foreach (var (name, _) in players) seats.Add(await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest(name))));
        await ChangeAsync(party.Code, s =>
        {
            (s.Phase, s.Round, s.GameId) = (ParlorPhase.Playing, 1, ParlorGames.DoodleRelay.Id);
            foreach (var (name, score) in players) s.Players.Single(p => p.Name == name.Trim()).Score = score;
            s.Notes.Add(new RoundNote { Round = 1, GameId = ParlorGames.DoodleRelay.Id, Winners = [new(s.Players[0].SeatId, s.Players[0].Name)], Moments = [new("🎯", "It all came through.")] });
            s.Keepsakes.Add(new Keepsake
            {
                Id = 1, Round = 1, GameId = ParlorGames.DoodleRelay.Id, By = players[0].Name, Title = "It started as “a cat”", Foot = "It ended as “my secret guess”",
                Drawing = new Drawing { Strokes = [new Stroke(1, 1, [11, 22, 33, 44])] }, Shown = rating != ContentRating.Family,
            });
        });
        return (party.Code, seats);
    }

    private async Task ChangeAsync(string code, Action<ParlorState> change)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var party = await db.Parties.SingleAsync(p => p.Code == code);
        var state = GameJson.Deserialize<ParlorState>(party.State);
        change(state);
        (party.State, party.Status) = (GameJson.Serialize(state), state.Phase == ParlorPhase.Playing ? PartyStatus.InProgress : party.Status);
        await db.SaveChangesAsync();
    }

    private static async Task<ParlorSeason> SeasonAsync(Host host, string title = "Friday crew") =>
        await Read<ParlorSeason>(await host.Client.PostAsJsonAsync("/api/parlor-seasons", new SeasonTitleRequest(title)));

    private static async Task<List<ParlorSeason>> SeasonsAsync(Host host) => await Read<List<ParlorSeason>>(await host.Client.GetAsync("/api/parlor-seasons"));
    private static IEnumerable<(string, int, int, int)> Table(ParlorSeason s) => s.Players.Select(p => (p.Name, p.Points, p.Evenings, p.Wins));
    private static Task<ParlorStageView> StageAsync(Host host, string code) => host.Tv.InvokeAsync<ParlorStageView>("WatchParty", code);

    /// <summary>A whole evening for this season, scores and all.</summary>
    private async Task<string> EveningAsync(Host host, Guid season, params (string Name, int Score)[] players)
    {
        var (code, _) = await PlayedAsync(host, ContentRating.Family, players);
        await host.Tv.InvokeAsync("ParlorUseSeason", code, season);
        await host.Tv.InvokeAsync("ParlorEnd", code);
        return code;
    }

    // ------------------------------------------------------------------ the season

    [Fact]
    public async Task Scores_go_on_from_one_evening_to_the_next()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        await EveningAsync(host, season.Id, ("Ada", 5), ("Ben", 3));
        await EveningAsync(host, season.Id, ("ada ", 1), ("Cleo", 4));
        Assert.Equal([("ada", 6, 2, 1), ("Cleo", 4, 1, 1), ("Ben", 3, 1, 0)], Table(Assert.Single(await SeasonsAsync(host))));

        // The third evening's TV shows them before anyone has played, and with tonight's scores in between rounds.
        var (code, seats) = await PlayedAsync(host, ContentRating.Family, ("Ben", 2), ("Dev", 9));
        Assert.Null((await StageAsync(host, code)).Season);
        await host.Tv.InvokeAsync("ParlorUseSeason", code, season.Id);
        var live = (await StageAsync(host, code)).Season!;
        Assert.Equal(("Friday crew", 1), (live.Title, live.Number));
        Assert.Equal([("Dev", 9, 9), ("ada", 6, null), ("Ben", 5, 2), ("Cleo", 4, null)], live.Players.Select(p => (p.Name, p.Points, p.Tonight)));
        // Nothing is written down until the evening is over, and then once.
        Assert.Equal(2, Assert.Single(await SeasonsAsync(host)).Evenings);
        await host.Tv.InvokeAsync("ParlorEnd", code);
        Assert.Equal([("Dev", 9, 9), ("ada", 6, null), ("Ben", 5, 2), ("Cleo", 4, null)], (await StageAsync(host, code)).Season!.Players.Select(p => (p.Name, p.Points, p.Tonight)));
        Assert.Equal((3, 9), (Assert.Single(await SeasonsAsync(host)).Evenings, Assert.Single(await SeasonsAsync(host)).Players[0].Points));
        await using var phone = await app.ConnectAsync(seats[0].Token);
        Assert.Equal(4, (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Stage.Season!.Players.Count);
    }

    /// <summary>An evening where these players got this many laughs, for this season.</summary>
    private async Task<(string Code, List<SeatResponse> Seats)> LaughsAsync(Host host, Guid season, params (string Name, int Laughs)[] players)
    {
        var (code, seats) = await PlayedAsync(host, ContentRating.Family, [.. players.Select(p => (p.Name, p.Laughs))]);
        await ChangeAsync(code, s =>
        {
            s.Notes[0].Played = [.. s.Players.Select(p => p.SeatId)];
            foreach (var (name, laughs) in players) s.Notes[0].Feats[s.Players.Single(p => p.Name == name.Trim()).SeatId] = new() { [Feats.Laughs.Id] = laughs };
        });
        await host.Tv.InvokeAsync("ParlorUseSeason", code, season);
        return (code, seats);
    }

    [Fact]
    public async Task A_group_keeps_its_records_through_every_season_and_hears_when_one_is_broken()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        Assert.Empty(season.Records);
        var (first, _) = await LaughsAsync(host, season.Id, ("Ada", 7), ("Ben", 4));
        Assert.Empty((await StageAsync(host, first)).Records); // the first evening: there was nothing to break
        await host.Tv.InvokeAsync("ParlorEnd", first);
        var record = Assert.Single(Assert.Single(await SeasonsAsync(host)).Records);
        Assert.Equal(("Most laughs in one evening", "7", "Ada"), (record.Title, record.Value, Assert.Single(record.Who)));
        Assert.NotNull(record.On);

        // A new season starts the points again, and not this.
        (await host.Client.PostAsync($"/api/parlor-seasons/{season.Id}/next", null)).EnsureSuccessStatusCode();
        Assert.Single(Assert.Single(await SeasonsAsync(host)).Records);
        var (second, seats) = await LaughsAsync(host, season.Id, ("ada ", 5), ("Ben", 9));
        var news = Assert.Single((await StageAsync(host, second)).Records);
        Assert.Equal(("9", "Ben", "7", "Ada"), (news.Value, Assert.Single(news.Who), news.Was, Assert.Single(news.WasWho!)));
        await host.Tv.InvokeAsync("ParlorEnd", second);
        Assert.Single((await StageAsync(host, second)).Records); // the same after it's written down: it isn't compared with itself
        Assert.Equal(2, (await StageAsync(host, second)).Titles.Count);

        // Ben did better than ever, and Ada didn't.
        foreach (var (seat, better) in new[] { (seats[0], false), (seats[1], true) })
        {
            await using var phone = await app.ConnectAsync(seat.Token);
            Assert.Equal(better, (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Bests.Count == 1);
        }

        // Ben was Benny all along: his records come along. And taken out, they're gone.
        (await host.Client.PutAsJsonAsync($"/api/parlor-seasons/{season.Id}/players", new SeasonRenameRequest("Ben", "Benny"))).EnsureSuccessStatusCode();
        Assert.Equal(["Benny"], Assert.Single(Assert.Single(await SeasonsAsync(host)).Records).Who);
        (await host.Client.DeleteAsync($"/api/parlor-seasons/{season.Id}/players?name=Benny")).EnsureSuccessStatusCode();
        Assert.Equal("7", Assert.Single(Assert.Single(await SeasonsAsync(host)).Records).Value);
    }

    [Fact]
    public async Task An_evening_can_be_counted_afterwards_moved_or_taken_out()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var (friday, family) = (await SeasonAsync(host), await SeasonAsync(host, "Family"));
        var (code, _) = await PlayedAsync(host, ContentRating.Family, ("Ada", 5), ("Ben", 3));
        await host.Tv.InvokeAsync("ParlorEnd", code);
        Assert.All(await SeasonsAsync(host), s => Assert.Empty(s.Players));

        await host.Tv.InvokeAsync("ParlorUseSeason", code, friday.Id);
        await host.Tv.InvokeAsync("ParlorUseSeason", code, friday.Id); // twice is once
        Assert.Equal([0, 2], (await SeasonsAsync(host)).OrderBy(s => s.Title == "Friday crew").Select(s => s.Players.Count));
        await host.Tv.InvokeAsync("ParlorUseSeason", code, family.Id);
        Assert.Equal([2, 0], (await SeasonsAsync(host)).OrderBy(s => s.Title == "Friday crew").Select(s => s.Players.Count));
        await host.Tv.InvokeAsync("ParlorUseSeason", code, null);
        Assert.All(await SeasonsAsync(host), s => Assert.Empty(s.Players));
    }

    [Fact]
    public async Task A_new_season_starts_everyone_from_nothing_and_keeps_the_old_winners()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.PostAsync($"/api/parlor-seasons/{season.Id}/next", null)).StatusCode);
        var first = await EveningAsync(host, season.Id, ("Ada", 5), ("Ben", 5), ("Cleo", 1));
        // Made before the new season began, and played after: it counts for the new one.
        var (second, _) = await PlayedAsync(host, ContentRating.Family, ("Cleo", 2));
        await host.Tv.InvokeAsync("ParlorUseSeason", second, season.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PostAsync($"/api/parlor-seasons/{season.Id}/next", null)).StatusCode);
        await host.Tv.InvokeAsync("ParlorEnd", second);

        var now = Assert.Single(await SeasonsAsync(host));
        Assert.Equal((2, 1), (now.Number, now.Evenings));
        Assert.Equal([("Cleo", 2, 1, 1)], Table(now));
        var past = Assert.Single(now.Past);
        Assert.Equal((1, 1, 5), (past.Number, past.Evenings, past.Points));
        Assert.Equal(["Ada", "Ben"], past.Winners);
        // The first evening stays in its own season.
        Assert.Equal((1, 3), ((await StageAsync(host, first)).Season!.Number, (await StageAsync(host, first)).Season!.Players.Count));
    }

    [Fact]
    public async Task The_host_can_put_a_name_right_and_take_someone_out()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        await EveningAsync(host, season.Id, ("Benny", 5), ("Cleo", 3));
        await EveningAsync(host, season.Id, ("Ben", 2), ("Cleo", 3));
        var players = $"/api/parlor-seasons/{season.Id}/players";

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PutAsJsonAsync(players, new SeasonRenameRequest("benny", " ben"))).StatusCode);
        Assert.Equal([("Ben", 7, 2, 1), ("Cleo", 6, 2, 1)], Table(Assert.Single(await SeasonsAsync(host))));
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.PutAsJsonAsync(players, new SeasonRenameRequest("Benny", "Ben"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PutAsJsonAsync(players, new SeasonRenameRequest("Ben", "  "))).StatusCode);
        // Only the spelling.
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PutAsJsonAsync(players, new SeasonRenameRequest("Ben", "BEN"))).StatusCode);
        Assert.Equal("BEN", Assert.Single(await SeasonsAsync(host)).Players[0].Name);
        await host.Client.PutAsJsonAsync(players, new SeasonRenameRequest("BEN", "Ben"));

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"{players}?name=cleo")).StatusCode);
        Assert.Equal([("Ben", 7, 2, 1)], Table(Assert.Single(await SeasonsAsync(host))));
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync($"{players}?name=cleo")).StatusCode);
    }

    [Fact]
    public async Task A_deleted_season_takes_its_results_along_and_leaves_its_evenings_alone()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        var played = await EveningAsync(host, season.Id, ("Ada", 5));
        var (going, _) = await PlayedAsync(host, ContentRating.Family, ("Ada", 2));
        await host.Tv.InvokeAsync("ParlorUseSeason", going, season.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/parlor-seasons/{season.Id}")).StatusCode);

        Assert.Empty(await SeasonsAsync(host));
        await host.Tv.InvokeAsync("ParlorEnd", going); // and nothing to write it in
        foreach (var code in new[] { played, going })
        {
            var view = await StageAsync(host, code);
            Assert.Equal((ParlorPhase.Finished, null), (view.Phase, view.Season));
        }
    }

    [Fact]
    public async Task An_evening_where_nobody_played_does_not_count()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        var party = await Read<PartyInfo>(await host.Client.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen), GameJson.Options));
        await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest("Ada"));
        await host.Tv.InvokeAsync("ParlorUseSeason", party.Code, season.Id);
        await host.Tv.InvokeAsync("ParlorEnd", party.Code);
        Assert.Equal(0, Assert.Single(await SeasonsAsync(host)).Evenings);
    }

    [Fact]
    public async Task A_group_needs_a_name_and_there_is_a_limit()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        foreach (var bad in new[] { null, " ", new string('x', 41) })
            Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync("/api/parlor-seasons", new SeasonTitleRequest(bad))).StatusCode);
        var season = await SeasonAsync(host);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.PutAsJsonAsync($"/api/parlor-seasons/{season.Id}", new SeasonTitleRequest(" The neighbors "))).StatusCode);
        Assert.Equal("The neighbors", Assert.Single(await SeasonsAsync(host)).Title);
        for (var i = 1; i < ParlorSeasons.MaxSeasons; i++) await SeasonAsync(host, $"Group {i}");
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.PostAsJsonAsync("/api/parlor-seasons", new SeasonTitleRequest("One more"))).StatusCode);
    }

    [Fact]
    public async Task Seasons_go_with_the_account_and_are_in_its_export_without_the_guests_names()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        await EveningAsync(host, season.Id, ("Zebedee", 5));
        var export = await host.Client.GetStringAsync("/api/account/export");
        Assert.Equal(1, JsonNode.Parse(export)!["parlorSeasons"]![0]!["evenings"]!.GetValue<int>());
        Assert.DoesNotContain("Zebedee", export);

        Assert.True((await host.Client.PostAsJsonAsync("/api/account/delete", new DeleteAccountRequest("password123"))).IsSuccessStatusCode);
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.ParlorSeasons.AnyAsync(s => s.Id == season.Id));
        Assert.False(await db.SeasonResults.AnyAsync(r => r.SeasonId == season.Id));
    }

    // ------------------------------------------------------------------ the recap

    private static async Task<ParlorRecapPage> PageAsync(HttpClient client, string link) => await Read<ParlorRecapPage>(await client.GetAsync($"/api/parlor-recap/{link.Split('/')[^1]}"));

    private static async Task<string> ShareAsync(Host host, string code)
    {
        Assert.True((await host.Client.PostAsync($"/api/parties/{code}/recap/share", null)).IsSuccessStatusCode);
        return (await Read<ParlorRecapSharing>(await host.Client.GetAsync($"/api/parties/{code}/parlor-recap"))).Url!;
    }

    private static Task<HttpResponseMessage> ShowAsync(Host host, string code, int id, bool shown) =>
        host.Client.PutAsJsonAsync($"/api/parties/{code}/parlor-recap/keepsakes/{id}", new KeepsakeRequest(shown));

    [Fact]
    public async Task The_host_shares_the_evening_and_decides_which_drawings_are_on_it()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var guest = app.CreateClient();
        var (code, _) = await PlayedAsync(host, ContentRating.Family, ("Ada", 5), ("Ben", 3));
        Assert.Equal(HttpStatusCode.Conflict, (await host.Client.GetAsync($"/api/parties/{code}/parlor-recap")).StatusCode); // not over yet
        await host.Tv.InvokeAsync("ParlorEnd", code);

        var preview = await Read<ParlorRecapSharing>(await host.Client.GetAsync($"/api/parties/{code}/parlor-recap"));
        Assert.Equal((false, null, false), (preview.Shared, preview.Url, Assert.Single(preview.Page.Recap.Keepsakes).Shown));

        var link = await ShareAsync(host, code);
        Assert.StartsWith("/parlor/recap/", link);
        var page = await PageAsync(guest, link);
        Assert.Equal([("Ada", 5, 1), ("Ben", 3, 2)], page.Recap.Players.Select(p => (p.Name, p.Score, p.Place)));
        Assert.Equal("It all came through.", Assert.Single(Assert.Single(page.Recap.Rounds).Moments).Text);
        Assert.Empty(page.Recap.Keepsakes); // a Family party's drawings wait for the host
        Assert.Null(page.Season);

        Assert.Equal(HttpStatusCode.NoContent, (await ShowAsync(host, code, 1, true)).StatusCode);
        Assert.Equal(11, Assert.Single((await PageAsync(guest, link)).Recap.Keepsakes).Drawing!.Strokes[0].Points[0]);
        Assert.Equal(HttpStatusCode.NoContent, (await ShowAsync(host, code, 1, false)).StatusCode);
        Assert.Empty((await PageAsync(guest, link)).Recap.Keepsakes);
        Assert.Equal(HttpStatusCode.Conflict, (await ShowAsync(host, code, 99, true)).StatusCode);

        await host.Client.DeleteAsync($"/api/parties/{code}/recap/share");
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/parlor-recap/{link.Split('/')[^1]}")).StatusCode);
    }

    [Fact]
    public async Task A_link_preview_says_who_won_and_shows_nothing_anyone_drew_or_wrote()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var (code, _) = await PlayedAsync(host, ContentRating.Mature, ("Ada <b>", 5), ("Ben", 3));
        await host.Tv.InvokeAsync("ParlorEnd", code);
        var res = await app.CreateClient().GetAsync(await ShareAsync(host, code));
        var html = await res.Content.ReadAsStringAsync();
        Assert.Equal("noindex", Assert.Single(res.Headers.GetValues("X-Robots-Tag")));
        Assert.Contains("content=\"Ada &lt;b&gt; won the evening\"", html);
        Assert.Contains("Ben · Doodle Relay", WebUtility.HtmlDecode(html));
        Assert.DoesNotContain("secret guess", html);
        Assert.Contains("<div id=\"root\">", await app.CreateClient().GetStringAsync("/parlor/recap/nothing-here")); // the app says it isn't available
    }

    [Fact]
    public async Task The_recap_tells_the_season_as_it_was_that_evening_and_only_of_who_was_there()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        await EveningAsync(host, season.Id, ("Ada", 9), ("Zebedee", 6));
        var code = await EveningAsync(host, season.Id, ("Ada", 1), ("Ben", 5));
        await EveningAsync(host, season.Id, ("Ben", 50));
        var page = await PageAsync(app.CreateClient(), await ShareAsync(host, code));
        Assert.Equal(("Friday crew", 1), (page.Season!.Title, page.Season.Number));
        Assert.Equal([("Ada", 10, 1), ("Ben", 5, 3)], page.Season.Players.Select(p => (p.Name, p.Points, p.Place)));
        Assert.DoesNotContain("Zebedee", GameJson.Serialize(page));
    }

    [Fact]
    public async Task The_clean_up_job_keeps_only_what_a_shared_recap_shows()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var codes = new List<string>();
        foreach (var _ in new[] { "shared", "not shared" })
        {
            var (code, _) = await PlayedAsync(host, ContentRating.Mature, ("Ada", 5));
            await ChangeAsync(code, s => s.Keepsakes.Add(new Keepsake { Id = 2, By = "Ada", Title = "Left off", Text = "hm" }));
            await host.Tv.InvokeAsync("ParlorEnd", code);
            codes.Add(code);
        }
        var link = await ShareAsync(host, codes[0]);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Parties.Where(p => codes.Contains(p.Code)).ExecuteUpdateAsync(u => u.SetProperty(p => p.UpdatedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        }
        await app.Services.GetRequiredService<RetentionWorker>().RunOnceAsync(CancellationToken.None);
        Assert.Equal([1], await KeptAsync(codes[0]));
        Assert.Empty(await KeptAsync(codes[1]));
        Assert.Single((await PageAsync(app.CreateClient(), link)).Recap.Keepsakes);

        // Nothing shows it any more once the host stops sharing.
        await host.Client.DeleteAsync($"/api/parties/{codes[0]}/recap/share");
        Assert.Empty(await KeptAsync(codes[0]));
    }

    private async Task<List<int>> KeptAsync(string code)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var party = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Parties.AsNoTracking().SingleAsync(p => p.Code == code);
        return GameJson.Deserialize<ParlorState>(party.State).Keepsakes.Select(k => k.Id).ToList();
    }

    [Fact]
    public async Task Only_a_parlor_party_has_this_page_or_a_season()
    {
        var host = await HostAsync();
        await using var tv = host.Tv;
        var season = await SeasonAsync(host);
        var escape = await Read<PartyInfo>(await host.Client.PostAsJsonAsync("/api/parties/escape", new { roomId = "the-funhouse", mode = "sharedScreen" }, GameJson.Options));
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/parties/{escape.Code}/parlor-recap")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ShowAsync(host, escape.Code, 1, true)).StatusCode);
        Assert.Contains("isn't part of this party", (await Assert.ThrowsAsync<HubException>(() => host.Tv.InvokeAsync("ParlorUseSeason", escape.Code, season.Id))).Message);
    }
}
