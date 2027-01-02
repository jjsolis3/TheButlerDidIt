namespace ButlerDidIt.Parlor.Engine;

/// <summary>A game of Cheat as one player sees it: everything a hint, or a bot, may go by.</summary>
/// <param name="Cards">Their own.</param>
/// <param name="InPile">The ones in the pile that they put there themselves. They know what those really were.</param>
/// <param name="Rank">What's being put down.</param>
/// <param name="Table">How many are playing.</param>
/// <param name="Pile">How many cards whoever is wrong would take: the pile, and what was just put down.</param>
/// <param name="Claimed">How many were just put down, or 0 when it's this player's turn.</param>
/// <param name="Had">How many cards whoever put them down had before that.</param>
/// <param name="Caught">How often everybody has seen them lie.</param>
public sealed record CheatSeen(IReadOnlyList<string> Cards, IReadOnlyList<string> InPile, int Rank, int Packs, int Table, int Pile, int Claimed = 0, int Had = 0, int Caught = 0);

public sealed record CheatAdvice(IReadOnlyList<string> Cards, CardHint Hint);

/// <param name="Lie">How likely it is that they aren't what was said.</param>
public sealed record DoubtAdvice(bool Cheat, double Lie, CardHint Hint);

/// <summary>
/// A sensible next move in Cheat (#181).
///
/// What to put down is easy: the truth, if there is any, and all of it. Otherwise the card that will be of no use for the
/// longest. Ranks come round in order, so it's known which ones are this player's in the next turns.
///
/// Whether to doubt somebody is a matter of odds. How likely is it that they had that many? It depends on how many they
/// hold, and how many of that rank this player can't account for. What's in the pile decides how sure it has to be.
/// </summary>
public static class CheatHints
{
    /// <param name="mood">−1 to 1, for a bot. In a bold one it puts down more than it has to lie about.</param>
    public static CheatAdvice PutDown(CheatSeen t, double mood = 0)
    {
        // In how many turns could each card go down honestly? With 13 players everybody would always have the same rank.
        int Turns(string card) => Enumerable.Range(1, 13).FirstOrDefault(n => Cheat.After(t.Rank, n * t.Table) == Engine.Cards.Rank(card), 14);
        var mine = t.Cards.Where(c => Engine.Cards.Rank(c) == t.Rank).ToList();
        var others = t.Cards.Where(c => Engine.Cards.Rank(c) != t.Rank).OrderByDescending(Turns).ThenBy(c => c, StringComparer.Ordinal).ToList();
        if (mine.Count > 0)
            return new([.. mine, .. mood > 0.75 && mine.Count < 3 && others.Count > 2 ? others.Take(1) : []], new($"Your {Engine.Cards.Count(mine.Count, t.Rank)}", $"It's the truth, so nobody can catch you. {(mine.Count == 1 ? "" : "Put them all down: it's a while before they're yours to put down again. ")}If somebody doubts it, the pile is theirs."));

        var count = others.Count < 5 ? 1 : mood switch { > 0.8 => 3, > 0.2 => 2, _ => 1 };
        return new(others.Take(count).ToList(), new($"{Capital(Engine.Cards.FullName(others[0]))}, and say it's {Engine.Cards.Name($"{"23456789TJQKA"[t.Rank - 2]}S")}",
            $"You have no {Engine.Cards.RankNames(t.Rank)}, so you have to bluff. One card is believed more easily than two, and {Engine.Cards.RankNames(Engine.Cards.Rank(others[0]))} are what you'd wait longest for to put down honestly. Look bored."));
    }

    /// <param name="mood">−1 to 1, for a bot: how suspicious it is.</param>
    public static DoubtAdvice Doubt(CheatSeen t, double mood = 0)
    {
        var known = t.Cards.Concat(t.InPile).ToList();
        var (unseen, ofRank) = (52 * t.Packs - known.Count, 4 * t.Packs - known.Count(c => Engine.Cards.Rank(c) == t.Rank));
        var ranks = Engine.Cards.RankNames(t.Rank);
        if (t.Claimed > ofRank)
            return new(true, 1, new("Call it: cheat!", $"You know better. {(ofRank == 0 ? $"You have every one of the {ranks}, or put them in the pile yourself" : $"There {(ofRank == 1 ? "is" : "are")} only {Engine.Cards.Number(ofRank)} {ranks} you can't account for")}.", 100));

        // Somebody who has none of that rank must bluff, so it begins with the chance that they have none. That would be all,
        // if they held any old cards. But people keep what they'll need, so it counts for less than half, and some bluff
        // anyway. Measured in thousands of claims, this comes close; working out how likely exactly three kings are does
        // not: it takes every honest three of a kind for a miracle.
        var goesOut = t.Claimed == t.Had;
        var none = goesOut ? 0.25 : 0.14 + 0.4 * Exactly(0, ofRank, unseen, t.Had); // (a last card is one they've saved because it fits)
        var bluff = none * (t.Claimed switch { 1 or 2 => 1.2, 3 => 0.8, _ => 0.2 }); // hardly anybody makes up four
        var lie = bluff / (bluff + 1 - none);
        // It pays only when it's likely: if you're right one player takes the pile, and if you're wrong it's you. A bot is a
        // little different every time. It remembers who has been caught, and now and then it's just suspicious: somebody who
        // lies all evening should be found out, however well the numbers add up.
        var sure = mood > 0.8 ? 0.25 : (t.Pile <= 4 ? 0.45 : 0.55) - 0.05 * mood - (mood > 0 ? 0.04 * Math.Min(t.Caught, 4) : 0);
        var in100 = (int)Math.Round(100 * lie);
        var odds = $"They had {(t.Had == 1 ? "one card" : $"{t.Had} cards")}, and there {(ofRank == 1 ? $"is one {Engine.Cards.RankName(t.Rank)}" : $"are {Engine.Cards.Number(ofRank)} {ranks}")} you can't account for. That makes it a bluff about {in100} times in 100.";
        return lie >= sure
            ? new(true, lie, new("Call it: cheat!", $"{odds} {(t.Pile <= 4 ? $"If you're wrong you take only {(t.Pile == 1 ? "one card" : $"{t.Pile} cards")}." : $"That's worth the risk, though you take {t.Pile} cards if you're wrong.")}", in100))
            : new(false, lie, new("Let it go", $"{odds} {(goesOut ? "It's their last, and most people save one that fits." : "")} If you're wrong you take {(t.Pile == 1 ? "one card" : $"{t.Pile} cards")}, so wait for a better chance.".Replace("  ", " "), 100 - in100));
    }

    /// <summary>The chance that somebody with this many cards has exactly <paramref name="n"/> of the rank, when nothing else is known about them.</summary>
    private static double Exactly(int n, int ofRank, int unseen, int had) =>
        Math.Exp(Ways(ofRank, n) + Ways(unseen - ofRank, had - n) - Ways(unseen, had));

    /// <summary>In how many ways can k be picked from n. As a logarithm, because the numbers get far too large.</summary>
    private static double Ways(int n, int k) => k < 0 || k > n ? double.NegativeInfinity : Enumerable.Range(1, k).Sum(i => Math.Log(n - k + i) - Math.Log(i));

    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];
}
