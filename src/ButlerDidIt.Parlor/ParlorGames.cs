namespace ButlerDidIt.Parlor;

/// <param name="Id">Kept in saved parties, so it never changes. The title can.</param>
/// <param name="Summary">How it plays, in a sentence or two, for the create page and the TV's lobby.</param>
/// <param name="AdultsOnly">Not offered at Family parties, whatever cards they play with.</param>
/// <param name="HasBots">The app can play for empty chairs (#181), so fewer people than the least can play it too.</param>
/// <param name="HasNights">It can fill a whole evening (#196): a poker tournament, or blackjack for as long as anybody likes.</param>
/// <param name="Mood">What it asks of people, so that a programme for the evening can take turns.</param>
/// <param name="BreaksTheIce">Good to begin with: easy to explain, and nobody has to be brave.</param>
public sealed record ParlorGame(
    string Id, string Title, string Icon, string Summary, int MinPlayers, int MaxPlayers, GameMood Mood,
    bool AdultsOnly = false, bool HasBots = false, bool HasNights = false, bool BreaksTheIce = false);

public enum GameMood { Drawing, Guessing, Talking, Bluffing, Knowing, Writing, Cards }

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
        "Draw a secret phrase, then pass it on. The next player guesses what it is, the next draws the guess, and by the end it's something else entirely. Every right guess is a star, for the artist too.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Drawing, BreaksTheIce: true);

    public static readonly ParlorGame FlockTogether = new("flock-together", "Flock Together", "🐦",
        "Everyone secretly answers the same question. Think like the others: the biggest flock earns a feather. Be the only odd one out, and you're stuck with the Odd Duck.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Guessing, BreaksTheIce: true);

    public static readonly ParlorGame BlendIn = new("blend-in", "Blend In", "🕵️",
        "Everyone knows the secret word except one: the impostor, who has to pretend. Give a one-word clue, listen hard, then vote for who's bluffing.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Bluffing);

    public static readonly ParlorGame SlipUp = new("slip-up", "Slip-Up", "🚨",
        "Describe phrases for your team against the clock, without an “um” and without breaking the rule on the TV. Everyone else has a buzzer.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Talking);

    public static readonly ParlorGame MindTheButler = new("mind-the-butler", "Mind the Butler", "🛎️",
        "Twenty doors, a word on each, and two teams looking for theirs. Give one clue that fits several doors at once, and keep your team away from the butler's. Two or three of you play together.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Talking);

    // These two (#165) are only for grown-ups: they play like gambling, even though the chips are only a score.
    public static readonly ParlorGame Blackjack = new("blackjack", "Blackjack", "🃏",
        "Everyone against the house. Bet your chips, then draw as close to 21 as you dare. All at once, each on your own phone.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Cards, AdultsOnly: true, HasBots: true, HasNights: true);

    public static readonly ParlorGame Poker = new("poker", "Poker", "♦️",
        "Texas hold'em. Your two cards are on your phone, the rest come to the TV. Bet, bluff and call until the last hand, for bragging rights only.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Cards, AdultsOnly: true, HasBots: true, HasNights: true);

    // And these (#181) are for everybody: an ordinary pack, and nothing to bet.
    public static readonly ParlorGame CrazyEights = new("crazy-eights", "Crazy Eights", "🎱",
        "Get rid of your cards: match the suit or the number, or draw. An eight goes on anything, and whoever lays it says which suit is next. What you have left when somebody goes out counts against you.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Cards, HasBots: true);

    public static readonly ParlorGame Cheat = new("cheat", "Cheat", "🤥",
        "Put your cards face down and say what they are: aces, then twos, then threes. If you have none, lie. Get caught and the whole pile is yours, but so it is for whoever calls you a cheat and is wrong.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Cards, HasBots: true);

    public static readonly ParlorGame RingForService = new("ring-for-service", "Ring for Service", "🔔",
        "Trivia for everyone at once. The question goes up, the bell rings, and everybody picks an answer on their own phone. The fastest right answers collect the most tips, and a wrong one costs nothing.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Knowing, BreaksTheIce: true);

    public static readonly ParlorGame BestServedWitty = new("best-served-witty", "Best Served Witty", "🍽️",
        "Two of you get the same silly prompt, and both write an answer. They meet on the TV without names, and everyone else votes for the funnier one. Every vote is a laugh.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Writing);

    public static readonly ParlorGame NobodyLeaves = new("nobody-leaves-this-house", "Nobody Leaves This House", "🕯️",
        "A storm, a locked house, and one of you keeps taking the silver and locking people in the cellar. Everyone taps a name in the dark. By day you talk, and vote. Catch the culprit before the storm is over.",
        MinPlayers: 4, MaxPlayers: MaxPlayers, Mood: GameMood.Bluffing);

    public static readonly ParlorGame PinchOfTruth = new("a-pinch-of-truth", "A Pinch of Truth", "🧂",
        "A question with a true answer that nobody would believe. Everyone makes up another, and then you look for the true one. Two for finding it, and one for everybody who falls for yours.",
        MinPlayers: 3, MaxPlayers: MaxPlayers, Mood: GameMood.Writing);

    public static readonly ParlorGame SomewhereBetween = new("somewhere-between", "Somewhere Between", "🎚️",
        "A hidden point between two opposites, and one clue for it. Is a cup of tea nearer to cold or to hot? Everyone else puts a marker on the line, and the closer the better.",
        MinPlayers: 2, MaxPlayers: MaxPlayers, Mood: GameMood.Guessing, BreaksTheIce: true);

    /// <summary>In the order the picker shows them.</summary>
    public static readonly IReadOnlyList<ParlorGame> All = [DoodleRelay, FlockTogether, BlendIn, SlipUp, MindTheButler, RingForService, BestServedWitty, NobodyLeaves, PinchOfTruth, SomewhereBetween, CrazyEights, Cheat, Blackjack, Poker];

    public static ParlorGame? Find(string id) => All.FirstOrDefault(g => g.Id == id);
}
