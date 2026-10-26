using System.Security.Claims;
using ButlerDidIt.Api.Auth;
using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Api.Media;
using ButlerDidIt.Api.Parties;
using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Escape.Rooms;
using ButlerDidIt.Game;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ButlerDidIt.Api.Kit;

/// <summary>What the host's kit panel shows (#153): how many envelopes this game has, and whether the party plays with them.</summary>
public sealed record EscapeKitInfo(int Envelopes, bool Printed);

/// <summary>
/// The printable escape kit (#153): an escape party's handouts, each a page for its own envelope, and labels for the
/// envelopes. Built from the party's own puzzle set (its seed, length and difficulty), so a coded note on paper matches
/// the code the game checks, and the numbers match what the screens say to open. Host only: it has every handout,
/// including those of puzzles the group hasn't found yet. No answers: the host often plays too, and hints cover being stuck.
/// </summary>
public static class EscapeKit
{
    private static readonly string Ink = "#2b2118";
    private static readonly string Accent = "#8a6a2f";

    /// <summary>
    /// Lato is QuestPDF's own font. The cipher symbols (◆ ★ ⚓) come from DejaVu Sans, which ships with the app (Fonts/,
    /// where QuestPDF finds it). Emoji, like a final lock's marks (🐚 🦜), come from Noto Color Emoji when the server has
    /// it: the Docker image installs it, and at 10 MB it's too big to keep in the repository. Without it they print blank.
    /// </summary>
    private static readonly string[] FontFamilies = Families();

    /// <summary>Where the fonts-noto-color-emoji package puts the font (Ubuntu and Debian alike).</summary>
    private const string EmojiFont = "/usr/share/fonts/truetype/noto/NotoColorEmoji.ttf";

    private static string[] Families()
    {
        // QuestPDF refuses a family it doesn't know, so the emoji font is named only once it's registered.
        if (!File.Exists(EmojiFont)) return [Fonts.Lato, "DejaVu Sans"];
        FontManager.RegisterFontFromFile(EmojiFont);
        return [Fonts.Lato, "DejaVu Sans", "Noto Color Emoji"];
    }

    public static void MapEscapeKitEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/parties/{code}/escape-kit", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, EscapeCatalog rooms, CancellationToken ct) =>
            await GameAsync(code, user, parties, db, rooms, ct) is { } game
                ? Results.Ok(new EscapeKitInfo(Handouts.Envelopes(game.Room).Count, game.State.PrintedHandouts))
                : Results.NotFound())
            .RequireAuthorization(AuthPolicies.Host);

        app.MapGet("/api/parties/{code}/escape-kit.pdf", async (string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, EscapeCatalog rooms,
            IMediaStore store, CancellationToken ct) =>
        {
            if (await GameAsync(code, user, parties, db, rooms, ct) is not { } game) return Results.NotFound();
            var envelopes = Handouts.Envelopes(game.Room);
            if (envelopes.Count == 0) return Results.Problem("This room has no handouts to print.", statusCode: 404);

            var art = await rooms.ArtAsync(db, game.Party.ScenarioId, parties.Now, ct);
            var images = new ImageLoader(db, store);
            var pictures = new Dictionary<string, byte[]?>();
            foreach (var e in envelopes.Where(e => e.Puzzle.Handout!.Picture is not null))
                pictures[e.Puzzle.Id] = await images.LoadAsync(art.GetValueOrDefault(EscapeArt.Handout(e.Puzzle.Id)), ct);
            var pdf = Pdf(game.Room, game.Party.Code, envelopes, pictures);
            return Results.File(pdf, "application/pdf", $"{Slug(game.Room.Title)}-escape-kit.pdf");
        }).RequireAuthorization(AuthPolicies.Host);
    }

    private sealed record Game(Party Party, EscapeState State, EscapeRoom Room);

    /// <summary>An escape party of this host's, and its room as this game plays it. Anyone else's, or a mystery, looks like nothing (404).</summary>
    private static async Task<Game?> GameAsync(string code, ClaimsPrincipal user, PartyService parties, AppDbContext db, EscapeCatalog rooms, CancellationToken ct)
    {
        var party = await parties.FindByCodeAsync(code, ct);
        if (party is null || party.Kind != GameKind.EscapeRoom || party.HostUserId != user.FindFirstValue(ClaimTypes.NameIdentifier)) return null;
        if (await rooms.FindAsync(db, party.ScenarioId, ct) is not { } template) return null;
        var state = GameJson.Deserialize<EscapeState>(party.State);
        return new Game(party, state, EscapeEngine.RoomFor(state, template));
    }

    public static byte[] Pdf(EscapeRoom room, string partyCode, IReadOnlyList<Envelope> envelopes, IReadOnlyDictionary<string, byte[]?> pictures) =>
        Document.Create(doc =>
        {
            // The host's page: what to do, and a label for each envelope to cut out.
            doc.Page(page =>
            {
                Setup(page);
                page.Content().Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("ESCAPE KIT").FontSize(10).LetterSpacing(0.2f).FontColor(Accent);
                    col.Item().Text(room.Title).FontSize(26).Bold();
                    col.Item().Text($"For party {partyCode} only: its puzzles are made for this game, so print a new kit for every party.").Italic();
                    col.Item().Text(text =>
                    {
                        text.Span("Cut out the labels below and stick one on each envelope. Put each handout page in the envelope with its number, ");
                        text.Span("without reading it").Bold();
                        text.Span(". Keep the envelopes by the TV, or hide them around the room. During the game, the screens say which one to open and when.");
                    });
                    col.Item().Text("Lost one? From the TV, put the handouts on the screens instead: the game carries on.").FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).Table(table =>
                    {
                        table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); });
                        foreach (var e in envelopes)
                        {
                            table.Cell().Padding(6).Border(1).BorderColor(Accent).Padding(12).Column(label =>
                            {
                                label.Item().AlignCenter().Text($"ENVELOPE {e.Number}").FontSize(22).Bold().FontColor(Accent);
                                label.Item().AlignCenter().Text(e.Puzzle.Handout!.Title).FontSize(13);
                                label.Item().PaddingTop(4).AlignCenter().Text("Open only when the screen tells you.").FontSize(9).Italic();
                            });
                        }
                    });
                });
                Footer(page, room);
            });

            // One page per handout, to fold into its envelope.
            foreach (var e in envelopes)
            {
                var h = e.Puzzle.Handout!;
                doc.Page(page =>
                {
                    Setup(page);
                    page.Content().Column(col =>
                    {
                        col.Spacing(12);
                        col.Item().Text($"ENVELOPE {e.Number}").FontSize(10).LetterSpacing(0.2f).FontColor(Accent);
                        col.Item().Text(h.Title).FontSize(24).Bold();
                        if (pictures.GetValueOrDefault(e.Puzzle.Id) is { } picture) col.Item().MaxHeight(9, Unit.Centimetre).AlignCenter().Image(picture).FitArea();
                        // Line breaks as written: a letter, a list, a grid of symbols.
                        if (h.Text.Length > 0) col.Item().PaddingTop(4).Text(h.Text).FontSize(15).LineHeight(1.5f);
                    });
                    Footer(page, room);
                });
            }
        }).GeneratePdf();

    private static void Setup(PageDescriptor page)
    {
        page.Size(PageSizes.A4);
        page.Margin(1.6f, Unit.Centimetre);
        page.DefaultTextStyle(t => t.FontFamily(FontFamilies).FontSize(11).FontColor(Ink).LineHeight(1.3f));
    }

    private static void Footer(PageDescriptor page, EscapeRoom room) =>
        page.Footer().AlignCenter().Text($"The Butler Did It · {room.Title}").FontSize(8).FontColor(Colors.Grey.Medium);

    private static string Slug(string title) =>
        new string(title.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray()).Trim('-');
}
