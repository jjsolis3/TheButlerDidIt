using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Escape.Rooms;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Api.Tests;

/// <summary>A host's usual party settings (#102): the host page starts from them.</summary>
public class HostPreferencesTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static readonly HostPreferences Mine = new()
    {
        Game = GameKind.EscapeRoom,
        Mystery = new() { Mode = PartyMode.PassAndPlay, Shelf = ContentRating.Family, Tone = Tone.Playful, UseAi = false, Tailor = false },
        Escape = new() { Mode = PartyMode.Remote, Shelf = ContentRating.Family, Minutes = 30, Difficulty = EscapeDifficulty.Hard, Puzzles = PuzzleChoice.Daily },
        // Poker until somebody has it all: "no number" is a choice of its own here, and mustn't come back as the usual one.
        Parlor = new()
        {
            Mode = PartyMode.Remote, Shelf = ContentRating.Mature, UseAi = false, Pace = Pace.Relaxed, Bells = RingStyle.FirstToRing,
            Hints = false, BlackjackHands = 10, BlackjackDecks = 8, PokerHands = null,
        },
    };

    private static async Task<HostPreferences> Read(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<HostPreferences>(GameJson.Options))!;
    }

    [Fact]
    public async Task A_host_saves_their_usual_settings_and_gets_them_back_and_nobody_else_does()
    {
        var (host, _) = await app.RegisterHostAsync($"p{Guid.NewGuid():N}@example.com");
        // Nothing saved yet: the same defaults the host page has always had.
        Assert.Equal(new HostPreferences(), await Read(await host.GetAsync("/api/account/preferences")));

        Assert.Equal(Mine, await Read(await host.PutAsJsonAsync("/api/account/preferences", Mine, GameJson.Options)));
        Assert.Equal(Mine, await Read(await host.GetAsync("/api/account/preferences")));
        // Every endpoint acts on the signed-in host: another host has their own (here, the defaults).
        var (other, _) = await app.RegisterHostAsync($"o{Guid.NewGuid():N}@example.com");
        Assert.Equal(new HostPreferences(), await Read(await other.GetAsync("/api/account/preferences")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/account/preferences")).StatusCode);

        // "Download my data" includes them.
        var export = JsonNode.Parse(await host.GetStringAsync("/api/account/export"))!;
        Assert.Equal("passAndPlay", export["partySettings"]!["mystery"]!["mode"]!.GetValue<string>());
        Assert.Equal(30, export["partySettings"]!["escape"]!["minutes"]!.GetValue<int>());
        Assert.Equal("relaxed", export["partySettings"]!["parlor"]!["pace"]!.GetValue<string>());
    }

    [Fact]
    public void Settings_saved_before_the_parlor_games_had_any_still_read()
    {
        // As an account from before #194 has them: the parlor games simply start the usual way.
        var old = new AppUser { Preferences = """{"game":"parlor","mystery":{"mode":"remote"},"escape":{"difficulty":"hard"}}""" };
        var read = HostPreferences.For(old);
        Assert.Equal((GameKind.Parlor, PartyMode.Remote, EscapeDifficulty.Hard), (read.Game, read.Mystery.Mode, read.Escape.Difficulty));
        Assert.Equal(new ParlorDefaults(), read.Parlor);
        Assert.Equal((6, 6, 10), (read.Parlor.BlackjackHands, read.Parlor.BlackjackDecks, read.Parlor.PokerHands));
    }

    [Fact]
    public async Task Settings_the_host_page_could_never_offer_are_refused()
    {
        var (host, _) = await app.RegisterHostAsync($"v{Guid.NewGuid():N}@example.com");
        async Task Refused(HostPreferences p, string why)
        {
            var res = await host.PutAsJsonAsync("/api/account/preferences", p, GameJson.Options);
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
            Assert.Contains(why, await res.Content.ReadAsStringAsync());
        }
        await Refused(new() { Mystery = new() { Shelf = ContentRating.Mature, Tone = Tone.Playful } }, "Funny is a tone for Family");
        await Refused(new() { Mystery = new() { Shelf = ContentRating.Family, Tone = Tone.Clean } }, "Mixed company");
        await Refused(new() { Escape = new() { Minutes = 50 } }, "30, 45 or 60");
        await Refused(new() { Escape = new() { Puzzles = PuzzleChoice.Replay } }, "today's challenge");
        await Refused(new() { Escape = new() { Mode = PartyMode.PassAndPlay } }, "together or on a video call");
        await Refused(new() { Parlor = new() { Mode = PartyMode.PassAndPlay } }, "together or on a video call");
        await Refused(new() { Parlor = new() { BlackjackDecks = 5 } }, "4, 6 or 8 decks");
        await Refused(new() { Parlor = new() { PokerHands = 51 } }, "1 to 50 hands");
        await Refused(new() { Parlor = new() { PokerNightMinutes = 45 } }, "how long a poker night takes");
        await Refused(new() { Parlor = new() { NextBy = (NextBy)9 } }, "who picks the next game");
        // A made-up value never reaches the account.
        var junk = await host.PutAsync("/api/account/preferences",
            new StringContent("""{"game":"bingo"}""", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, junk.StatusCode);
        Assert.Equal(new HostPreferences(), await Read(await host.GetAsync("/api/account/preferences")));
    }
}
