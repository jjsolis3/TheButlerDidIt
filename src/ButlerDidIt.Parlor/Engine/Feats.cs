using System.Globalization;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>How two numbers about the same thing become one: laughs add up, and the fastest answer stays the fastest.</summary>
public enum FeatSum { Total, Most, Least }

/// <summary>
/// Something worth counting about what people do (#196). Each has a title to hand out at the end of the evening, a record
/// that a group keeps, or both.
///
/// They're only ever counts of what the whole room got to see: how many people fell for it, and never what "it" was.
/// </summary>
/// <param name="Id">What it's saved under, with a group's evenings. Never rename one: its records would be gone.</param>
/// <param name="Title">The title for whoever has the most of it, or null when it's only a record.</param>
/// <param name="AtLeast">Less than this earns no title.</param>
/// <param name="Did">What earned the title: "fooled 5 people".</param>
/// <param name="Record">What the record is called: "Most people fooled in one evening". Null when there's none.</param>
/// <param name="Ever">The record adds up over all the evenings, instead of being the best of them.</param>
public sealed record Feat(string Id, FeatSum Sum, string Icon, string? Title, int AtLeast, Func<int, string> Did, string? Record = null, bool Ever = false)
{
    /// <summary>How a record is written.</summary>
    public Func<int, string> Write { get; init; } = Feats.Number;

    public int Join(int a, int b) => Sum switch { FeatSum.Total => a + b, FeatSum.Most => Math.Max(a, b), _ => Math.Min(a, b) };

    /// <summary>Above zero when the first is better.</summary>
    public int Compare(int a, int b) => Sum == FeatSum.Least ? b.CompareTo(a) : a.CompareTo(b);

}

/// <summary>All of them. Where two people lead something by as much, the one that comes first here decides which title they get.</summary>
public static class Feats
{
    internal static string Number(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static string Times(int n) => n switch { 1 => "once", 2 => "twice", _ => $"{n} times" };

    private static string Count(int n, string what, string? many = null) => $"{Number(n)} {(n == 1 ? what : many ?? what + "s")}";

    /// <summary>"1.4 seconds", with a point wherever the server is.</summary>
    internal static string Seconds(int ms) => string.Create(CultureInfo.InvariantCulture, $"{ms / 1000.0:0.0} seconds");

    private static string HandName(int kind) => (PokerKind)kind switch
    {
        PokerKind.HighCard => "a high card",
        PokerKind.Pair => "a pair",
        PokerKind.TwoPair => "two pair",
        PokerKind.ThreeOfAKind => "three of a kind",
        PokerKind.Straight => "a straight",
        PokerKind.Flush => "a flush",
        PokerKind.FullHouse => "a full house",
        PokerKind.FourOfAKind => "four of a kind",
        _ => "a straight flush",
    };

    // ---- Cards

    public static readonly Feat NightsWon = new("nightsWon", FeatSum.Total, "🏆", "Champion of the Table", 1, _ => "won the poker night", "Poker nights won", Ever: true);
    public static readonly Feat Knockouts = new("knockouts", FeatSum.Total, "🥊", "The Bouncer", 1, n => $"showed {Count(n, "player")} the door at the poker table", "Most players knocked out of Poker in one evening");
    public static readonly Feat BestHand = new("bestHand", FeatSum.Most, "🂡", "Hand of the Night", (int)PokerKind.Flush, k => $"won a pot with {HandName(k)}", "Best winning hand in Poker") { Write = HandName };
    public static readonly Feat BiggestPot = new("biggestPot", FeatSum.Most, "💰", "The Big Pot", 400, n => $"won a pot of {Number(n)}", "Biggest pot in Poker") { Write = n => Count(n, "chip") };
    public static readonly Feat QuietPots = new("quietPots", FeatSum.Total, "🗿", "Face of Stone", 3, n => $"won {Count(n, "pot")} without having to show a card");
    public static readonly Feat TensWon = new("tensWon", FeatSum.Total, "🎩", "The House Dreads Them", 1, n => $"won the most in ten hands of Blackjack, {Times(n)}", "Blackjack nights: most tens won in one evening");
    public static readonly Feat HandsInARow = new("handsInARow", FeatSum.Most, "🔥", "The Hot Hand", 3, n => $"won {n} hands of Blackjack in a row", "Most hands of Blackjack won in a row") { Write = n => Count(n, "hand") };
    public static readonly Feat Naturals = new("naturals", FeatSum.Total, "🃏", "Twenty-One", 2, n => $"was dealt {Count(n, "blackjack")}", "Most blackjacks dealt to one player in one evening");
    public static readonly Feat BestHandAtBlackjack = new("bestWin", FeatSum.Most, "💎", "The High Roller", 60, n => $"won {Number(n)} chips with one hand of Blackjack", "Most chips won with one hand of Blackjack") { Write = n => Count(n, "chip") };
    public static readonly Feat Chips = new("chips", FeatSum.Most, "⛰️", null, 1, n => $"had {Number(n)} chips at the Blackjack table", "Most chips at the Blackjack table") { Write = n => Count(n, "chip") };
    public static readonly Feat Catches = new("catches", FeatSum.Total, "👀", "Human Lie Detector", 2, n => $"saw through {Count(n, "bluff")} in Cheat", "Most bluffs seen through in Cheat in one evening");
    public static readonly Feat Caught = new("caught", FeatSum.Total, "🍪", "Hand in the Cookie Jar", 2, n => $"got caught cheating {Times(n)}", "Caught cheating the most in one evening") { Write = Times };
    public static readonly Feat WentOut = new("wentOut", FeatSum.Total, "🪶", "Traveling Light", 2, n => $"got rid of every card {Times(n)}", "Most hands won at Crazy Eights and Cheat in one evening");

    // ---- Words, drawings and questions

    public static readonly Feat Fooled = new("fooled", FeatSum.Total, "🧂", "Best Liar", 2, n => $"made up answers that fooled people {Times(n)}", "Most people fooled in A Pinch of Truth in one evening");
    public static readonly Feat Truths = new("truths", FeatSum.Total, "🔍", "Grain of Salt", 2, n => $"found the truth {Times(n)}", "Most truths found in A Pinch of Truth in one evening");
    public static readonly Feat Laughs = new("laughs", FeatSum.Total, "😂", "Funniest at the Table", 3, n => $"got {Count(n, "laugh")}", "Most laughs in one evening");
    public static readonly Feat Fastest = new("fastest", FeatSum.Least, "⚡", "Quick on the Bell", 5_000, ms => $"had the right answer in {Seconds(ms)}", "Fastest right answer in Ring for Service") { Write = Seconds };
    public static readonly Feat Knew = new("knew", FeatSum.Total, "🎓", "Walking Encyclopedia", 3, n => $"got {Count(n, "question")} right", "Most questions right in Ring for Service in one evening");
    public static readonly Feat Drew = new("drew", FeatSum.Total, "🎨", "Artist in Residence", 2, n => $"drew {Count(n, "picture")} that somebody got right", "Most drawings that were guessed right in one evening");
    public static readonly Feat Guessed = new("guessed", FeatSum.Total, "🔮", "The Mind Reader", 2, n => $"guessed {Count(n, "drawing")} right", "Most drawings guessed right in one evening");
    public static readonly Feat Favorites = new("favorites", FeatSum.Total, "🌟", "Crowd Favorite", 2, n => $"made the favorite page {Times(n)}");
    public static readonly Feat Feathers = new("feathers", FeatSum.Total, "🕊️", "Voice of the People", 3, n => $"flew with the flock {Times(n)}", "Most feathers in one evening");
    public static readonly Feat Odd = new("odd", FeatSum.Total, "🦆", "One of a Kind", 2, n => $"said what nobody else did, {Times(n)}", "Most Odd Ducks in one evening");
    public static readonly Feat SpotOn = new("spotOn", FeatSum.Total, "🎯", "Spot On", 2, n => $"put the marker right on it {Times(n)}", "Most markers right on the spot in one evening");
    public static readonly Feat Clear = new("clear", FeatSum.Total, "💡", "Crystal Clear", 4, n => $"gave clues worth {Count(n, "mark")}");
    public static readonly Feat Explained = new("explained", FeatSum.Total, "🗣️", "Could Explain Anything", 4, n => $"got {Count(n, "phrase")} across in Slip-Up", "Most phrases explained in Slip-Up in one evening");
    public static readonly Feat Heard = new("heard", FeatSum.Total, "👂", "Nothing Slips By", 2, n => $"heard {Count(n, "slip")}", "Most slips heard in one evening");
    public static readonly Feat Doors = new("doors", FeatSum.Total, "🗝️", "Says It in One Word", 4, n => $"gave clues that opened {Count(n, "door")}", "Most doors opened with one player's clues in one evening");

    // ---- Who did it

    public static readonly Feat Bluffed = new("bluffed", FeatSum.Total, "🎭", "Butter Wouldn't Melt", 1, n => $"was the impostor and got away with it{(n == 1 ? "" : $", {Times(n)}")}", "Most times an impostor got away in one evening");
    public static readonly Feat Spotted = new("spotted", FeatSum.Total, "🕵️", "Nose for a Bluff", 2, n => $"voted for the real impostor {Times(n)}", "Most impostors spotted in one evening");
    public static readonly Feat GotAway = new("gotAway", FeatSum.Total, "🕯️", "Got Away With It", 1, n => $"did it, and walked out of the house{(n == 1 ? "" : $", {Times(n)}")}", "Most times a culprit walked out in one evening");
    public static readonly Feat Accused = new("accused", FeatSum.Total, "🔦", "The Inspector's Right Hand", 2, n => $"voted for a culprit {Times(n)}");

    // ---- The evening as a whole. They're counted when it ends.

    public static readonly Feat InARow = new("inARow", FeatSum.Most, "📈", "On a Roll", 2, n => $"won {n} rounds in a row", "Most rounds won in a row") { Write = n => Count(n, "round") };
    public static readonly Feat RoundsWon = new("roundsWon", FeatSum.Total, "🏅", "Born to Win", 2, n => $"won {Count(n, "round")}", "Most rounds won in one evening");
    public static readonly Feat Points = new("points", FeatSum.Total, "⭐", null, 1, n => $"took {Count(n, "point")}", "Most points in one evening");

    public static readonly IReadOnlyList<Feat> All =
    [
        NightsWon, InARow, Fooled, Laughs, Fastest, Bluffed, GotAway, Drew, Guessed, Spotted, SpotOn, Explained, Heard, Doors, Knockouts, BestHand, BiggestPot,
        QuietPots, TensWon, HandsInARow, BestHandAtBlackjack, Naturals, Chips, Catches, Caught, WentOut, Knew, Truths, Accused, Favorites, Odd, Clear, Feathers, RoundsWon, Points,
    ];

    private static readonly Dictionary<string, Feat> ById = All.ToDictionary(f => f.Id);

    /// <summary>Null for one that's no longer kept.</summary>
    public static Feat? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>What a round itself still knows when it's over. The rest was counted on the way.</summary>
    public static void Read(IParlorRound round, Tally tally)
    {
        void Each(Feat feat, IReadOnlyDictionary<Guid, int> counts)
        {
            foreach (var (seat, n) in counts.Where(x => x.Value > 0)) tally.Add(feat, seat, n);
        }
        switch (round)
        {
            case RelayRound r:
                foreach (var seat in r.Seats.Select(x => x.SeatId))
                {
                    var stars = DoodleRelay.StarsOf(r, seat);
                    Each(Guessed, new Dictionary<Guid, int> { [seat] = stars.Guessed });
                    Each(Drew, new Dictionary<Guid, int> { [seat] = stars.Drawn });
                    Each(Favorites, new Dictionary<Guid, int> { [seat] = stars.Favorites });
                }
                break;
            case FlockRound r:
                Each(Feathers, r.Feathers);
                foreach (var odd in r.Odd)
                    if (r.Seats.FirstOrDefault(x => x.Name == odd.By) is { } who) tally.Add(Odd, who.SeatId);
                break;
            case BlendRound { Outcome: not BlendOutcome.CalledOff } r:
                if (r.Outcome == BlendOutcome.GotAway) tally.Add(Bluffed, r.Impostor);
                foreach (var (seat, suspect) in r.Votes)
                    if (suspect == r.Impostor) tally.Add(Spotted, seat);
                break;
            case ButlerRound r:
                // Playing together, everyone is a side of their own, so this is right there too.
                foreach (var clue in r.Clues.Where(c => c.Found > 0)) tally.Add(Doors, r.Sides[clue.Side].ClueGiver, clue.Found);
                break;
            case WitRound r: Each(Laughs, r.Laughs); break;
            case HouseRound { Outcome: HouseOutcome.GotAway } r:
                foreach (var culprit in r.Culprits.Where(x => !r.Cellar.Contains(x))) tally.Add(GotAway, culprit);
                break;
            case PinchRound r:
                Each(Fooled, r.Fooled);
                Each(Truths, r.Found);
                break;
            case BetweenRound r:
                foreach (var turn in r.Turns.Take(r.Index + 1).Where(t => t.Markers.Count > 0))
                {
                    if (turn.ForClue > 0) tally.Add(Clear, turn.SeatId, turn.ForClue);
                    foreach (var (seat, at) in turn.Markers)
                        if (SomewhereBetween.MarksFor(turn.Point, at) == SomewhereBetween.MaxMarks) tally.Add(SpotOn, seat);
                }
                break;
            case CheatRound r:
                Each(Caught, r.Caught);
                Each(Catches, r.Catches);
                break;
        }
    }
}

/// <summary>
/// What everybody has done so far in the round that's going. Games add to it as it happens, when they won't remember later:
/// a poker hand is gone once the next one is dealt. No screen sees it before the round is over.
/// </summary>
public sealed class Tally
{
    public Dictionary<Guid, Dictionary<string, int>> Counts { get; set; } = [];

    public void Add(Feat feat, Guid seat, int n = 1)
    {
        var mine = Counts.TryGetValue(seat, out var has) ? has : Counts[seat] = [];
        mine[feat.Id] = mine.TryGetValue(feat.Id, out var before) ? feat.Join(before, n) : n;
    }

    public void Add(Tally other)
    {
        foreach (var (seat, counts) in other.Counts)
            foreach (var (id, n) in counts)
                if (Feats.Find(id) is { } feat) Add(feat, seat, n);
    }
}
