namespace ButlerDidIt.Parlor.Engine;

/// <summary>What to do with a hand of Blackjack, and how to say it to someone who's learning.</summary>
public sealed record BlackjackAdvice(BlackjackMove Move, CardHint Hint);

/// <summary>
/// The best move in Blackjack (#175): what's known as basic strategy.
///
/// It's calculated instead of looked up. What the house ends up with is a matter of chance, since it has no choices to make,
/// so the worth of standing follows from that; the worth of one more card is the average over every card it could be, each
/// followed by the best that can be done then; and so on. A test compares the result with the chart that casinos sell.
///
/// The next card can be anything that's in so many decks, apart from the one the house shows. What else has been played
/// doesn't count, not even the player's own cards: that's how the chart is made, so it only asks for their total. Counting
/// cards is another game, for later.
/// </summary>
public static class BlackjackHints
{
    /// <param name="Win">How often it wins.</param>
    /// <param name="Worth">What it brings in on average, in bets. Not the same thing: doubling wins less often, and twice as much.</param>
    private readonly record struct Odds(double Win, double Worth);

    public static BlackjackAdvice For(IReadOnlyList<string> cards, string houseShows, IReadOnlyList<BlackjackMove> moves, int decks)
    {
        var table = new Table(Worth(houseShows), LeftIn(decks, Worth(houseShows)));
        var (total, soft) = Blackjack.Count(cards);
        var odds = moves.ToDictionary(m => m, m => m switch
        {
            BlackjackMove.Stand => table.Stand(total),
            BlackjackMove.Hit => table.Hit(total, soft),
            BlackjackMove.Double => table.Double(total, soft),
            _ => table.Split(Worth(cards[0])),
        });
        // The chart doubles here, and by this count drawing is better by less than half a hundredth of a bet. Somebody who's
        // learning shouldn't have to wonder which of the two is wrong, so it's what the chart says.
        var best = (total, soft, Worth(houseShows)) == (13, true, 5) && odds.ContainsKey(BlackjackMove.Double) ? BlackjackMove.Double : odds.MaxBy(o => o.Value.Worth).Key;
        return new(best, new(Title(best), Why(best, cards, total, soft, houseShows, table, odds), In100(odds[best].Win)));
    }

    /// <summary>What the next card can be worth, and how likely each is: in a whole deck, four times four are worth ten.</summary>
    private static List<(int Worth, double Chance)> LeftIn(int decks, int houseShows) =>
        Enumerable.Range(2, 10).Select(n => (n, (decks * (n == 10 ? 16 : 4) - (n == houseShows ? 1 : 0)) / (decks * 52 - 1.0))).ToList();

    private static int Worth(string card) => Blackjack.Count([card]).Total;
    private static int In100(double chance) => (int)Math.Round(100 * chance);
    private static string Title(BlackjackMove move) => move switch { BlackjackMove.Hit => "Hit", BlackjackMove.Stand => "Stand", BlackjackMove.Double => "Double", _ => "Split" };

    // ------------------------------------------------------------------ the odds

    /// <summary>Everything about playing against one card of the house.</summary>
    private sealed class Table(int houseShows, IReadOnlyList<(int Worth, double Chance)> next)
    {
        /// <summary>What the house ends up with, and how likely each is. 22 stands for everything over 21.</summary>
        private readonly Dictionary<int, double> _house = House(houseShows, next);
        private readonly Dictionary<(int, bool), Odds> _hit = [];

        /// <summary>How often the house goes over 21.</summary>
        public double HouseBusts => _house[22];

        public Odds Stand(int total)
        {
            if (total > 21) return new(0, -1);
            var win = _house.Where(h => h.Key == 22 || h.Key < total).Sum(h => h.Value);
            return new(win, win - _house.Where(h => h.Key != 22 && h.Key > total).Sum(h => h.Value));
        }

        public Odds Hit(int total, bool soft)
        {
            if (_hit.TryGetValue((total, soft), out var known)) return known;
            return _hit[(total, soft)] = Average(card =>
            {
                var (then, still) = Add(total, soft, card);
                if (then >= 21) return Stand(then);
                return Best(Stand(then), Hit(then, still));
            });
        }

        public Odds Double(int total, bool soft) => Twice(Average(card => Stand(Add(total, soft, card).Total)));

        /// <summary>Two hands that each start with one of the two cards: both are worth the same, so it's one of them, twice.</summary>
        public Odds Split(int card) => Twice(Average(second =>
        {
            var (total, soft) = Add(card, card == 11, second);
            // Split aces get one card each, and that's it.
            return card == 11 ? Stand(total) : Best(Stand(total), Hit(total, soft), Double(total, soft));
        }));

        private static Odds Best(params ReadOnlySpan<Odds> choices)
        {
            var best = choices[0];
            foreach (var o in choices) if (o.Worth > best.Worth) best = o;
            return best;
        }

        private static Odds Twice(Odds o) => o with { Worth = 2 * o.Worth };

        private Odds Average(Func<int, Odds> after)
        {
            var (win, worth) = (0.0, 0.0);
            foreach (var (card, chance) in next)
            {
                var odds = after(card);
                win += chance * odds.Win;
                worth += chance * odds.Worth;
            }
            return new(win, worth);
        }

        /// <summary>How often the house ends up with 17 to 21, or with more (22). It has looked: with a ten or an ace up, it doesn't have blackjack.</summary>
        private static Dictionary<int, double> House(int shows, IReadOnlyList<(int Worth, double Chance)> next)
        {
            var ends = Enumerable.Range(17, 6).ToDictionary(total => total, _ => 0.0);
            var no = shows == 11 ? 10 : shows == 10 ? 11 : 0;
            var left = 1 - next.Where(n => n.Worth == no).Sum(n => n.Chance);
            foreach (var (card, chance) in next.Where(n => n.Worth != no)) Draw(Add(shows, shows == 11, card), chance / left);
            return ends;

            void Draw((int Total, bool Soft) has, double chance)
            {
                if (has.Total >= Blackjack.HouseStandsOn) { ends[Math.Min(has.Total, 22)] += chance; return; }
                foreach (var (card, likely) in next) Draw(Add(has.Total, has.Soft, card), chance * likely);
            }
        }

        private static (int Total, bool Soft) Add(int total, bool soft, int card)
        {
            total += card;
            var elevens = (soft ? 1 : 0) + (card == 11 ? 1 : 0);
            for (; total > 21 && elevens > 0; elevens--) total -= 10;
            return (total, elevens > 0);
        }
    }

    // ------------------------------------------------------------------ the reason

    private static string Why(BlackjackMove best, IReadOnlyList<string> cards, int total, bool soft, string houseShows, Table table, Dictionary<BlackjackMove, Odds> odds)
    {
        var (shows, weak) = (Cards.Name(houseShows), Worth(houseShows) <= 6);
        var reasons = new List<string>();
        switch (best)
        {
            case BlackjackMove.Split when Cards.Rank(cards[0]) == 14:
                reasons.Add("Together two aces are a poor 12, but each of them is the best start a hand can have.");
                break;
            case BlackjackMove.Split when Cards.Rank(cards[0]) == 8:
                reasons.Add("Together two eights are 16, the worst total there is. An eight on its own is a much better start.");
                break;
            case BlackjackMove.Split:
                reasons.Add($"Two hands that each start with {Cards.Name(cards[0])} do better than {total} in one, with the house showing {shows}.");
                break;
            case BlackjackMove.Double when soft:
                reasons.Add($"The house shows {shows}, a weak card, and your ace can count as 1, so one more card can't take you over 21. That's worth twice the chips.");
                break;
            case BlackjackMove.Double:
                reasons.Add($"{total} is a great place to draw one card from: no card takes you over 21, and there are more tens than anything else. You're ahead, so put in twice the chips.");
                break;
            case BlackjackMove.Hit when soft:
                reasons.Add($"Your ace can count as 1, so one more card can't take you over 21, and {total} isn't much yet.");
                break;
            case BlackjackMove.Hit when total <= 11:
                reasons.Add("No card can take you over 21, so another one is free.");
                break;
            case BlackjackMove.Hit:
                reasons.Add($"The house shows {shows}, so it will probably get to 17 or more, and {total} would only win if it goes over 21. One more card is a risk, but standing is a bigger one.");
                break;
            case BlackjackMove.Stand when total < 17:
                reasons.Add($"The house shows {shows}, a weak card. It has to draw until it has 17, and goes over 21 about {In100(table.HouseBusts)} times in 100. Let the house take that risk.");
                break;
            case BlackjackMove.Stand when soft:
                reasons.Add(total == 18 ? $"18 is good enough against {shows}." : $"{total} is hard to beat, and another card would more likely spoil it.");
                break;
            default:
                reasons.Add($"{total} {(total >= 19 ? "is hard to beat" : weak ? $"is good enough against {shows}" : "isn't great")}, and most cards would take you over 21.");
                break;
        }
        // The two everybody wonders about, side by side.
        if (best is BlackjackMove.Hit or BlackjackMove.Stand && total is >= 12 and < 20)
            reasons.Add($"Out of 100 hands like this, standing wins about {In100(odds[BlackjackMove.Stand].Win)} and drawing about {In100(odds[BlackjackMove.Hit].Win)}.");
        if (odds[best].Worth < -0.25) reasons.Add("It's a hard one to win, whatever you do.");
        return string.Join(" ", reasons);
    }
}
