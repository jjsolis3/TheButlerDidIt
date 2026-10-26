using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.RegularExpressions;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Endpoints;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Api.Kit;
using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Escape.Rooms;
using ButlerDidIt.Game;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace ButlerDidIt.Api.Tests;

/// <summary>
/// Handouts and the printable escape kit (#153), with the Pirate Ship: the cook's riddle in the galley, the captain's
/// letter in the cabin and the message in the bottle on the deck.
/// </summary>
public class EscapeKitTests(MediaFactory app) : IClassFixture<MediaFactory>
{
    private static Task<T> Read<T>(HttpResponseMessage res) => RoomMedia.Read<T>(res);

    private static async Task<PartyInfo> PartyAsync(HttpClient host, string room = "the-pirate-ship", bool print = false, PartyMode mode = PartyMode.SharedScreen) =>
        await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties/escape",
            new CreateEscapePartyRequest(room, mode, UseAi: false, Minutes: 45, PrintHandouts: print), GameJson.Options));

    /// <summary>A PDF's pages, by their page objects (QuestPDF writes them uncompressed).</summary>
    private static int Pages(byte[] pdf) => Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").Count;

    [Fact]
    public void The_kit_has_a_font_for_every_cipher_symbol()
    {
        // Next to the app, where QuestPDF finds fonts: a symbol it can't draw would print blank, and the puzzle with it.
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", "DejaVuSans.ttf"));
        var missing = PuzzleGenerators.Symbols.Where(s => !HasGlyph(font, char.ConvertToUtf32(s, 0))).ToList();
        Assert.True(missing.Count == 0, $"DejaVu Sans has no {string.Join(" ", missing)}");
        Assert.True(HasGlyph(font, 'A') && !HasGlyph(font, 0x231B)); // and the check can tell (⌛ isn't in it)
    }

    /// <summary>
    /// Whether a TrueType font maps a character (in the Basic Multilingual Plane) to a glyph: its "cmap" table's
    /// Windows Unicode subtable (format 4), which maps runs of characters to glyph numbers. Glyph 0 means "missing".
    /// </summary>
    private static bool HasGlyph(byte[] ttf, int ch)
    {
        ushort U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(ttf.AsSpan(at));
        uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(ttf.AsSpan(at));
        var cmap = Enumerable.Range(0, U16(4)).Select(i => 12 + 16 * i)
            .Where(t => Encoding.ASCII.GetString(ttf, t, 4) == "cmap").Select(t => (int)U32(t + 8)).Single();
        var table = cmap + Enumerable.Range(0, U16(cmap + 2)).Select(i => cmap + 4 + 8 * i)
            .Where(r => U16(r) == 3 && U16(r + 2) == 1).Select(r => (int)U32(r + 4)).Single();
        Assert.Equal(4, U16(table));
        var segments = U16(table + 6) / 2;
        // Four arrays, one entry per run: where it ends, where it starts, and how its glyph numbers are found.
        int Ends(int i) => table + 14 + 2 * i;
        int Starts(int i) => Ends(i) + 2 * segments + 2;
        int Deltas(int i) => Starts(i) + 2 * segments;
        int Ranges(int i) => Deltas(i) + 2 * segments;
        for (var i = 0; i < segments; i++)
        {
            if (ch > U16(Ends(i))) continue;
            if (ch < U16(Starts(i))) return false;
            if (U16(Ranges(i)) == 0) return (ushort)(ch + U16(Deltas(i))) != 0;
            var glyph = U16(Ranges(i) + U16(Ranges(i)) + 2 * (ch - U16(Starts(i))));
            return glyph != 0 && (ushort)(glyph + U16(Deltas(i))) != 0;
        }
        return false;
    }

    [Fact]
    public async Task A_room_with_handouts_is_on_the_shelf_as_printable_and_one_without_is_not()
    {
        var shelf = GameJson.Deserialize<List<EscapeRoomSummary>>(await app.CreateClient().GetStringAsync("/api/escape-rooms"));
        Assert.True(shelf.Single(r => r.Id == "the-pirate-ship").Printable);
        Assert.False(shelf.Single(r => r.Id == "the-workshop").Printable);
    }

    [Fact]
    public async Task The_host_prints_a_kit_made_for_their_party_and_nobody_else_can()
    {
        var (host, cookie) = await RoomMedia.HostAsync(app);
        var party = await PartyAsync(host, print: true);
        Assert.Equal(new EscapeKitInfo(3, Printed: true), await Read<EscapeKitInfo>(await host.GetAsync($"/api/parties/{party.Code}/escape-kit")));

        var pdf = await host.GetAsync($"/api/parties/{party.Code}/escape-kit.pdf");
        Assert.True(pdf.IsSuccessStatusCode, $"{(int)pdf.StatusCode}: {await pdf.Content.ReadAsStringAsync()}");
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
        var bytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal(4, Pages(bytes)); // the labels, and one page per envelope

        // Another host's party looks like no party at all, and so does a mystery's.
        var (other, _) = await RoomMedia.HostAsync(app);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/parties/{party.Code}/escape-kit")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/parties/{party.Code}/escape-kit.pdf")).StatusCode);
        var mystery = await Read<PartyInfo>(await host.PostAsJsonAsync("/api/parties",
            new CreatePartyRequest("death-at-blackwood-manor", PartyMode.SharedScreen, null, UseAi: false), GameJson.Options));
        Assert.Equal(HttpStatusCode.NotFound, (await host.GetAsync($"/api/parties/{mystery.Code}/escape-kit.pdf")).StatusCode);

        // A room without handouts has nothing to print, and a party on a video call never plays with paper.
        var workshop = await PartyAsync(host, "the-workshop", print: true);
        Assert.Equal(new EscapeKitInfo(0, Printed: false), await Read<EscapeKitInfo>(await host.GetAsync($"/api/parties/{workshop.Code}/escape-kit")));
        Assert.Contains("no handouts", await (await host.GetAsync($"/api/parties/{workshop.Code}/escape-kit.pdf")).Content.ReadAsStringAsync());
        var call = await PartyAsync(host, print: true, mode: PartyMode.Remote);
        Assert.False((await Read<EscapeKitInfo>(await host.GetAsync($"/api/parties/{call.Code}/escape-kit"))).Printed);
        // Nor can the host switch it on from the TV's lobby afterwards.
        await using var tv = await app.ConnectAsync(cookie: cookie);
        Assert.Contains("video call", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("EscapeHandouts", call.Code, true))).Message);
    }

    [Fact]
    public async Task A_handout_shows_on_its_card_with_its_picture_and_the_host_can_put_a_printed_kit_back_on_the_screens()
    {
        // The admin gives the cook's riddle a picture: its place is in the galley's media, under the handout's title.
        var admin = await app.AdminAsync();
        var media = await Read<RoomMediaView>(await RoomMedia.UploadAsync(admin, "the-pirate-ship", EscapeArt.Handout("apple-barrel"), RoomMedia.Png(800, 600), "image/png"));
        var slot = media.Slots.Single(s => s.Key == EscapeArt.Handout("apple-barrel"));
        Assert.Equal(("galley", "The cook's riddle"), (slot.StageId, slot.Handout));
        Assert.NotNull(slot.Url);
        Assert.Contains(media.Slots, s => s.Key == EscapeArt.Handout("bottle-message") && s.StageId == "deck");

        var (host, cookie) = await RoomMedia.HostAsync(app);
        var party = await PartyAsync(host);
        var seat = await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{party.Code}/join", new JoinRequest("Ada")));
        await using var tv = await app.ConnectAsync(cookie: cookie);
        await using var phone = await app.ConnectAsync(seat.Token);
        await tv.InvokeAsync("EscapeStart", party.Code);

        var riddle = (await tv.InvokeAsync<EscapeStageView>("WatchParty", party.Code)).Puzzles.Single(p => p.Id == "apple-barrel").Handout!;
        Assert.Equal(("The cook's riddle", (int?)null, slot.Url), (riddle.Title, riddle.EnvelopeNumber, riddle.PictureUrl));
        Assert.StartsWith("Carved into the lid of the barrel:", riddle.Text);
        Assert.Contains("riddle carved into it", riddle.Picture); // what the picture shows, for anyone who can't see it

        // Printing is chosen before the clock starts; once it runs, a guest can't change it, and the host can only go back to the screens.
        var printed = await PartyAsync(host, print: true);
        var guest = await Read<SeatResponse>(await app.CreateClient().PostAsJsonAsync($"/api/parties/{printed.Code}/join", new JoinRequest("Ben")));
        await using var guestPhone = await app.ConnectAsync(guest.Token);
        await tv.InvokeAsync("EscapeStart", printed.Code);
        var card = (await tv.InvokeAsync<EscapeStageView>("WatchParty", printed.Code)).Puzzles.Single(p => p.Id == "apple-barrel").Handout!;
        Assert.Equal((1, (string?)null, (string?)null), (card.EnvelopeNumber, card.Text, card.PictureUrl));
        Assert.Contains("Only the host", (await Assert.ThrowsAsync<HubException>(() => guestPhone.InvokeAsync("EscapeHandouts", printed.Code, false))).Message);
        Assert.Contains("before the clock starts", (await Assert.ThrowsAsync<HubException>(() => tv.InvokeAsync("EscapeHandouts", party.Code, true))).Message);

        await tv.InvokeAsync("EscapeHandouts", printed.Code, false);
        var back = await tv.InvokeAsync<EscapeStageView>("WatchParty", printed.Code);
        Assert.False(back.PrintedHandouts);
        Assert.StartsWith("Carved into the lid of the barrel:", back.Puzzles.Single(p => p.Id == "apple-barrel").Handout!.Text);
        Assert.False((await Read<EscapeKitInfo>(await host.GetAsync($"/api/parties/{printed.Code}/escape-kit"))).Printed);
    }
}
