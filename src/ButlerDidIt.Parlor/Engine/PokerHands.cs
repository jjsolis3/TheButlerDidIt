namespace ButlerDidIt.Parlor.Engine;

/// <summary>How good a poker hand is: the kind first, then the cards that decide between two of the same kind.</summary>
public enum PokerKind { HighCard, Pair, TwoPair, ThreeOfAKind, Straight, Flush, FullHouse, FourOfAKind, StraightFlush }

/// <param name="Score">Higher wins, and equal scores split the pot. Made of the kind and up to five ranks, like digits of one number.</param>
/// <param name="Name">What to call it out loud: "two pair, kings and fours".</param>
public sealed record PokerHand(PokerKind Kind, long Score, string Name);

/// <summary>Finds the best five cards out of any number up to seven: two in the hand and five on the table.</summary>
public static class PokerHands
{
    public static PokerHand Best(IReadOnlyCollection<string> cards)
    {
        // Ranks by how many there are of each, then by height: "K K 4 4 9" is the order that decides two pair.
        var groups = cards.GroupBy(Cards.Rank).Select(g => (Rank: g.Key, Count: g.Count())).OrderByDescending(g => g.Count).ThenByDescending(g => g.Rank).ToList();
        var high = groups.Select(g => g.Rank).OrderDescending().ToList();
        var flush = cards.GroupBy(Cards.Suit).FirstOrDefault(g => g.Count() >= 5)?.Select(Cards.Rank).OrderDescending().ToList();

        if (flush is not null && Straight(flush) is { } top)
            return Hand(PokerKind.StraightFlush, top == 14 ? "a royal flush" : $"a straight flush, {One(top)} high", top);
        if (groups[0].Count == 4)
            return Hand(PokerKind.FourOfAKind, $"four {Many(groups[0].Rank)}", [groups[0].Rank, .. high.Where(x => x != groups[0].Rank).Take(1)]);
        // The second part of a full house can itself be three of a kind, with seven cards to choose from.
        if (groups[0].Count == 3 && groups.Count > 1 && groups[1].Count >= 2)
            return Hand(PokerKind.FullHouse, $"a full house, {Many(groups[0].Rank)} over {Many(groups.Where(g => g.Count >= 2).Skip(1).Max(g => g.Rank))}",
                groups[0].Rank, groups.Where(g => g.Count >= 2).Skip(1).Max(g => g.Rank));
        if (flush is not null)
            return Hand(PokerKind.Flush, $"a flush, {One(flush[0])} high", [.. flush.Take(5)]);
        if (Straight(high) is { } end)
            return Hand(PokerKind.Straight, $"a straight, {One(end)} high", end);
        if (groups[0].Count == 3)
            return Hand(PokerKind.ThreeOfAKind, $"three {Many(groups[0].Rank)}", [groups[0].Rank, .. high.Where(x => x != groups[0].Rank).Take(2)]);
        if (groups.Count > 1 && groups[0].Count == 2 && groups[1].Count == 2)
            return Hand(PokerKind.TwoPair, $"two pair, {Many(groups[0].Rank)} and {Many(groups[1].Rank)}",
                [groups[0].Rank, groups[1].Rank, .. high.Where(x => x != groups[0].Rank && x != groups[1].Rank).Take(1)]);
        if (groups[0].Count == 2)
            return Hand(PokerKind.Pair, $"a pair of {Many(groups[0].Rank)}", [groups[0].Rank, .. high.Where(x => x != groups[0].Rank).Take(3)]);
        return Hand(PokerKind.HighCard, $"{One(high[0])} high", [.. high.Take(5)]);
    }

    /// <summary>The top of the highest five in a row, or null. An ace also goes below a two.</summary>
    private static int? Straight(IReadOnlyList<int> ranks)
    {
        var have = ranks.ToHashSet();
        if (have.Contains(14)) have.Add(1);
        for (var top = 14; top >= 5; top--)
            if (Enumerable.Range(top - 4, 5).All(have.Contains)) return top;
        return null;
    }

    private static PokerHand Hand(PokerKind kind, string name, params ReadOnlySpan<int> ranks)
    {
        long score = (int)kind;
        for (var i = 0; i < 5; i++) score = score * 15 + (i < ranks.Length ? ranks[i] : 0);
        return new(kind, score, name);
    }

    private static string One(int rank) => rank switch
    {
        2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", 10 => "ten",
        11 => "jack", 12 => "queen", 13 => "king", _ => "ace",
    };

    private static string Many(int rank) => One(rank) + (rank == 6 ? "es" : "s");
}
