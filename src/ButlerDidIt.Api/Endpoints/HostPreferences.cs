using ButlerDidIt.Api.Data;
using ButlerDidIt.Api.Escape;
using ButlerDidIt.Escape.Rooms;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Api.Endpoints;

/// <summary>
/// A host's usual party settings (#102), so the host page starts from them instead of the same defaults every time.
/// Kept as one jsonb document on the host (<see cref="AppUser.Preferences"/>): it's always read and written whole and
/// never searched, so a new setting is a new property with a default, with no migration. An old document simply lacks
/// it and gets the default.
/// </summary>
public sealed record HostPreferences
{
    /// <summary>Which game the host page opens on.</summary>
    public GameKind Game { get; init; } = GameKind.Mystery;
    public MysteryDefaults Mystery { get; init; } = new();
    public EscapeDefaults Escape { get; init; } = new();
    public ParlorDefaults Parlor { get; init; } = new();

    /// <summary>The host's settings, or the defaults when they've saved none (or what's stored no longer reads).</summary>
    public static HostPreferences For(AppUser user)
    {
        if (string.IsNullOrWhiteSpace(user.Preferences)) return new();
        try
        {
            return GameJson.Deserialize<HostPreferences>(user.Preferences) ?? new();
        }
        catch (System.Text.Json.JsonException)
        {
            return new(); // a setting renamed since: start over rather than break the host page
        }
    }

    /// <summary>What's wrong with these settings, or null. The page only offers valid ones; this guards the API.</summary>
    public string? Problem()
    {
        if (!Enum.IsDefined(Game) || !Enum.IsDefined(Mystery.Mode) || !Enum.IsDefined(Escape.Mode)) return "Choose a game and a kind of party.";
        if (!Enum.IsDefined(Mystery.Shelf) || !Enum.IsDefined(Escape.Shelf)) return "Choose Adults or Family.";
        if (Escape.Mode == PartyMode.PassAndPlay) return "Escape rooms are played together or on a video call.";
        if (!Enum.IsDefined(Mystery.Tone)) return "Choose a tone.";
        // The tones each shelf offers (TONES in src/web/src/lib/partyOptions.ts): "Funny" is for Family parties, "Normal" for Adults in mixed company.
        if (Mystery.Tone == Tone.Playful && Mystery.Shelf != ContentRating.Family) return "Funny is a tone for Family mysteries.";
        if (Mystery.Tone == Tone.Clean && Mystery.Shelf != ContentRating.Mature) return "Mixed company is a tone for Adult mysteries.";
        if (!Enum.IsDefined(Escape.Difficulty)) return "Choose easy, normal or hard.";
        if (!Enum.IsDefined(Escape.Answering)) return "Choose who answers the puzzles.";
        if (Escape.Puzzles is not (PuzzleChoice.Fresh or PuzzleChoice.Daily)) return "Choose fresh puzzles or today's challenge.";
        if (Escape.Minutes is { } m && m is not (30 or 45 or 60)) return "Choose 30, 45 or 60 minutes, or each room's own length.";
        if (!Enum.IsDefined(Parlor.Mode) || Parlor.Mode == PartyMode.PassAndPlay) return "Parlor games are played together or on a video call.";
        if (!Enum.IsDefined(Parlor.Shelf)) return "Choose Adults or Family.";
        if (!Enum.IsDefined(Parlor.Pace)) return "Choose how long everyone gets.";
        if (!Enum.IsDefined(Parlor.Bells)) return "Choose who gets to answer.";
        // As the engine has it: a number of hands, or none for "until the host stops it".
        if (Parlor.BlackjackHands is < 1 or > CardTable.MaxHands || Parlor.PokerHands is < 1 or > CardTable.MaxHands) return $"Play 1 to {CardTable.MaxHands} hands, or as many as you like.";
        if (!Blackjack.DecksToChoose.Contains(Parlor.BlackjackDecks)) return "Choose 4, 6 or 8 decks.";
        if (!Enum.IsDefined(Parlor.NextBy)) return "Choose who picks the next game.";
        if (!PokerNight.MinutesToChoose.Contains(Parlor.PokerNightMinutes)) return "Choose how long a poker night takes.";
        return null;
    }
}

/// <summary>How a new murder mystery party starts.</summary>
public sealed record MysteryDefaults
{
    public PartyMode Mode { get; init; } = PartyMode.SharedScreen;

    /// <summary>The Adults or Family shelf, which is also the party's content level.</summary>
    public ContentRating Shelf { get; init; } = ContentRating.Mature;
    public Tone Tone { get; init; } = Tone.Standard;
    public bool DrinkingPrompts { get; init; }
    public bool UseAi { get; init; } = true;

    /// <summary>Let the AI rewrite "Surprise me" so one of tonight's guests is the killer, when no version fits.</summary>
    public bool Tailor { get; init; } = true;
}

/// <summary>How a new escape room party starts.</summary>
public sealed record EscapeDefaults
{
    public PartyMode Mode { get; init; } = PartyMode.SharedScreen;
    public ContentRating Shelf { get; init; } = ContentRating.Mature;

    /// <summary>The game's length, when the chosen room offers it; null plays each room at its own length.</summary>
    public int? Minutes { get; init; }
    public EscapeDifficulty Difficulty { get; init; } = EscapeDifficulty.Normal;

    /// <summary>Fresh puzzles or today's challenge. (A replay is of one shared set, so it's never a default.)</summary>
    public PuzzleChoice Puzzles { get; init; } = PuzzleChoice.Fresh;
    public bool UseAi { get; init; } = true;

    /// <summary>Who answers the puzzles (#132). Taking turns is the default: it shares the room out at a family table.</summary>
    public ButlerDidIt.Escape.Engine.AnswerRule Answering { get; init; } = ButlerDidIt.Escape.Engine.AnswerRule.TakeIt;
}

/// <summary>
/// How a new evening of parlor games starts (#194), and what the TV's game picker starts from: the host can still choose
/// something else for every round.
/// </summary>
public sealed record ParlorDefaults
{
    public PartyMode Mode { get; init; } = PartyMode.SharedScreen;

    /// <summary>Which prompts are dealt. Family, as on the host page: they're good for a mixed table too.</summary>
    public ContentRating Shelf { get; init; } = ContentRating.Family;

    /// <summary>The butler hosts (#168), when the site has an AI for it.</summary>
    public bool UseAi { get; init; } = true;

    /// <summary>How long everyone gets, in every game.</summary>
    public Pace Pace { get; init; } = Pace.Normal;

    /// <summary>Who gets to answer in Ring for Service (#186).</summary>
    public RingStyle Bells { get; init; } = RingStyle.Everyone;

    /// <summary>The card games: phones can say what to do next (#175).</summary>
    public bool Hints { get; init; } = true;

    /// <summary>Hands in a game; null goes on until the host stops it. The usual numbers are the TV's (USUAL_TABLES in cardText.ts).</summary>
    public int? BlackjackHands { get; init; } = 6;
    public int BlackjackDecks { get; init; } = Blackjack.UsualDecks;
    public int? PokerHands { get; init; } = 10;

    /// <summary>Who picks what's played next (#196).</summary>
    public NextBy NextBy { get; init; } = NextBy.Host;

    /// <summary>Blackjack goes on all night, with people coming and going, and the number of hands doesn't matter.</summary>
    public bool BlackjackNight { get; init; }

    /// <summary>Poker is a tournament that takes about so long, and whether people who are out early get a second chance.</summary>
    public bool PokerNight { get; init; }
    public int PokerNightMinutes { get; init; } = ButlerDidIt.Parlor.Engine.PokerNight.UsualMinutes;
    public bool PokerSecondChance { get; init; } = true;
}
