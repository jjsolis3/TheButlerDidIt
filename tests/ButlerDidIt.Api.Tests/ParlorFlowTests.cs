using System.Net;
using System.Net.Http.Json;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Hubs;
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
                // The one who neither drew nor guessed decides whether the guess was right. On the last pad, the host doesn't wait.
                Assert.Contains("voted yet", (await Assert.ThrowsAsync<HubException>(() => owner.InvokeAsync("ParlorTurn", pad, 3))).Message);
                view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
                var judge = Assert.Single(view.Relay!.Pad!.Voting).SeatId;
                Assert.Equal([1], (await phones[judge].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).ToJudge.Select(g => g.Page));
                if (pad < 2) await phones[judge].InvokeAsync("ParlorJudge", 1, pad, new[] { 1 });
                else await tv.InvokeAsync("ParlorCountGuesses", party.Code, 1, pad);
                view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
                Assert.Equal((pad < 2, 0), (view.Relay!.Pad!.Pages[1].Right, view.Relay.Pad.Voting.Count));
                await owner.InvokeAsync("ParlorTurn", pad, 3);
                view = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            }
            Assert.Equal((RelayStage.Scores, true), (view.Relay!.Stage, view.BetweenRounds));
            // Two right guesses, each a star for two people, and three favorites.
            Assert.Equal((2, 2, 3), (view.Relay.Results.Sum(x => x.Guessed), view.Relay.Results.Sum(x => x.Drawn), view.Relay.Results.Sum(x => x.Favorites)));
            Assert.Equal(view.Relay.Results.Select(x => (x.SeatId, x.Points)).Order(), view.Players.Select(p => (p.SeatId, p.Score)).Order());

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
    public async Task A_round_of_blend_in_keeps_the_word_from_the_impostor_until_the_end()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.BlendIn.Id, Pace.Quick);
            async Task<BlendView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Blend!;
            async Task<BlendCardView> Card(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Card!;

            var cards = new Dictionary<Guid, BlendCardView>();
            foreach (var seat in phones.Keys) cards[seat] = await Card(seat);
            var (impostor, others) = (cards.Single(c => c.Value.Impostor).Key, cards.Where(c => !c.Value.Impostor).Select(c => c.Key).ToList());
            var word = cards[others[0]].Word!;
            Assert.Equal(((string?)null, word), (cards[impostor].Word, cards[others[1]].Word));

            for (var turn = 0; turn < 6; turn++)
            {
                var view = await View();
                Assert.Equal((BlendStage.Clues, turn, (BlendResultView?)null), (view.Stage, view.Turn, view.Result));
                await phones[view.Speaker!.Value].InvokeAsync("BlendClue", 1, turn, $"clue{(char)('a' + turn)}{(char)('a' + turn)}");
            }
            await tv.InvokeAsync("BlendHide", party.Code, 1, 0, true);
            Assert.Equal((null, true), ((await View()).Clues[0].Text, (await View()).Clues[0].Hidden));

            foreach (var seat in others) await phones[seat].InvokeAsync("BlendVote", 1, impostor);
            Assert.Equal((BlendStage.Voting, 2), ((await View()).Stage, (await View()).Seats.Count(s => s.Done)));
            await phones[impostor].InvokeAsync("BlendVote", 1, others[0]);
            Assert.Equal((BlendStage.Guessing, null), ((await View()).Stage, (await View()).Result!.Word));
            await phones[impostor].InvokeAsync("BlendGuess", 1, word);

            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((BlendOutcome.NamedIt, word, true), (over.Blend!.Result!.Outcome!.Value, over.Blend.Result.Word, over.BetweenRounds));
            Assert.All(over.Players, p => Assert.Equal(p.SeatId == impostor ? 2 : 1, p.Score));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_slip_up_stops_the_clock_for_the_buzzer()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.SlipUp.Id, Pace.Normal);
            async Task<SlipView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Slip!;
            async Task<HubConnection> Phone(SlipRole role) => phones[(await View()).Sides.SelectMany(s => s.Seats).First(s => s.Role == role).SeatId];
            static async Task<SlipPartView> Part(HubConnection phone) => (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Part!;

            await (await Phone(SlipRole.Describer)).InvokeAsync("SlipBegin", 1, 0);
            var (describer, guesser, buzzer) = (await Phone(SlipRole.Describer), await Phone(SlipRole.Guesser), await Phone(SlipRole.Buzzer));
            Assert.Null((await Part(guesser)).Phrase);
            Assert.Equal((await Part(describer)).Phrase, (await Part(buzzer)).Phrase);
            Assert.NotNull((await View()).Deadline);

            // Guessed, a slip owned up to, a false alarm taken back, and one the host settles.
            await describer.InvokeAsync("SlipDone", 1, 0, 1, true);
            await buzzer.InvokeAsync("SlipBuzz", 1, 0, 2);
            Assert.Equal((SlipStage.Buzzed, null), ((await View()).Stage, (await View()).Deadline));
            Assert.InRange((await View()).PausedSeconds!.Value, 30, 60);
            await describer.InvokeAsync("SlipSettle", 1, 0, 2, true);
            await buzzer.InvokeAsync("SlipBuzz", 1, 0, 3);
            await buzzer.InvokeAsync("SlipSettle", 1, 0, 3, false);
            await buzzer.InvokeAsync("SlipBuzz", 1, 0, 3);
            await tv.InvokeAsync("SlipHostSettle", party.Code, 1, 0, 3, true);
            var view = await View();
            Assert.Equal((SlipStage.Talking, 4, 1, 2), (view.Stage, view.Card, view.Sides[0].Points, view.Sides[1].Points));

            // The host runs the other turns to the bell, which the ticker rings.
            for (var turn = 0; turn < 4; turn++)
            {
                if (turn > 0) await tv.InvokeAsync("SlipHostBegin", party.Code, 1, turn);
                await tv.InvokeAsync("ParlorCallTime", party.Code);
                for (var i = 0; i < 100 && (await View()).Turn == turn; i++) await Task.Delay(100);
                Assert.Equal(turn + 1, (await View()).Turn);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((SlipStage.Scores, true), (over.Slip!.Stage, over.BetweenRounds));
            Assert.Equal([1, 1, 3, 3], over.Players.Select(p => p.Score).Order());
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_ring_for_service_gives_the_answers_to_whoever_rang_first()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            var seats = new List<Guid>();
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) { var seat = await JoinAsync(party.Code, name); seats.Add(seat.SeatId); phones.Add(await app.ConnectAsync(seat.Token)); }
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.RingForService.Id, Pace.NoClock, new RoundChoices(Bells: RingStyle.FirstToRing));
            async Task<RingView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Ring!;
            async Task<RingBellView> Bell(int i) => (await phones[i].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Bell!;

            // Without a clock anybody can go on; with the host's button too.
            Assert.Equal((RingStage.Ready, true), ((await View()).Stage, (await Bell(1)).CanGoOn));
            await phones[1].InvokeAsync("ParlorNext", 1, -1);
            Assert.Equal((RingStage.Asking, 0), ((await View()).Stage, (await View()).Number));

            // Two ring at the same moment: the server picks one, and only that phone gets the answers.
            await Task.WhenAll(phones[0].InvokeAsync("RingBell", 1, 0, 0), phones[2].InvokeAsync("RingBell", 1, 0, 0));
            var first = seats.IndexOf((await View()).RangBy!.Value);
            Assert.Contains(first, new[] { 0, 2 });
            for (var i = 0; i < 3; i++) Assert.Equal(i == first ? 4 : 0, (await Bell(i)).Choices.Count);

            // We can't know which is right, and neither can the phone: answer until it's told.
            for (var (i, tries) = (first, 0); (await View()).Stage != RingStage.Told; i = (i + 1) % 3)
            {
                if ((await View()).Stage == RingStage.Asking) await phones[i].InvokeAsync("RingBell", 1, 0, tries);
                Assert.Null((await View()).Answer);
                await phones[i].InvokeAsync("RingAnswer", 1, 0, (await Bell(i)).Choices[0].Number, null);
                tries++;
            }
            Assert.NotNull((await View()).Answer);

            // The next one nobody knows.
            await tv.InvokeAsync("ParlorHostNext", party.Code, 1, 0);
            foreach (var phone in phones) await phone.InvokeAsync("RingPass", 1, 1);
            Assert.Equal((RingStage.Told, 1, null), ((await View()).Stage, (await View()).Number, (await View()).GotBy));
        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task In_ring_for_service_everyone_answers_once_the_question_can_have_been_read()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) phones.Add(await app.ConnectAsync((await JoinAsync(party.Code, name)).Token));
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.RingForService.Id, Pace.Quick);
            async Task<RingView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Ring!;
            await tv.InvokeAsync("ParlorHostNext", party.Code, 1, -1);

            // Too soon: smashing the screen does nothing.
            await phones[0].InvokeAsync("RingAnswer", 1, 0, 0, 0);
            var view = await View();
            Assert.Equal((RingStyle.Everyone, RingStage.Asking, false), (view.Style, view.Stage, view.Seats[0].Out));
            Assert.NotNull(view.Question);
            await Task.Delay(view.OpensAt!.Value - DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(50));

            await phones[0].InvokeAsync("RingAnswer", 1, 0, 0, 40);
            view = await View();
            Assert.Equal((RingStage.Asking, true, false, null), (view.Stage, view.Seats[0].Out, view.Seats[1].Out, view.Answers[0].Right));
            Assert.Equal(0, (await phones[0].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Bell!.Picked);
            await phones[1].InvokeAsync("RingAnswer", 1, 0, 1, 90);
            view = await View();
            Assert.Equal((RingStage.Told, 1), (view.Stage, view.Answers.Count(a => a.Right == true)));
            Assert.Equal(["Ada", "Ben"], view.Answers.SelectMany(a => a.Picks).Select(p => p.Name));
        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_a_pinch_of_truth_hides_the_truth_among_what_the_guests_make_up()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) phones.Add(await app.ConnectAsync((await JoinAsync(party.Code, name)).Token));
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.PinchOfTruth.Id, Pace.NoClock);
            async Task<PinchView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Pinch!;
            async Task<PinchPartView> Part(HubConnection phone) => (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Pinch!;

            for (var question = 0; question < PinchOfTruth.Questions; question++)
            {
                await phones[0].InvokeAsync("PinchWrite", 1, question, "a borrowed tuba.");
                await phones[1].InvokeAsync("PinchWrite", 1, question, "Nine angry geese");
                await phones[2].InvokeAsync("PinchWrite", 1, question, null);
                var view = await View();
                Assert.Equal((PinchStage.Picking, question, 4), (view.Stage, view.Number, view.Options.Count));
                Assert.All(view.Options, o => Assert.Equal((null, 0, 0), (o.True, o.By.Count, o.Believers.Count)));
                var (tuba, geese) = (view.Options.Single(o => o.Text == "A borrowed tuba").Number, view.Options.Single(o => o.Text == "Nine angry geese").Number);
                Assert.Equal(tuba, (await Part(phones[0])).Mine);
                Assert.Contains("yourself", (await Assert.ThrowsAsync<HubException>(() => phones[0].InvokeAsync("PinchPick", 1, question, tuba))).Message);

                if (question == 0)
                {
                    await tv.InvokeAsync("PinchHide", party.Code, 1, 0, geese, true);
                    Assert.Null((await View()).Options[geese].Text);
                    await tv.InvokeAsync("PinchHide", party.Code, 1, 0, geese, false);
                }
                await phones[0].InvokeAsync("PinchPick", 1, question, geese);
                await phones[1].InvokeAsync("PinchPick", 1, question, tuba);
                await phones[2].InvokeAsync("PinchPick", 1, question, tuba);
                view = await View();
                Assert.Equal((PinchStage.Told, 1), (view.Stage, view.Options.Count(o => o.True == true)));
                Assert.Equal(["Ben", "Cleo"], view.Options[tuba].Believers);
                Assert.Equal(["Ada"], view.Options[tuba].By);
                await phones[2].InvokeAsync("ParlorNext", 1, question);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((PinchStage.Scores, true), (over.Pinch!.Stage, over.BetweenRounds));
            Assert.Equal([10, 5, 0], over.Pinch.Seats.Select(s => s.Pinches));
            Assert.Equal([3, 2, 0], over.Players.Select(p => p.Score));
        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_somewhere_between_keeps_the_point_to_whoever_gives_the_clue()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.SomewhereBetween.Id, Pace.NoClock);
            async Task<BetweenView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Between!;
            async Task<BetweenPartView> Part(HubConnection phone) => (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Between!;

            foreach (var phone in phones.Values)
                foreach (var line in (await Part(phone)).ToWrite)
                {
                    Assert.Contains("No numbers", (await Assert.ThrowsAsync<HubException>(() => phone.InvokeAsync("BetweenClue", 1, line.Turn, line.Point.ToString()))).Message);
                    await phone.InvokeAsync("BetweenClue", 1, line.Turn, "Zebra");
                }
            for (var turn = 0; turn < 6; turn++)
            {
                var view = await View();
                Assert.Equal((BetweenStage.Placing, turn, "Zebra", null), (view.Stage, view.Number, view.Turn!.Clue, view.Turn.Point));
                var point = (await Part(phones[view.Turn.SeatId])).Point!.Value;
                if (turn == 0)
                {
                    await tv.InvokeAsync("BetweenHide", party.Code, 1, 0, true);
                    Assert.Null((await View()).Turn!.Clue);
                }
                foreach (var (seat, phone) in phones.Where(p => p.Key != view.Turn.SeatId))
                {
                    Assert.Null((await Part(phone)).Point);
                    await phone.InvokeAsync("BetweenPlace", 1, turn, point);
                }
                view = await View();
                Assert.Equal((BetweenStage.Shown, point, 4, 2), (view.Stage, view.Turn!.Point, view.Turn.ForClue, view.Turn.Markers.Count));
                await phones.Values.First().InvokeAsync("ParlorNext", 1, turn);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((BetweenStage.Scores, true), (over.Between!.Stage, over.BetweenRounds));
            Assert.Equal([3, 3, 3], over.Players.Select(p => p.Score)); // everybody found everything
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_best_served_witty_is_written_in_secret_and_voted_on_without_names()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.BestServedWitty.Id, Pace.NoClock);
            async Task<WitView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Wit!;
            async Task<WitPartView> Part(HubConnection phone) => (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Wit!;

            foreach (var phone in phones.Values)
                foreach (var prompt in (await Part(phone)).ToWrite) await phone.InvokeAsync("WitServe", 1, prompt.Course, $"Something about {prompt.Course}");

            var view = await View();
            Assert.Equal((WitStage.Voting, 0, 2, 2), (view.Stage, view.Number, view.Answers.Count, view.Voters));
            Assert.All(view.Answers, a => Assert.Null(a.By));
            await tv.InvokeAsync("WitHide", party.Code, 1, 0, 1, true);
            Assert.Null((await View()).Answers[1].Text);
            foreach (var phone in phones.Values) if ((await Part(phone)).CanVote) await phone.InvokeAsync("WitVote", 1, 0, 0);
            view = await View();
            Assert.Equal((WitStage.Counted, 2, 0), (view.Stage, view.Answers[0].Laughs, view.Answers[1].Laughs));
            Assert.All(view.Answers, a => Assert.NotNull(a.By));

            // Without a clock a player goes on, or the host.
            await phones.Values.First().InvokeAsync("ParlorNext", 1, 0);
            Assert.Equal((WitStage.Voting, 1), ((await View()).Stage, (await View()).Number));
            for (var course = 1; course < 4; course++)
            {
                await tv.InvokeAsync("ParlorCallTime", party.Code);
                for (var i = 0; i < 100 && (await View()).Stage == WitStage.Voting; i++) await Task.Delay(100);
                await tv.InvokeAsync("ParlorHostNext", party.Code, 1, course);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((WitStage.Scores, true, 3), (over.Wit!.Stage, over.BetweenRounds, over.Players.Max(p => p.Score)));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_game_of_nobody_leaves_this_house_goes_from_night_to_day_to_the_verdict()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.NobodyLeaves.Id, Pace.NoClock);
            async Task<HouseView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).House!;
            async Task<HousePartView> Part(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).House!;
            async Task<Guid> The(HousePart part) { foreach (var seat in phones.Keys) if ((await Part(seat)).Part == part) return seat; throw new InvalidOperationException(); }
            var (culprit, inspector, keeper, guest) = (await The(HousePart.Culprit), await The(HousePart.Inspector), await The(HousePart.Housekeeper), await The(HousePart.Guest));
            Assert.All((await View()).Seats, s => Assert.Null(s.Part));

            // Everyone has their card, and the first night begins when they've all read it.
            Assert.Equal(HouseStage.Briefing, (await View()).Stage);
            foreach (var phone in phones.Values) await phone.InvokeAsync("HouseReady", 1);
            Assert.Equal((HouseStage.Night, 1), ((await View()).Stage, (await View()).Night));

            // The first night: one of them learns something.
            foreach (var (seat, target) in new[] { (culprit, guest), (inspector, culprit), (keeper, guest), (guest, culprit) }) await phones[seat].InvokeAsync("HouseTap", 1, 1, target);
            var view = await View();
            Assert.Equal((HouseStage.Day, 1, null), (view.Stage, view.Night, view.News!.Taken));
            Assert.True(Assert.Single((await Part(inspector)).Findings).Culprit);
            Assert.Empty((await Part(guest)).Findings);

            // They don't believe it, and lock up the one who found out.
            foreach (var seat in new[] { culprit, keeper, guest }) await phones[seat].InvokeAsync("HouseVote", 1, 1, inspector);
            await phones[inspector].InvokeAsync("HouseVote", 1, 1, null);
            view = await View();
            Assert.Equal((HouseStage.Verdict, HousePart.Inspector), (view.Stage, view.Sent!.Part));
            Assert.Equal("nobody", view.Seats.Single(s => s.SeatId == inspector).Vote);
            await phones[guest].InvokeAsync("ParlorNext", 1, 1);

            // The second night decides it: nobody is keeping the housekeeper safe.
            await phones[culprit].InvokeAsync("HouseTap", 1, 2, keeper);
            await phones[guest].InvokeAsync("HouseTap", 1, 2, culprit);
            await phones[inspector].InvokeAsync("HouseTap", 1, 2, culprit); // from the cellar: nothing comes of it
            Assert.Equal((2, 3), ((await View()).Tapped, (await View()).Upstairs));
            await phones[keeper].InvokeAsync("HouseTap", 1, 2, culprit);
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((HouseOutcome.GotAway, true), (over.House!.Outcome!.Value, over.BetweenRounds));
            Assert.Equal([0, 0, 0, 3], over.Players.Select(p => p.Score).Order());
            Assert.All(over.House.Seats, s => Assert.NotNull(s.Part));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_cellar_knocks_and_the_host_goes_on()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev", "Eve" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.NobodyLeaves.Id, Pace.NoClock);
            async Task<HouseView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).House!;
            async Task<HousePartView> Part(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).House!;
            async Task CallTime(HouseStage stage)
            {
                await tv.InvokeAsync("ParlorCallTime", party.Code);
                for (var i = 0; i < 100 && (await View()).Stage == stage; i++) await Task.Delay(100);
            }

            await tv.InvokeAsync("ParlorHostNext", party.Code, 1, 0); // enough read
            // Nobody taps, nobody in the cellar yet. Then a guest goes there, and the next night nobody taps either.
            await CallTime(HouseStage.Night);
            Guid? guest = null;
            foreach (var seat in phones.Keys) if (guest is null && (await Part(seat)).Part == HousePart.Guest) guest = seat;
            await phones.First(p => p.Key != guest).Value.InvokeAsync("HouseVote", 1, 1, guest!.Value);
            await CallTime(HouseStage.Day);
            Assert.Equal(HousePart.Guest, (await View()).Sent!.Part);
            await tv.InvokeAsync("ParlorHostNext", party.Code, 1, 1);
            await CallTime(HouseStage.Night);

            var suspect = phones.Keys.First(k => k != guest);
            await phones[guest.Value].InvokeAsync("HouseKnock", 1, 2, suspect);
            var view = await View();
            Assert.Equal((HouseStage.Day, 2), (view.Stage, view.Night));
            Assert.Equal(view.Seats.Single(s => s.SeatId == suspect).Name, view.Seats.Single(s => s.SeatId == guest).Knock);
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_round_of_mind_the_butler_tells_only_who_gives_the_clues_what_is_behind_the_doors()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.MindTheButler.Id, Pace.Normal);
            async Task<ButlerView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Butler!;
            async Task<ButlerPartView> Part(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Butler!;

            // One says no, the host asks on for the other, and the two who are asked then say yes.
            var asked = (await View()).Sides;
            await phones[asked[0].ClueGiver].InvokeAsync("ButlerPassPlan", 1);
            await tv.InvokeAsync("ButlerHostPassPlan", party.Code, 1, asked[1].ClueGiver);
            var givers = (await View()).Sides.Select(s => s.ClueGiver).ToList();
            Assert.Empty(givers.Intersect(asked.Select(s => s.ClueGiver)));
            foreach (var seat in givers) await phones[seat].InvokeAsync("ButlerTakePlan", 1);

            var guesser = asked[0].ClueGiver;
            Assert.Equal(ButlerStage.Clue, (await View()).Stage);
            Assert.All((await View()).Doors, d => Assert.Null(d.Kind));
            Assert.Empty((await Part(guesser)).Plan);
            var plan = (await Part(givers[0])).Plan;
            Assert.Equal(20, plan.Count);

            // Two of theirs, with a clue the host hides, and then they stop.
            var mine = plan.Where(d => d.Kind == DoorKind.Find && d.Side == 0).Select(d => d.Door).ToList();
            await phones[givers[0]].InvokeAsync("ButlerClue", 1, 0, "zzyzx", 2);
            await tv.InvokeAsync("ButlerHide", party.Code, 1, 0, true);
            Assert.Equal((null, 2), ((await View()).Clues[0].Text, (await View()).Clues[0].Count));
            for (var i = 0; i < 2; i++)
            {
                await phones[guesser].InvokeAsync("ButlerPoint", 1, 0, i, mine[i]);
                Assert.True((await Part(guesser)).CanOpen);
                await phones[guesser].InvokeAsync("ButlerOpen", 1, 0, i, mine[i]);
            }
            await phones[guesser].InvokeAsync("ButlerPoint", 1, 0, 2, MindTheButler.Stop);
            await phones[guesser].InvokeAsync("ButlerOpen", 1, 0, 2, MindTheButler.Stop);
            var view = await View();
            Assert.Equal((1, 1, 5, 2), (view.Turn, view.Up, view.Sides[0].Left, view.Doors.Count(d => d.Kind == DoorKind.Find)));

            // The other team opens the butler's door.
            var butler = plan.Single(d => d.Kind == DoorKind.Butler).Door;
            await phones[givers[1]].InvokeAsync("ButlerClue", 1, 1, "qwop", 1);
            await phones[asked[1].ClueGiver].InvokeAsync("ButlerPoint", 1, 1, 0, butler);
            await phones[asked[1].ClueGiver].InvokeAsync("ButlerOpen", 1, 1, 0, butler);
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((ButlerOutcome.Caught, 0, true), (over.Butler!.Outcome!.Value, over.Butler.Winner!.Value, over.BetweenRounds));
            Assert.Equal([0, 0, 3, 3], over.Players.Select(p => p.Score).Order());
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_hand_of_blackjack_hides_the_houses_second_card_until_everyone_has_played()
    {
        var (_, cookie, party) = await EveningAsync(ContentRating.Mature);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) phones.Add(await app.ConnectAsync((await JoinAsync(party.Code, name)).Token));
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.Blackjack.Id, Pace.NoClock, new RoundChoices(new CardTable(3, 8, true, 0)));
            async Task<BlackjackView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Blackjack!;
            static async Task<BlackjackTurnView> Turn(HubConnection phone) => (await phone.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Turn!;

            Assert.Contains("You have 200", (await Assert.ThrowsAsync<HubException>(() => phones[0].InvokeAsync("BlackjackBet", 1, 1, 5_000))).Message);
            Assert.Equal((3, 8), ((await View()).Hands!.Value, (await View()).Decks));
            Assert.Null(await phones[0].InvokeAsync<CardHint?>("CardsHint")); // nothing to decide yet
            await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync<CardHint?>("CardsHint")); // the TV has no cards
            for (var hand = 1; hand <= 3; hand++)
            {
                foreach (var phone in phones) await phone.InvokeAsync("BlackjackBet", 1, hand, Blackjack.MinBet);
                foreach (var phone in phones)
                    while (await Turn(phone) is { Moves.Count: > 0 } turn)
                    {
                        Assert.Single((await View()).House);
                        var hint = await phone.InvokeAsync<CardHint?>("CardsHint");
                        Assert.Contains(Enum.Parse<BlackjackMove>(hint!.Title), turn.Moves);
                        await phone.InvokeAsync("BlackjackPlay", 1, hand, turn.Step, BlackjackMove.Stand);
                    }
                var view = await View();
                Assert.Equal((BlackjackStage.Settled, hand, true), (view.Stage, view.Hand, view.House.Count >= 2));
                // Either end of the room can move on, and the second tap of the two changes nothing.
                await phones[1].InvokeAsync("NextHand", 1, hand);
                await tv.InvokeAsync("HostNextHand", party.Code, 1, hand);
            }
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((BlackjackStage.Scores, true), (over.Blackjack!.Stage, over.BetweenRounds));
            Assert.Contains(over.Players, p => p.Score == 3);

            // Once more, with no end to it until the host says so.
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.Blackjack.Id, Pace.NoClock, new RoundChoices(new CardTable(null, 4, false, 0)));
            Assert.Equal((null, false, false), ((await View()).Hands, (await View()).Last, (await View()).Hints));
            Assert.Contains("turned hints off", (await Assert.ThrowsAsync<HubException>(() => phones[0].InvokeAsync<CardHint?>("CardsHint"))).Message);
            await tv.InvokeAsync("HostLastHand", party.Code, 2);
            Assert.True((await View()).Last);
        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_hand_of_poker_keeps_everyones_cards_on_their_own_phone()
    {
        var (_, cookie, party) = await EveningAsync(ContentRating.Mature);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStart", party.Code, ParlorGames.Poker.Id, Pace.Normal);
            async Task<PokerView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Poker!;
            async Task<PokerCardsView> Cards(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Cards!;

            var dealt = new List<string>();
            foreach (var seat in phones.Keys) dealt.AddRange((await Cards(seat)).Cards);
            Assert.Equal(6, dealt.Distinct().Count());
            Assert.All((await View()).Players, p => Assert.Null(p.Cards));

            // One raises, one folds, one calls, and then they check it down to the cards.
            var first = (await View()).Up!.Value;
            foreach (var (seat, phone) in phones) Assert.Equal(seat == first, await phone.InvokeAsync<CardHint?>("CardsHint") is not null);
            await phones[first].InvokeAsync("PokerPlay", 1, (await Cards(first)).Turn, PokerMove.Raise, 100);
            var folder = (await View()).Up!.Value;
            await phones[folder].InvokeAsync("PokerPlay", 1, (await Cards(folder)).Turn, PokerMove.Fold, 0);
            while ((await View()).Up is { } up)
            {
                var me = await Cards(up);
                await phones[up].InvokeAsync("PokerPlay", 1, me.Turn, me.ToCall > 0 ? PokerMove.Call : PokerMove.Check, 0);
            }
            var view = await View();
            Assert.Equal((PokerStage.HandOver, 5, 210), (view.Stage, view.Board.Count, view.Pots.Sum(p => p.Chips)));
            Assert.Null(view.Players.Single(p => p.SeatId == folder).Cards);
            Assert.Equal(2, view.Players.Count(p => p.Cards is { Count: 2 }));
            await phones[folder].InvokeAsync("PokerShow", 1, 1);
            Assert.All((await View()).Players, p => Assert.NotNull(p.Cards));

            await tv.InvokeAsync("HostLastHand", party.Code, 1);
            await tv.InvokeAsync("HostNextHand", party.Code, 1, 1);
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((PokerStage.Scores, true, 3_000), (over.Poker!.Stage, over.BetweenRounds, over.Poker.Players.Sum(p => p.Chips)));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task At_a_poker_night_somebody_comes_late_another_steps_away_and_the_host_calls_a_break()
    {
        var (_, cookie, party) = await EveningAsync(ContentRating.Mature);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        async Task<Guid> Arrive(string name)
        {
            var seat = await JoinAsync(party.Code, name);
            phones[seat.SeatId] = await app.ConnectAsync(seat.Token);
            return seat.SeatId;
        }
        async Task<ParlorStageView> Tv() => await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
        async Task<ParlorPlayerScreen> Phone(Guid seat) => await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat");
        async Task FoldOut()
        {
            while ((await Tv()).Poker is { Stage: PokerStage.Betting, Up: { } up }) await phones[up].InvokeAsync("PokerPlay", 1, (await Phone(up)).Cards!.Turn, PokerMove.Fold, 0);
        }
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) await Arrive(name);
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.Poker.Id, Pace.NoClock, new RoundChoices(new CardTable(null, Night: true, Minutes: 30)));
            var night = (await Tv()).Poker!;
            Assert.Equal((1, 2 * PokerNight.StartWith), (night.Night!.Level, night.Pot + night.Players.Sum(p => p.Chips)));

            var cleo = await Arrive("Cleo");
            Assert.True((await Phone(cleo)).Seat!.CanSitDown);
            await phones[cleo].InvokeAsync("CardsSitDown", 1);
            Assert.True((await Phone(cleo)).Seat!.Coming);
            await tv.InvokeAsync("HostBreak", party.Code, 1, true);
            await FoldOut();
            Assert.Equal(new TableBreakView(On: true, Nobody: false), (await Tv()).Break);
            await phones[cleo].InvokeAsync("NextHand", 1, 1); // only the host can
            Assert.Equal(1, (await Tv()).Poker!.Hand);

            await tv.InvokeAsync("HostBreak", party.Code, 1, false);
            Assert.Equal((2, 3), ((await Tv()).Poker!.Hand, (await Tv()).Poker!.Players.Count));
            await phones[cleo].InvokeAsync("CardsStepAway", 1);
            Assert.True((await Tv()).Poker!.Players.Single(p => p.SeatId == cleo).Resting);
            await tv.InvokeAsync("HostLastHand", party.Code, 1);
            await FoldOut();
            await tv.InvokeAsync("HostNextHand", party.Code, 1, 2);
            Assert.Equal((PokerStage.Scores, true), ((await Tv()).Poker!.Stage, (await Tv()).BetweenRounds));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task The_room_votes_for_the_next_game_from_their_phones()
    {
        var (host, cookie) = await app.RegisterHostAsync($"votes-{Guid.NewGuid():N}@example.com");
        // Their usual way, from the settings: the evening begins with a vote.
        (await host.PutAsJsonAsync("/api/account/preferences", new HostPreferences { Parlor = new() { NextBy = NextBy.Vote } }, GameJson.Options)).EnsureSuccessStatusCode();
        var party = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/parlor", new CreateParlorPartyRequest(ContentRating.Family, PartyMode.SharedScreen), GameJson.Options));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var (ada, ben) = (await JoinAsync(party.Code, "Ada"), await JoinAsync(party.Code, "Ben"));
        await using var one = await app.ConnectAsync(ada.Token);
        await using var two = await app.ConnectAsync(ben.Token);

        await one.InvokeAsync("ParlorHearts", 1, new List<string> { ParlorGames.RingForService.Id, ParlorGames.SomewhereBetween.Id });
        var vote = (await two.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Stage.Vote!;
        Assert.Equal((true, false), (vote.Voters[0].Voted, vote.Voters[1].Voted));
        Assert.All(vote.Games, g => Assert.Null(g.Hearts)); // not yet
        Assert.Equal(2, (await one.InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Hearts!.Count);
        await two.InvokeAsync("ParlorHearts", 1, new List<string> { ParlorGames.SomewhereBetween.Id });
        await tv.InvokeAsync("ParlorCountHearts", party.Code, 1);
        var counted = (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Vote!;
        Assert.Equal((true, ParlorGames.SomewhereBetween.Id, 2), (counted.Counted, counted.Winner, counted.Games[0].Hearts));
    }

    [Fact]
    public async Task The_host_has_a_programme_made_for_the_evening()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        async Task<PlanView> Plan() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Plan!;
        Assert.Contains("Wait for your guests", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorPlan", party.Code, 60, Pace.Normal))).Message);
        foreach (var name in new[] { "Ada", "Ben", "Cleo", "Dev" }) await JoinAsync(party.Code, name);
        await tv.InvokeAsync("ParlorPlan", party.Code, 60, Pace.Normal);
        var plan = await Plan();
        Assert.InRange(plan.Left, 50, 65);
        await tv.InvokeAsync("ParlorSwapPlanned", party.Code, plan.Games[0].Id, Pace.Normal);
        Assert.NotEqual(plan.Games[0].GameId, (await Plan()).Games[0].GameId);
        await tv.InvokeAsync("ParlorDropPlanned", party.Code, plan.Games[1].Id);
        Assert.Equal(plan.Games.Count - 1, (await Plan()).Games.Count);
    }

    [Fact]
    public async Task A_family_plays_crazy_eights_with_everyones_cards_on_their_own_phone()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.CrazyEights.Id, Pace.NoClock, new RoundChoices(new CardTable(1, 6, true, 0)));
            async Task<EightsView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Eights!;
            async Task<EightsHandView> Hand(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Eights!;

            for (var i = 0; i < 300 && (await View()).Up is { } up; i++)
            {
                Assert.All((await View()).Players, p => Assert.Null(p.Cards));
                var me = await Hand(up);
                if (i == 0)
                {
                    Assert.Empty(me.Cards.Intersect((await Hand(phones.Keys.Single(k => k != up))).Cards));
                    foreach (var (seat, phone) in phones) Assert.Equal(seat == up, await phone.InvokeAsync<CardHint?>("CardsHint") is not null);
                }
                if (me.Fits.Count == 0) await phones[up].InvokeAsync("EightsDraw", 1, me.Turn);
                else await phones[up].InvokeAsync("EightsLay", 1, me.Turn, me.Fits[0], me.Fits[0][0] == '8' ? 'H' : (char?)null);
            }
            var view = await View();
            Assert.Equal(EightsStage.HandOver, view.Stage);
            Assert.All(view.Players, p => Assert.NotNull(p.Cards));
            await phones.Values.First().InvokeAsync("NextHand", 1, 1);
            var over = await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Assert.Equal((EightsStage.Scores, true), (over.Eights!.Stage, over.BetweenRounds));
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task Cheat_with_a_bot_plays_on_by_itself_and_shows_nothing_until_somebody_doubts_it()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new Dictionary<Guid, HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben" }) { var seat = await JoinAsync(party.Code, name); phones[seat.SeatId] = await app.ConnectAsync(seat.Token); }
            Assert.Contains("needs at least 3", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.Cheat.Id, Pace.NoClock, new RoundChoices(new CardTable(1, 6, true, 0))))).Message);
            await tv.InvokeAsync("ParlorStartWith", party.Code, ParlorGames.Cheat.Id, Pace.NoClock, new RoundChoices(new CardTable(1, 6, true, 1)));
            async Task<CheatView> View() => (await tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code)).Cheat!;
            async Task<CheatHandView> Hand(Guid seat) => (await phones[seat].InvokeAsync<ParlorPlayerScreen>("JoinSeat")).Cheat!;
            var bot = (await View()).Players.Single(p => p.Bot).SeatId;

            var (botPlayed, turned) = (false, false);
            for (var i = 0; i < 400 && !(botPlayed && turned); i++)
            {
                var view = await View();
                if (view.Stage == CheatStage.Playing && phones.TryGetValue(view.Up!.Value, out var mine))
                    await mine.InvokeAsync("CheatPutDown", 1, view.Turn, (await Hand(view.Up.Value)).Cards.Take(1).ToList());
                else if (view.Stage == CheatStage.Doubting)
                {
                    Assert.Equal((null, null), (view.Claim!.Cards, view.Claim.True));
                    botPlayed |= view.Claim.SeatId == bot;
                    foreach (var (seat, phone) in phones)
                        if ((await Hand(seat)).CanDoubt) { Assert.NotNull(await phone.InvokeAsync<CardHint?>("CardsHint")); await phone.InvokeAsync("CheatDoubt", 1, view.Turn, view.Claim.SeatId == bot); }
                }
                else if (view.Stage == CheatStage.Turned)
                {
                    turned = true;
                    Assert.Equal((view.Claim!.Count, true), (view.Claim.Cards!.Count, view.Claim.True is not null));
                    await phones.Values.First().InvokeAsync("ParlorNext", 1, view.Turn);
                    await tv.InvokeAsync("ParlorHostNext", party.Code, 1, view.Turn); // the second tap of the two changes nothing
                }
                else await Task.Delay(100); // the bot is thinking
            }
            Assert.True(botPlayed && turned);
        }
        finally
        {
            foreach (var phone in phones.Values) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task A_game_is_explained_first_and_dealt_once_it_has_been_read()
    {
        var (_, cookie, party) = await EveningAsync();
        await using var tv = await app.ConnectAsync(cookie: cookie);
        var phones = new List<HubConnection>();
        try
        {
            foreach (var name in new[] { "Ada", "Ben", "Cleo" }) phones.Add(await app.ConnectAsync((await JoinAsync(party.Code, name)).Token));
            Task<ParlorStageView> View() => tv.InvokeAsync<ParlorStageView>("WatchParty", party.Code);
            Task Start(ParlorGame game) => tv.InvokeAsync("ParlorStartWith", party.Code, game.Id, Pace.Quick, new RoundChoices(Explain: true));

            await Start(ParlorGames.FlockTogether);
            var view = await View();
            Assert.Equal((ParlorGames.FlockTogether.Id, 1, 3), (view.Rules!.Game.Id, view.Rules.Round, view.Rules.Readers.Count(r => !r.Ready)));
            Assert.Null(view.Flock); // no question until it's dealt

            // The host picks another game after all. A tap that was on its way for the first one counts for nothing.
            await phones[0].InvokeAsync("ParlorHaveRead", 1);
            await tv.InvokeAsync("ParlorPickAnother", party.Code, 1);
            Assert.Null((await View()).Rules);
            await phones[1].InvokeAsync("ParlorHaveRead", 1);
            await Start(ParlorGames.BlendIn);
            Assert.All((await View()).Rules!.Readers, r => Assert.False(r.Ready));

            // Everybody but one has read it, and the host won't wait. The last tap, a moment too late, is no harm.
            foreach (var phone in phones.Take(2)) await phone.InvokeAsync("ParlorHaveRead", 1);
            Assert.Equal((2, true), ((await View()).Rules!.Readers.Count(r => r.Ready), (await View()).Blend is null));
            await tv.InvokeAsync("ParlorBeginAnyway", party.Code, 1);
            await phones[2].InvokeAsync("ParlorHaveRead", 1);
            view = await View();
            Assert.Null(view.Rules);
            Assert.NotNull(view.Blend);

        }
        finally
        {
            foreach (var phone in phones) await phone.DisposeAsync();
        }
    }

    [Fact]
    public async Task Blackjack_and_poker_are_refused_at_a_family_party()
    {
        var (_, cookie, party) = await EveningAsync();
        foreach (var name in new[] { "Ada", "Ben" }) await JoinAsync(party.Code, name);
        await using var tv = await app.ConnectAsync(cookie: cookie);
        foreach (var game in new[] { ParlorGames.Blackjack, ParlorGames.Poker })
            Assert.Contains("for grown-ups", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("ParlorStart", party.Code, game.Id, Pace.Normal))).Message);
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
            ("ParlorHostTurn", [party.Code, 0, 0]), ("ParlorHide", [party.Code, 0, 0, true]), ("ParlorCountGuesses", [party.Code, 1, 0]),
            ("FlockMerge", [party.Code, 0, 1, 2]), ("FlockSplit", [party.Code, 0, 1]), ("FlockCount", [party.Code, 0]), ("FlockNext", [party.Code, 0]),
            ("FlockHide", [party.Code, 0, 1, true]),
            ("BlendHide", [party.Code, 1, 0, true]), ("SlipHostBegin", [party.Code, 1, 0]), ("SlipHostSettle", [party.Code, 1, 0, 1, true]),
            ("ButlerHostPassPlan", [party.Code, 1, Guid.NewGuid()]), ("ButlerHide", [party.Code, 1, 0, true]), ("ParlorHostNext", [party.Code, 1, 0]), ("WitHide", [party.Code, 1, 0, 0, true]), ("PinchHide", [party.Code, 1, 0, 0, true]), ("BetweenHide", [party.Code, 1, 0, true]),
            ("HostNextHand", [party.Code, 1, 1]), ("HostLastHand", [party.Code, 1]), ("ParlorStartWith", [party.Code, ParlorGames.Poker.Id, Pace.Normal, new RoundChoices()]), ("ParlorBeginAnyway", [party.Code, 1]), ("ParlorPickAnother", [party.Code, 1]), ("HostBreak", [party.Code, 1, true]),
            ("ParlorPickNextBy", [party.Code, NextBy.Vote]), ("ParlorCountHearts", [party.Code, 1]), ("ParlorPlan", [party.Code, 60, Pace.Normal]), ("ParlorSwapPlanned", [party.Code, 1, Pace.Normal]), ("ParlorDropPlanned", [party.Code, 1]),
            ("ParlorSitOut", [party.Code, Guid.NewGuid()]), ("LetBackIn", [party.Code, Guid.NewGuid(), true]),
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
        Assert.Equal(ParlorGames.All.Select(g => (g.Id, g.Title, g.AdultsOnly, g.HasBots)), games.Select(g => (g.Id, g.Title, g.AdultsOnly, g.HasBots)));
        Assert.All(games, g => Assert.True(g.Aim.Length > 0 && g.Steps.Count >= 3, $"{g.Title} has no rules to read")); // #194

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
