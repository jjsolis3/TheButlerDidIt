namespace ButlerDidIt.Parlor.Engine;

/// <summary>A game of Crazy Eights as one player sees it: everything a hint, or a bot, may go by.</summary>
/// <param name="Cards">Their own.</param>
/// <param name="Asked">What the eight on top stands for, or null when there's no eight on top.</param>
/// <param name="Fewest">How many cards whoever has the fewest of the others still has.</param>
public sealed record EightsSeen(IReadOnlyList<string> Cards, string Top, char? Asked, int Fewest, bool CanDraw, bool HasDrawn);

/// <summary>What to do in Crazy Eights, and how to say it to someone who's learning.</summary>
/// <param name="Card">What to lay, or null to draw (or pass).</param>
/// <param name="Suit">What to ask for with an eight.</param>
public sealed record EightsAdvice(string? Card, char? Suit, CardHint Hint);

/// <summary>
/// A sensible next move in Crazy Eights (#181). Three things count: what can follow on a card with the ones that stay
/// behind, what it would cost to be left with, and keeping an eight for when nothing else fits. A test has it play a few
/// hundred games against somebody who lays whatever fits, and it has to win clearly more than its share.
/// </summary>
public static class EightsHints
{
    public static EightsAdvice For(EightsSeen t)
    {
        var suit = t.Asked ?? Engine.Cards.Suit(t.Top);
        var fits = t.Cards.Where(c => CrazyEights.Fits(c, t.Top, suit)).Distinct().ToList();
        var to = $"{Engine.Cards.SuitName(suit)}{(t.Asked is null ? $" or {Engine.Cards.RankNames(Engine.Cards.Rank(t.Top))}" : "")}";
        if (fits.Count == 0)
            return new(null, null, new(t.CanDraw ? "Draw a card" : "Pass", $"You have no {to}, and no eight.{(t.CanDraw ? " If what you draw fits, you can still lay it." : "")}"));

        // Somebody is about to go out: what's left in your hand is going to count.
        var hurry = t.Fewest <= 2;
        var best = fits.Where(c => Engine.Cards.Rank(c) != CrazyEights.Eight).OrderByDescending(c => Worth(c, t.Cards, hurry)).ThenBy(c => c, StringComparer.Ordinal).FirstOrDefault();
        var eight = fits.FirstOrDefault(c => Engine.Cards.Rank(c) == CrazyEights.Eight);
        if (eight is not null && (best is null || t.Cards.Count == 1 || (hurry && t.Cards.Count > 2)))
        {
            var left = Without(t.Cards, eight);
            var ask = Suits(left);
            var why = left.Count == 0 ? "It fits on anything, and it's your last card."
                : $"{(best is null ? "Nothing else fits" : $"Somebody is down to {Cards(t.Fewest)}, and an eight left in your hand counts 50 against you")}. Ask for {Engine.Cards.SuitName(ask)}: {(left.Any(c => Engine.Cards.Suit(c) == ask && Engine.Cards.Rank(c) != CrazyEights.Eight) ? "you have the most of those" : "it doesn't matter which")}.";
            return new(eight, ask, new($"An eight, and ask for {Engine.Cards.SuitName(ask)}", why));
        }

        var rest = Without(t.Cards, best!);
        var follow = Follow(best!, rest);
        List<string> reasons = [rest.Count == 0 ? "It fits, and it's your last card." : follow switch
        {
            0 => "It fits, though nothing you have left goes on top of it.",
            1 => "It fits, and you have a card left that goes on top of it.",
            _ => $"It fits, and {Engine.Cards.Number(follow)} of the cards you have left go on top of it.",
        }];
        if (hurry && rest.Count > 0 && CrazyEights.Cost(best!) == 10) reasons.Add($"Somebody is down to {Cards(t.Fewest)}, and it would count 10 against you.");
        if (eight is not null && rest.Count > 0) reasons.Add("Keep the eight for when nothing else fits.");
        return new(best, null, new(Capital(Engine.Cards.FullName(best!)), string.Join(" ", reasons)));
    }

    /// <summary>How good it is to lay this one: every card that can follow on it counts for 3, and what it costs to keep for up to 2, or up to 10 in a hurry.</summary>
    private static double Worth(string card, IReadOnlyList<string> cards, bool hurry) =>
        3 * Math.Min(Follow(card, Without(cards, card)), 3) + CrazyEights.Cost(card) * (hurry ? 1 : 0.2);

    private static int Follow(string card, IReadOnlyList<string> rest) => rest.Count(c => Engine.Cards.Rank(c) != CrazyEights.Eight && CrazyEights.Fits(c, card, Engine.Cards.Suit(card)));

    private static List<string> Without(IReadOnlyList<string> cards, string card)
    {
        var rest = cards.ToList();
        rest.Remove(card);
        return rest;
    }

    /// <summary>The suit they have the most of, and of two as good as each other the one that costs more to keep.</summary>
    private static char Suits(IReadOnlyList<string> cards) =>
        "SHDC".OrderByDescending(x => cards.Count(c => Engine.Cards.Suit(c) == x && Engine.Cards.Rank(c) != CrazyEights.Eight))
            .ThenByDescending(x => cards.Where(c => Engine.Cards.Suit(c) == x && Engine.Cards.Rank(c) != CrazyEights.Eight).Sum(CrazyEights.Cost)).First();

    private static string Cards(int n) => n == 1 ? "one card" : $"{Engine.Cards.Number(n)} cards";
    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];
}
