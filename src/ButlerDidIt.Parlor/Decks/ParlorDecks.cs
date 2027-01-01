using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Decks;

/// <summary>Every game's prompts, written by us in content/parlor: one file per game.</summary>
public sealed record ParlorDecks(PhraseDeck DoodleRelay)
{
    public static ParlorDecks Load(string root) =>
        new(GameJson.Deserialize<PhraseDeck>(File.ReadAllText(Path.Combine(root, $"{ParlorGames.DoodleRelay.Id}.json"))));

    /// <summary>Every problem with every deck. The app refuses to start with any, like a broken mystery or room.</summary>
    public List<string> Problems() => DoodleRelay.Problems().Select(p => $"{ParlorGames.DoodleRelay.Id}: {p}").ToList();
}

/// <summary>Short phrases, for a Family party and for a grown-up one.</summary>
public sealed record PhraseDeck
{
    public IReadOnlyList<string> Family { get; init; } = [];
    public IReadOnlyList<string> Mature { get; init; } = [];

    public const int MaxLength = 60;

    /// <summary>Enough for a few rounds with a full table before anything comes up again.</summary>
    public const int MinPhrases = 5 * ParlorGames.MaxPlayers;

    // Children play the Family deck: silly is fine, gruesome, rude or boozy isn't.
    private static readonly string[] NotForFamilies =
        ["blood", "kill", "murder", "corpse", "gore", "dead", "death", "drunk", "beer", "wine", "vodka", "tequila", "hangover", "sexy", "naked", "nude", "gun", "knife"];

    public IReadOnlyList<string> For(ContentRating rating) => rating == ContentRating.Family ? Family : Mature;

    public List<string> Problems() => [.. Problems("family", Family), .. Problems("mature", Mature), .. Family
        .Where(p => p.ToLowerInvariant().Split(' ', '-').Any(w => NotForFamilies.Contains(w.Trim(',', '.', '!', '?'))))
        .Select(p => $"“{p}” isn't right for a Family party")];

    private static IEnumerable<string> Problems(string name, IReadOnlyList<string> deck)
    {
        if (deck.Count < MinPhrases) yield return $"the {name} deck needs at least {MinPhrases} phrases, and has {deck.Count}";
        foreach (var p in deck.Where(p => p.Trim().Length is 0 or > MaxLength || p != p.Trim())) yield return $"“{p}” must be 1–{MaxLength} characters, with no spaces around it";
        foreach (var twice in deck.GroupBy(p => p.ToLowerInvariant()).Where(g => g.Count() > 1)) yield return $"“{twice.First()}” is in the {name} deck twice";
    }
}
