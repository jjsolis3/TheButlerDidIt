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
}

/// <summary>
/// What the card games share (#165). Chips are only a score: everyone starts a game with the same, nobody can buy,
/// give away or keep them, and the next game starts afresh. What counts for the evening is the place they end up in.
/// </summary>
internal static class Chips
{
    private static readonly int[] PointsByPlace = [3, 2, 1];

    /// <summary>
    /// 3, 2 and 1 points to the evening for the first three places, and none for whoever is last: with two players,
    /// second place is no achievement. Equal standings share a place.
    /// </summary>
    public static void Award<T>(ParlorState s, Dictionary<Guid, int> points, IEnumerable<(Guid SeatId, T Standing)> standings) where T : IComparable<T>
    {
        var places = standings.GroupBy(x => x.Standing).OrderByDescending(g => g.Key).ToList();
        foreach (var (place, worth) in places.Take(Math.Max(1, places.Count - 1)).Zip(PointsByPlace))
            foreach (var (seat, _) in place)
            {
                if (s.FindPlayer(seat) is not { } player) continue;
                points[seat] = worth;
                player.Score += worth;
            }
    }
}

/// <summary>What the host picks for a card game before it starts (#173).</summary>
/// <param name="Hands">How many hands it is, or null for as many as they like: until the host says which one is the last.</param>
/// <param name="Decks">Blackjack only: how many packs are in the shoe. Poker is always played with one.</param>
/// <param name="Hints">Whether players can ask their phone what to do (#175).</param>
public sealed record CardTable(int? Hands, int Decks = Blackjack.UsualDecks, bool Hints = true)
{
    public const int MaxHands = 50;
}
