using ButlerDidIt.Game;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Playing cards (#165), each two characters, rank then suit: "QS" is the queen of spades and "TH" the ten of hearts.
/// Short enough to save and send as they are; the screens draw them.
/// </summary>
public static class Cards
{
    private const string Ranks = "23456789TJQKA";
    private const string Suits = "SHDC";

    /// <summary>All 52, in order.</summary>
    public static readonly IReadOnlyList<string> Pack = [.. from suit in Suits from rank in Ranks select $"{rank}{suit}"];

    /// <summary>2 to 14: a jack is 11, a queen 12, a king 13 and an ace 14.</summary>
    public static int Rank(string card) => Ranks.IndexOf(card[0]) + 2;

    public static char Suit(string card) => card[1];

    /// <summary>What to call it in a sentence: "a six", "an ace".</summary>
    public static string Name(string card) => Rank(card) is var rank && rank is 8 or 14 ? $"an {RankName(rank)}" : $"a {RankName(rank)}";

    public static string RankName(int rank) => rank switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten",
        11 => "jack", 12 => "queen", 13 => "king", _ => "ace",
    };

    /// <summary>"twos", "sixes".</summary>
    public static string RankNames(int rank) => RankName(rank) + (rank == 6 ? "es" : "s");

    /// <summary>"one king", "three sixes".</summary>
    public static string Count(int count, int rank) => $"{Number(count)} {(count == 1 ? RankName(rank) : RankNames(rank))}";

    public static string SuitName(char suit) => suit switch { 'S' => "spades", 'H' => "hearts", 'D' => "diamonds", _ => "clubs" };

    /// <summary>"the queen of spades".</summary>
    public static string FullName(string card) => $"the {RankName(Rank(card))} of {SuitName(Suit(card))}";

    internal static string Number(int n) => n switch { 1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", _ => $"{n}" };

    /// <summary>This many packs together, shuffled. The same for the same numbers, so a reloaded game has the same cards.</summary>
    internal static List<string> Shuffled(int packs, long seed)
    {
        var cards = Enumerable.Repeat(Pack, packs).SelectMany(p => p).ToList();
        return new SeededRandom(seed).Pick(cards, cards.Count);
    }
}

/// <summary>
/// What a card game is worth to the evening (#165). Chips are only a score: everyone starts a game with the same, nobody
/// can buy, give away or keep them, and the next game starts afresh. What counts is the place they end up in.
/// </summary>
internal static class CardPlaces
{
    public static readonly IReadOnlyList<int> Usual = [3, 2, 1];

    /// <summary>
    /// 3, 2 and 1 points to the evening for the first three places, and none for whoever is last: with two players,
    /// second place is no achievement. Equal standings share a place. Bots take a place as well, or beating them would mean
    /// nothing; what it's worth is nobody's.
    /// </summary>
    /// <param name="byPlace">What the first places are worth, when that's something else than usual.</param>
    public static void Award<T>(ParlorState s, Dictionary<Guid, int> points, IEnumerable<(Guid SeatId, T Standing)> standings, IReadOnlyList<int>? byPlace = null) where T : IComparable<T>
    {
        var places = standings.GroupBy(x => x.Standing).OrderByDescending(g => g.Key).ToList();
        foreach (var (place, worth) in places.Take(Math.Max(1, places.Count - 1)).Zip(byPlace ?? Usual))
            foreach (var (seat, _) in place) Give(s, points, seat, worth);
    }

    /// <summary>On top of what the game has been worth to them so far. A bot's are written down too, and go nowhere.</summary>
    public static void Give(ParlorState s, Dictionary<Guid, int> points, Guid seat, int worth)
    {
        var player = s.FindPlaying(seat);
        if (player is null && !Bots.IsBot(s.Current!, seat)) return; // they've left
        points[seat] = points.GetValueOrDefault(seat) + worth;
        if (player is not null) player.Score += worth;
    }
}

/// <summary>What the host picks for a card game before it starts (#173).</summary>
/// <param name="Hands">How many hands it is, or null for as many as they like: until the host says which one is the last.</param>
/// <param name="Decks">Blackjack only: how many packs are in the shoe. Poker is always played with one.</param>
/// <param name="Hints">Whether players can ask their phone what to do (#175).</param>
/// <param name="Bots">How many empty chairs the app plays for (#181). Fewer, when there isn't room for as many.</param>
/// <param name="Night">
/// Blackjack and Poker: a whole night of it (#196), whatever <paramref name="Hands"/> says. Poker is a tournament then, and
/// Blackjack goes on until the host stops it.
/// </param>
/// <param name="Minutes">A poker night: about how long it should take.</param>
/// <param name="SecondChance">A poker night: whoever is out early can come back, once.</param>
public sealed record CardTable(int? Hands, int Decks = Blackjack.UsualDecks, bool Hints = true, int Bots = 0, bool Night = false, int Minutes = PokerNight.UsualMinutes, bool SecondChance = true)
{
    public const int MaxHands = 50;
}

/// <summary>Time to fill the glasses (#196): between two hands, until the host deals again.</summary>
public sealed class TableBreak
{
    /// <summary>When it began, or null: the host has asked for it, and it comes after this hand.</summary>
    public DateTimeOffset? Since { get; set; }

    /// <summary>Nobody called it: everyone has stepped away. Whoever comes back first ends it.</summary>
    public bool Nobody { get; set; }
}

/// <summary>Somebody with a hand of cards, in the games about getting rid of them: Crazy Eights and Cheat (#181).</summary>
public sealed class CardHolder
{
    public Guid SeatId { get; set; }

    /// <summary>A secret until the hand is over, except for how many there are.</summary>
    public List<string> Cards { get; set; } = [];

    /// <summary>What they were left with so far in this game. The fewest wins.</summary>
    public int Against { get; set; }

    /// <summary>What the last hand added to it, once it's over.</summary>
    public int? Added { get; set; }

    /// <summary>They let their time run out. They get a few seconds at most each turn until they're back.</summary>
    public bool Away { get; set; }
}

internal static class CardHolders
{
    /// <summary>The most someone who let their last turn run out gets for the next, so the table doesn't wait for them every time.</summary>
    public static readonly TimeSpan TimeForTheAway = TimeSpan.FromSeconds(5);

    /// <summary>Where people sit is luck too.</summary>
    public static List<CardHolder> Sit(List<RoundSeat> seats, SeededRandom rng) => rng.Pick(seats, seats.Count).Select(x => new CardHolder { SeatId = x.SeatId }).ToList();

    /// <summary>Whoever sits next to them.</summary>
    public static CardHolder After(List<CardHolder> players, Guid seatId) => players[(players.FindIndex(p => p.SeatId == seatId) + 1) % players.Count];

    /// <summary>When this player's turn is up. A bot has its own clock, and somebody who's away gets less.</summary>
    public static DateTimeOffset? Until(IParlorRound r, CardHolder up, TimeSpan? time, DateTimeOffset now) =>
        now + (Bots.IsBot(r, up.SeatId) ? Bots.Thinks : up.Away && time > TimeForTheAway ? TimeForTheAway : time);
}
