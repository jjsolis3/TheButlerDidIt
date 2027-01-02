using System.Globalization;
using ButlerDidIt.Game;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>A poker table as one player sees it: everything a hint may be based on.</summary>
/// <param name="Others">How many others are still in the hand.</param>
/// <param name="Bet">What this player has put in since the last card.</param>
/// <param name="Least">The least and the most they can raise to, or null when they can't.</param>
/// <param name="IfAllCall">What there would be to win for them, if they call and so does everybody who still has to.</param>
/// <param name="SomeoneBet">There's more to match than the blinds.</param>
public sealed record PokerSeen(
    IReadOnlyList<string> Cards, IReadOnlyList<string> Board, int Others, int Chips, int Bet, int Pot,
    int ToCall, (int Least, int Most)? Raise, int IfAllCall, bool SomeoneBet);

/// <summary>What to do in Poker, and how to say it to someone who's learning.</summary>
/// <param name="To">What to raise the bet to.</param>
public sealed record PokerAdvice(PokerMove Move, int To, CardHint Hint);

/// <summary>
/// A sensible next move in Poker (#175), by the two numbers a beginner should learn to weigh: how often this hand wins, and
/// what it costs to find out.
///
/// The first comes from playing the rest of the hand a few thousand times, with the cards this player can't see dealt at
/// random. The second is simple: to put in 20 for a pot of 100, it has to win more than 20 times in 100.
///
/// It can't know who's bluffing. Somebody who bets usually has more than random cards, so it asks for a little more then.
/// </summary>
public static class PokerHints
{
    /// <summary>How many hands to look at, all players together. The number of times it wins is then right to within 2 in 100 or so.</summary>
    private const int HandsToLookAt = 12_000;

    public static PokerAdvice For(PokerSeen t)
    {
        var chance = WinChance(t.Cards, t.Board, t.Others);
        var needed = t.ToCall == 0 ? 0 : (double)t.ToCall / t.IfAllCall;
        // What everyone would win if all the cards were the same. Ahead is some way above that; far ahead is halfway to certain.
        var fair = 1.0 / (t.Others + 1);
        var (ahead, farAhead) = (fair + 0.2 * (1 - fair), fair + 0.5 * (1 - fair));
        var careful = (t.SomeoneBet ? 0.05 : 0) + (t.ToCall * 2 >= t.Chips ? 0.05 : 0);

        var has = PokerHands.Best([.. t.Cards, .. t.Board]);
        var wins = (int)Math.Round(100 * chance);
        var reasons = new List<string>
        {
            $"You have {has.Name}. Against {(t.Others == 1 ? "one other hand" : $"{t.Others} other hands")} you can't see, that wins about {wins} times in 100.",
        };

        string title;
        var (move, to) = (PokerMove.Check, 0);
        if (t.Raise is { } range && chance >= (t.SomeoneBet ? farAhead : ahead))
        {
            // Before the board, and when it's far ahead, as much as is in the pot; otherwise half. The phone has a button for each.
            var whole = t.Board.Count == 0 || chance >= farAhead;
            (move, to) = (PokerMove.Raise, Math.Clamp(t.Bet + t.ToCall + (int)Math.Round((t.Pot + t.ToCall) * (whole ? 1 : 0.5), MidpointRounding.AwayFromZero), range.Least, range.Most));
            title = to == range.Most ? "All in" : $"{(t.Bet + t.ToCall > 0 ? "Raise to" : "Bet")} {Count(to)}";
            reasons.Add(t.Others == 1 ? "You're ahead more often than not, so make it cost something to stay in." : "That's well above everybody's fair share, so make it cost something to stay in.");
        }
        else if (t.ToCall == 0)
        {
            title = "Check";
            reasons.Add("That isn't enough to bet on, and checking is free: see what comes next.");
        }
        else
        {
            var price = (int)Math.Round(100 * needed);
            reasons.Add($"It costs {Count(t.ToCall)} for a share in up to {Count(t.IfAllCall)}, so it has to win more than {price} times in 100.");
            if (chance >= needed + careful)
            {
                move = PokerMove.Call;
                title = t.ToCall == t.Chips ? "Call, all in" : "Call";
                reasons.Add("It does, so it's worth the price.");
            }
            else
            {
                move = PokerMove.Fold;
                title = "Fold";
                reasons.Add(chance < needed ? "It doesn't. Save your chips for a better hand." : "That's too close: whoever bets usually has something better than random cards.");
            }
        }
        if (Draw(t, has) is { } draw) reasons.Add(draw);
        return new(move, to, new(title, string.Join(" ", reasons), wins));
    }

    /// <summary>The way the screens write it, whatever language the server speaks.</summary>
    private static string Count(int chips) => chips.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>What's one card away, and how many cards would do it.</summary>
    private static string? Draw(PokerSeen t, PokerHand has)
    {
        if (t.Board.Count is not (3 or 4) || has.Kind >= PokerKind.Straight) return null;
        var unseen = Cards.Pack.Except(t.Cards).Except(t.Board).ToList();
        var better = unseen.Select(c => PokerHands.Best([.. t.Cards, .. t.Board, c]).Kind).Where(k => k is PokerKind.Straight or PokerKind.Flush or PokerKind.StraightFlush).ToList();
        if (better.Count < 4) return null;
        var (flush, straight) = (better.Any(k => k != PokerKind.Straight), better.Any(k => k != PokerKind.Flush));
        return $"{better.Count} of the {unseen.Count} cards you haven't seen would make it {(flush && straight ? "a straight or a flush" : flush ? "a flush" : "a straight")}.";
    }

    /// <summary>
    /// How often these cards win against this many others, with everything they can't see dealt at random. A pot that's split
    /// counts for the share of it. The same cards always get the same answer, so asking twice doesn't change anyone's mind.
    /// </summary>
    public static double WinChance(IReadOnlyList<string> cards, IReadOnlyList<string> board, int others)
    {
        var unseen = Cards.Pack.Except(cards).Except(board).ToArray();
        var rng = new SeededRandom(SeededRandom.StableHash($"{string.Join(' ', cards.Order())}|{string.Join(' ', board.Order())}|{others}"));
        var (toCome, times) = (5 - board.Count, HandsToLookAt / (others + 1));
        var seven = new string[7];
        var won = 0.0;
        for (var i = 0; i < times; i++)
        {
            // Only as many cards as are needed come off the top: shuffling the rest would be a waste.
            for (var j = 0; j < toCome + 2 * others; j++)
            {
                var k = j + rng.Next(unseen.Length - j);
                (unseen[j], unseen[k]) = (unseen[k], unseen[j]);
            }
            for (var j = 0; j < 5; j++) seven[j] = j < board.Count ? board[j] : unseen[j - board.Count];
            (seven[5], seven[6]) = (cards[0], cards[1]);
            var mine = PokerHands.Best(seven).Score;
            var (beaten, same) = (false, 1);
            for (var o = 0; o < others && !beaten; o++)
            {
                (seven[5], seven[6]) = (unseen[toCome + 2 * o], unseen[toCome + 2 * o + 1]);
                var theirs = PokerHands.Best(seven).Score;
                beaten = theirs > mine;
                if (theirs == mine) same++;
            }
            if (!beaten) won += 1.0 / same;
        }
        return won / times;
    }
}
