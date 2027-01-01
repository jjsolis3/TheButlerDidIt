using ButlerDidIt.Escape.Engine;
using ButlerDidIt.Escape.Rooms;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Tests.Shared;

namespace ButlerDidIt.Escape.Tests;

/// <summary>
/// Handouts (#153), played in the Lookout with three of its deck's puzzles given one: the knot board's chart (in sight
/// when the deck opens), the bottle's note (found by solving the knots, with a picture) and the far shore's sketch (only
/// in 45-minute games). Each shows on its puzzle's card, or, when the host prints the escape kit, waits in a numbered envelope.
/// </summary>
public class HandoutTests
{
    private static readonly Lazy<EscapeRoom> Loaded = new(() =>
    {
        var lookout = GameJson.Deserialize<EscapeRoom>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "the-lookout.json")));
        return lookout with
        {
            Puzzles = lookout.Puzzles.Select(p => p.Id switch
            {
                "knots" => p with { Handout = new EscapeHandout { Title = "A knot chart", Text = "Reef, bowline, sheet bend: tie them all." } },
                "bottle" => p with
                {
                    Handout = new EscapeHandout { Title = "A note in a bottle", Text = "The ink has run, but one line is clear: look to the reef.", Picture = "A rolled note in a green glass bottle" },
                },
                "shore" => p with { Handout = new EscapeHandout { Title = "A sketch of the coast", Text = "Three palms, a rock like a hat, and something shining." } },
                _ => p,
            }).ToList(),
        };
    });

    private static EscapeRoom Room => Loaded.Value;
    private static readonly DateTimeOffset T0 = new(2026, 10, 31, 20, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ada = Guid.NewGuid(), Ben = Guid.NewGuid();
    private static readonly Dictionary<string, string> Art = new() { [EscapeArt.Handout("bottle")] = "/media/assets/bottle-picture" };

    /// <summary>A game on the deck: the hatch is open.</summary>
    private static EscapeState OnDeck(bool printed = false, int? minutes = null)
    {
        var s = EscapeEngine.NewGame(7, minutes: minutes, printedHandouts: printed);
        s = EscapeEngine.Apply(s, Room, new AddEscapePlayer(T0, Ada, "Ada", true, false));
        s = EscapeEngine.Apply(s, Room, new AddEscapePlayer(T0, Ben, "Ben", false, false));
        s = EscapeEngine.Apply(s, Room, new StartEscape(T0));
        return EscapeEngine.Apply(s, Room, new SubmitAnswer(T0, Ada, "hatch", "please"));
    }

    private static EscapeState SolveKnots(EscapeState s) =>
        EscapeEngine.Apply(s, Room, new SubmitAnswer(T0, Ada, "knots", EscapeEngine.RoomFor(s, Room).FindPuzzle("knots")!.Answers[0]));

    private static EscapeHandoutView? HandoutOf(EscapeState s, string puzzle) =>
        EscapeProjector.Stage(s, Room, T0, Art).Puzzles.Single(p => p.Id == puzzle).Handout;

    /// <summary>Everything the TV and both phones receive, as text.</summary>
    private static List<string> Screens(EscapeState s) =>
        new[] { Ada, Ben }.Select(seat => ViewText.Decoded(GameJson.Serialize(EscapeProjector.Player(s, Room, seat, T0, Art))))
            .Prepend(ViewText.Decoded(GameJson.Serialize(EscapeProjector.Stage(s, Room, T0, Art)))).ToList();

    [Fact]
    public void The_lookout_with_handouts_is_still_valid_at_every_length_and_difficulty() => Assert.Empty(EscapeRoomValidator.Validate(Room));

    [Fact]
    public void Envelopes_are_numbered_in_the_order_the_game_plays_them_and_only_for_the_puzzles_it_keeps()
    {
        var long_ = Handouts.Envelopes(EscapeEngine.RoomFor(EscapeEngine.NewGame(7, minutes: 45), Room));
        Assert.Equal([(1, "knots"), (2, "bottle"), (3, "shore")], long_.Select(e => (e.Number, e.Puzzle.Id)));
        // A 30-minute game leaves the far shore out, so it has no envelope (and no gap in the numbers).
        var short_ = Handouts.Envelopes(EscapeEngine.RoomFor(EscapeEngine.NewGame(7, minutes: 30), Room));
        Assert.Equal([(1, "knots"), (2, "bottle")], short_.Select(e => (e.Number, e.Puzzle.Id)));
    }

    [Fact]
    public void On_the_screens_a_handout_shows_on_its_card_once_its_puzzle_is_in_sight_and_never_before()
    {
        var s = OnDeck();
        var chart = HandoutOf(s, "knots")!;
        Assert.Equal(("A knot chart", (int?)null, "Reef, bowline, sheet bend: tie them all."), (chart.Title, chart.EnvelopeNumber, chart.Text));
        Assert.Null(chart.PictureUrl); // it has no picture

        // The bottle is out of sight: nothing of its handout reaches any screen, not even its picture.
        foreach (var screen in Screens(s))
        {
            Assert.DoesNotContain("A note in a bottle", screen);
            Assert.DoesNotContain("look to the reef", screen);
            Assert.DoesNotContain("/media/assets/bottle-picture", screen);
        }

        // Solving the knots brings it into sight, with its picture and what the picture shows, for anyone who can't see it.
        var note = HandoutOf(SolveKnots(s), "bottle")!;
        Assert.Equal(("/media/assets/bottle-picture", "A rolled note in a green glass bottle"), (note.PictureUrl, note.Picture));
        Assert.Contains("look to the reef", note.Text);
        Assert.DoesNotContain(s.Feed, f => f.Text.Contains("envelope"));
    }

    [Fact]
    public void With_the_kit_printed_the_cards_and_the_ticker_say_which_envelope_to_open_and_nothing_more()
    {
        var s = OnDeck(printed: true);
        Assert.True(EscapeProjector.Stage(s, Room, T0).PrintedHandouts);
        Assert.Contains(s.Feed, f => f.Text == "📩 Open envelope 1: A knot chart.");
        var chart = HandoutOf(s, "knots")!;
        Assert.Equal(("A knot chart", (int?)1, (string?)null, (string?)null), (chart.Title, chart.EnvelopeNumber, chart.Text, chart.PictureUrl));

        s = SolveKnots(s);
        Assert.Contains(s.Feed, f => f.Text == "📩 Open envelope 2: A note in a bottle.");
        Assert.Equal(2, HandoutOf(s, "bottle")!.EnvelopeNumber);
        // The paper has the rest: sending it too would let the group skip the envelope.
        foreach (var screen in Screens(s))
        {
            Assert.DoesNotContain("tie them all", screen);
            Assert.DoesNotContain("look to the reef", screen);
            Assert.DoesNotContain("/media/assets/bottle-picture", screen);
        }
    }

    [Fact]
    public void The_host_can_put_the_handouts_on_the_screens_at_any_time_but_print_them_only_before_the_clock_starts()
    {
        var lobby = EscapeEngine.NewGame(7);
        lobby = EscapeEngine.Apply(lobby, Room, new SetPrintedHandouts(T0, true));
        Assert.True(lobby.PrintedHandouts);
        lobby = EscapeEngine.Apply(lobby, Room, new SetPrintedHandouts(T0, false));
        Assert.False(lobby.PrintedHandouts);
        // A room without handouts has nothing to print.
        var plain = Room with { Puzzles = Room.Puzzles.Select(p => p with { Handout = null }).ToList() };
        Assert.Contains("no handouts", Assert.Throws<GameRuleException>(() => EscapeEngine.Apply(lobby, plain, new SetPrintedHandouts(T0, true))).Message);

        var s = OnDeck(printed: true);
        Assert.Contains("before the clock starts", Assert.Throws<GameRuleException>(() => EscapeEngine.Apply(OnDeck(), Room, new SetPrintedHandouts(T0, true))).Message);
        // An envelope went missing: everything goes on the screens.
        s = EscapeEngine.Apply(s, Room, new SetPrintedHandouts(T0, false));
        Assert.Contains(s.Feed, f => f.Text.StartsWith("📄 The handouts are on the screens now"));
        Assert.Equal("Reef, bowline, sheet bend: tie them all.", HandoutOf(s, "knots")!.Text);

        var over = EscapeEngine.Apply(s, Room, new EscapeTick(T0.AddHours(2)));
        Assert.Equal(EscapePhase.Failed, over.Phase);
        Assert.Throws<GameRuleException>(() => EscapeEngine.Apply(over, Room, new SetPrintedHandouts(T0, false)));
    }

    // ------------------------------------------------------------------ what a handout can carry

    /// <summary>A room whose bottle holds a coded word, written on its handout rather than its card.</summary>
    private static EscapeRoom WithCodedNote(string handoutText, string? variantText = null) => Room with
    {
        Puzzles = Room.Puzzles.Select(p => p.Id != "bottle" ? p : p with
        {
            Prompt = "The note in the bottle is in code. Read it backwards through the alphabet.",
            Generator = new PuzzleGenerator { Type = GeneratorType.Cipher, Cipher = CipherType.Mirror, Words = ["coral", "pearl", "shell", "conch"] },
            Answers = [],
            Variants = variantText is null ? [] : [new PuzzleVariant { HandoutText = variantText }, new PuzzleVariant()],
            Handout = new EscapeHandout { Title = "A note in a bottle", Text = handoutText },
        }).ToList(),
    };

    [Fact]
    public void A_coded_message_can_be_on_the_handout_and_it_changes_with_every_puzzle_set()
    {
        var room = WithCodedNote("Smudged letters: {cipher}");
        Assert.Empty(EscapeRoomValidator.Validate(room, seeds: 20));
        var notes = Enumerable.Range(0, 30).Select(seed => RoomVariants.Build(room, seed).FindPuzzle("bottle")!).ToList();
        Assert.All(notes, p => Assert.DoesNotContain("{cipher}", p.Handout!.Text));
        Assert.True(notes.Select(p => p.Handout!.Text).Distinct().Count() > 1, "the coded word changes from set to set");
        // The card still reads as written: the code is on the paper.
        Assert.All(notes, p => Assert.DoesNotContain("Smudged", p.Prompt));

        // A variant can bring its own handout text.
        var varied = WithCodedNote("Smudged letters: {cipher}", variantText: "Scratched into the cork: {cipher}");
        Assert.Empty(EscapeRoomValidator.Validate(varied, seeds: 20));
        Assert.Equal(2, Enumerable.Range(0, 30).Select(seed => RoomVariants.Build(varied, seed).FindPuzzle("bottle")!.Handout!.Text.Split(':')[0]).Distinct().Count());
    }

    [Fact]
    public void The_validator_wants_the_code_somewhere_a_title_on_every_envelope_and_never_the_answer_on_a_handout()
    {
        Assert.Contains(EscapeRoomValidator.Validate(WithCodedNote("Nothing useful here."), seeds: 3), e => e.Contains("the prompt or the handout must include {cipher}"));
        Assert.Contains(EscapeRoomValidator.Validate(WithCodedNote("It says {answer}, plain as day."), seeds: 3), e => e.Contains("can't show {answer}"));

        var untitled = Room with { Puzzles = Room.Puzzles.Select(p => p.Id == "knots" ? p with { Handout = new EscapeHandout { Title = " ", Text = "Knots" } } : p).ToList() };
        Assert.Contains(EscapeRoomValidator.Validate(untitled, seeds: 1), e => e.Contains("a handout needs a title"));
        var blank = Room with { Puzzles = Room.Puzzles.Select(p => p.Id == "knots" ? p with { Handout = new EscapeHandout { Title = "Chart" } } : p).ToList() };
        Assert.Contains(EscapeRoomValidator.Validate(blank, seeds: 1), e => e.Contains("needs some text or a picture"));
        var orphan = Room with
        {
            Puzzles = Room.Puzzles.Select(p => p.Id == "hatch" ? p with { Variants = [new PuzzleVariant { HandoutText = "Hello" }] } : p).ToList(),
        };
        Assert.Contains(EscapeRoomValidator.Validate(orphan, seeds: 1), e => e.Contains("the puzzle has no handout"));
    }

    [Fact]
    public void A_key_written_on_a_handout_is_found_when_its_puzzle_comes_into_sight()
    {
        // The bottle's note carries the key to a shift cipher on the knot board's own card.
        var room = Room with
        {
            Puzzles = Room.Puzzles.Select(p => p.Id switch
            {
                "knots" => p with
                {
                    Kind = PuzzleKind.Text,
                    Prompt = "The knot board spells a word in code: {cipher}",
                    Generator = new PuzzleGenerator { Type = GeneratorType.Cipher, Cipher = CipherType.Shift, Words = ["anchor", "rudder", "galley"] },
                    Answers = [],
                    Handout = new EscapeHandout { Title = "The bosun's crib sheet", Text = "Shift every letter back by {key:knots}." },
                },
                _ => p,
            }).ToList(),
        };
        Assert.Empty(EscapeRoomValidator.Validate(room, seeds: 20));
        var built = RoomVariants.Build(room, 7);
        Assert.Equal(["puzzle:knots"], built.FindPuzzle("knots")!.KeyAt);
        Assert.DoesNotContain("{key:", built.FindPuzzle("knots")!.Handout!.Text);
    }
}
