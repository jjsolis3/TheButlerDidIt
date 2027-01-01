namespace ButlerDidIt.Parlor;

/// <param name="Id">Kept in saved parties, so it never changes. The title can.</param>
/// <param name="Summary">How it plays, in a sentence or two, for the create page and the TV's lobby.</param>
public sealed record ParlorGame(string Id, string Title, string Icon, string Summary, int MinPlayers, int MaxPlayers);

/// <summary>
/// The parlor games this server can play (#156). Every screen takes a game's name from here, so renaming one is a
/// change to this file alone.
/// </summary>
public static class ParlorGames
{
    /// <summary>The whole family's name.</summary>
    public const string Title = "Parlor Games";

    /// <summary>The most people at one evening, whichever game they play.</summary>
    public const int MaxPlayers = 12;

    public static readonly ParlorGame DoodleRelay = new("doodle-relay", "Doodle Relay", "✏️",
        "Draw a secret phrase, then pass it on. The next player guesses what it is, the next draws the guess, and by the end it's something else entirely.",
        MinPlayers: 3, MaxPlayers: MaxPlayers);

    public static readonly ParlorGame FlockTogether = new("flock-together", "Flock Together", "🐦",
        "Everyone secretly answers the same question. Think like the others: the biggest flock earns a feather. Be the only odd one out, and you're stuck with the Odd Duck.",
        MinPlayers: 3, MaxPlayers: MaxPlayers);

    public static readonly IReadOnlyList<ParlorGame> All = [DoodleRelay, FlockTogether];

    public static ParlorGame? Find(string id) => All.FirstOrDefault(g => g.Id == id);
}
