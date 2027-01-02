using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Crazy Eights (#181): what fits, what an eight does, when a hand is over, and whose cards are whose business.</summary>
public class CrazyEightsTests
{
    /// <summary>Everyone's cards in the order they sit, the first one up, and the rest of the pack to draw from.</summary>
    private static ParlorState Rigged(string top, params string[] hands) => Rigged(1, top, hands);

    private static ParlorState Rigged(int? games, string top, params string[] hands)
    {
        var s = Started(ParlorGames.CrazyEights, hands.Length, hands: games);
        var r = s.Eights!;
        foreach (var (p, hand) in r.Players.Zip(hands)) p.Cards = Cards(hand);
        (r.Pile, r.Up, r.Began) = ([top], r.Players[0].SeatId, r.Players[0].SeatId);
        r.Stock = Engine.Cards.Pack.Except(r.Players.SelectMany(p => p.Cards)).Except(r.Pile).ToList();
        return s;
    }

    private static ParlorState Lay(ParlorState s, string card, char? suit = null) => Do(s, new LayCard(T0, s.Eights!.Up!.Value, s.Round, s.Eights.Turn, card, suit));
    private static ParlorState Draw(ParlorState s) => Do(s, new DrawOrPass(T0, s.Eights!.Up!.Value, s.Round, s.Eights.Turn));
    private static CardHolder Player(ParlorState s, int n) => s.Eights!.Players[n];
    private static int Up(ParlorState s) => s.Eights!.Players.FindIndex(p => p.SeatId == s.Eights.Up);

    [Theory]
    [InlineData(2, 7, 1), InlineData(3, 5, 1), InlineData(5, 5, 1), InlineData(6, 5, 2), InlineData(12, 5, 2)]
    public void Everyone_gets_their_cards_and_the_first_one_up_is_never_an_eight(int players, int each, int packs)
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = Started(ParlorGames.CrazyEights, players, seed: seed);
            Assert.All(s.Eights!.Players, p => Assert.Equal(each, p.Cards.Count));
            Assert.Equal(packs, s.Eights.Packs);
            Assert.NotEqual(8, Engine.Cards.Rank(s.Eights.Pile.Single()));
            Assert.Equal(Player(s, 0).SeatId, s.Eights.Up);
            AllThere(s);
        }
    }

    [Theory]
    [InlineData("QS", "2S", true), InlineData("QS", "QH", true), InlineData("QS", "8D", true), InlineData("QS", "2H", false), InlineData("QS", "KH", false)]
    public void A_card_fits_on_its_suit_and_its_rank_and_an_eight_on_anything(string top, string card, bool fits)
    {
        var s = Rigged(top, $"{card} 3C 4C", "5C 6C", "7C 9C");
        if (!fits)
        {
            Assert.Contains("Lay a card of spades, a queen or an eight", Assert.Throws<GameRuleException>(() => Lay(s, card, 'H')).Message);
            return;
        }
        s = Lay(s, card, 'H');
        Assert.Equal((card, 1, 2), (s.Eights!.Pile[^1], Up(s), Player(s, 0).Cards.Count));
    }

    [Fact]
    public void An_eight_says_which_suit_is_next()
    {
        var s = Rigged("QS", "8D 3C 4C", "5D 6C 8S", "7C 9C");
        Assert.Contains("Say which suit", Assert.Throws<GameRuleException>(() => Lay(s, "8D")).Message);
        Assert.Contains("Say which suit", Assert.Throws<GameRuleException>(() => Lay(s, "8D", 'X')).Message);
        s = Lay(s, "8D", 'C');
        Assert.Equal('C', ParlorProjector.Stage(s, T0).Eights!.Asked);
        // Not diamonds, though that's what's on the card.
        Assert.Contains("Lay a card of clubs or an eight", Assert.Throws<GameRuleException>(() => Lay(s, "5D")).Message);
        Assert.Equal(["8S", "6C"], Phone(s, s.Eights!.Up!.Value).Eights!.Fits.OrderByDescending(c => c));
        s = Lay(s, "6C", 'H'); // (a suit with any other card means nothing)
        Assert.Null(s.Eights!.Asked);
        s = Lay(s, "7C");
        Assert.Equal("7C", s.Eights!.Pile[^1]);
    }

    [Fact]
    public void Whoever_draws_something_that_fits_may_still_lay_it_and_a_double_tap_counts_once()
    {
        var s = Rigged("QS", "3C 4C", "5C 6C", "7C 9C");
        s.Eights!.Stock.Remove("2S");
        s.Eights.Stock.Add("2S");
        var (me, turn) = (s.Eights.Up!.Value, s.Eights.Turn);
        s = Draw(s);
        Assert.Equal((0, "2S", 3), (Up(s), s.Eights!.Drawn, Player(s, 0).Cards.Count));
        Assert.Same(s, Do(s, new DrawOrPass(T0, me, 1, turn)));
        // What they drew is on their phone, and nowhere else.
        Assert.Equal(("2S", false), (Phone(s, me).Eights!.Drawn, Phone(s, me).Eights!.CanDraw));
        Assert.DoesNotContain("2S", Json(ParlorProjector.Stage(s, T0)));
        Assert.DoesNotContain("2S", Json(Phone(s, Player(s, 1).SeatId)));
        Assert.True(ParlorProjector.Stage(s, T0).Eights!.HasDrawn);

        Assert.Equal((1, 2), (Up(Lay(s, "2S")), Player(Lay(s, "2S"), 0).Cards.Count));
        Assert.Equal((1, 3), (Up(Draw(s)), Player(Draw(s), 0).Cards.Count)); // or they keep it

        // Nothing fits: no need to ask.
        s = Rigged("QS", "3C 4C", "5C 6C", "7C 9C");
        s.Eights!.Stock.Remove("TC");
        s.Eights.Stock.Add("TC");
        s = Draw(s);
        Assert.Equal((1, null, EightsMove.Drew, null), (Up(s), s.Eights!.Drawn, s.Eights.Last!.Move, s.Eights.Last.Card));
        AllThere(s);
    }

    [Fact]
    public void Only_whoever_is_up_plays_and_only_what_they_have()
    {
        var s = Rigged("QS", "2S 3C", "5S 6C", "7C 9C");
        Assert.Same(s, Do(s, new LayCard(T0, Player(s, 1).SeatId, 1, s.Eights!.Turn, "5S")));
        Assert.Same(s, Do(s, new LayCard(T0, Player(s, 0).SeatId, 1, s.Eights.Turn + 1, "2S")));
        Assert.Contains("don't have that", Assert.Throws<GameRuleException>(() => Lay(s, "5S")).Message);
    }

    [Fact]
    public void The_pile_becomes_the_stock_again_and_when_that_does_not_help_the_hand_is_over()
    {
        var s = Rigged("QS", "3C 4C 2S", "5C 6C", "7C 9C");
        (s.Eights!.Pile, s.Eights.Stock) = ([.. s.Eights.Stock, "QS"], []);
        s = Draw(s);
        AllThere(s);
        Assert.Equal((1, "QS"), (s.Eights!.Pile.Count, s.Eights.Pile[0]));
        Assert.Equal(1, s.Eights.Shuffles);

        // All the cards are in somebody's hand, and none of them fits.
        s = Rigged("QS", string.Join(' ', Engine.Cards.Pack.Where(c => c[1] == 'H' && c[0] is not ('8' or 'Q'))), string.Join(' ', Engine.Cards.Pack.Where(c => c[1] == 'D' && c[0] is not ('8' or 'Q'))), "7C 9C");
        s.Eights!.Stock = [];
        Assert.False(Phone(s, Player(s, 0).SeatId).Eights!.CanDraw);
        s = Draw(s);
        Assert.Equal((1, EightsMove.Passed), (Up(s), s.Eights!.Last!.Move));
        s = Draw(Draw(s));
        Assert.Equal((EightsStage.HandOver, null), (s.Eights!.Stage, s.Eights.WentOut));
    }

    [Fact]
    public void Going_out_ends_the_hand_and_what_is_left_counts_against_the_others()
    {
        var s = Lay(Rigged(2, "QS", "2S", "8C KD AS 7H", "TC 3C"), "2S");
        var r = s.Eights!;
        Assert.Equal((EightsStage.HandOver, Player(s, 0).SeatId, null), (r.Stage, r.WentOut, r.Up));
        Assert.Equal([0, 50 + 10 + 1 + 7, 10 + 3], r.Players.Select(p => p.Against));
        // Now they're on the table.
        Assert.Equal(["AS", "7H", "8C", "KD"], ParlorProjector.Stage(s, T0).Eights!.Players[1].Cards);

        s = Do(s, new NextHand(T0, Player(s, 1).SeatId, 1, 1));
        Assert.Equal((2, 1), (s.Eights!.Hand, Up(s))); // the next one begins
        Assert.Null(ParlorProjector.Stage(s, T0).Eights!.Players[1].Cards);
        Assert.True(s.Eights.IsLastHand);
        AllThere(s);

        foreach (var (p, hand) in s.Eights.Players.Zip(["KH KS", "2C", "4D"])) p.Cards = Cards(hand);
        (s.Eights.Pile, s.Eights.Stock) = (["QC"], []);
        s = Do(Lay(s, "2C"), new NextHand(T0, null, 1, 2));
        Assert.Equal([20, 68, 17], s.Eights!.Players.Select(p => p.Against));
        // The fewest is best: 17, 20, 68. Nothing for whoever is last.
        Assert.Equal([2, 0, 3], s.Eights.Players.Select(p => s.FindPlayer(p.SeatId)!.Score));
        Assert.Contains("had the fewest points left: 17.", s.Notes.Single().Moments.Single().Text);
    }

    [Fact]
    public void When_the_time_is_up_a_card_is_drawn_and_somebody_who_is_away_gets_less_of_it()
    {
        var s = Rigged("QS", "3C 2S", "5C 6C", "7C 9C");
        Assert.Equal(T0.AddSeconds(25), s.Eights!.Deadline);
        s = TimeUp(s);
        Assert.Equal((1, 3, true), (Up(s), Player(s, 0).Cards.Count, Player(s, 0).Away)); // and doesn't lay it, whatever it is
        s = TimeUp(TimeUp(s));
        // Round the table once: 25 seconds for each of the others, one more each time for a late tap, and now only five.
        Assert.Equal((0, T0.AddSeconds(3 * 26 + 5)), (Up(s), s.Eights!.Deadline));
        s = Do(s, new DrawOrPass(T0, Player(s, 0).SeatId, 1, s.Eights.Turn));
        Assert.False(Player(s, 0).Away);
        Assert.Null(Started(ParlorGames.CrazyEights, 3, pace: Pace.NoClock).Eights!.Deadline);
    }

    [Fact]
    public void Whoever_leaves_takes_no_cards_along()
    {
        var s = Rigged("QS", "3C 2S", "5C 6C", "7C 9C");
        var (first, second, third) = (Player(s, 0).SeatId, Player(s, 1).SeatId, Player(s, 2).SeatId);
        s = Do(s, new RemoveParlorPlayer(T0, first));
        Assert.Equal((second, 2, "QS"), (s.Eights!.Up, s.Eights.Players.Count, s.Eights.Pile[^1]));
        AllThere(s);
        s = Do(s, new RemoveParlorPlayer(T0, third));
        Assert.True(s.BetweenRounds);
        Assert.Equal(3, s.FindPlayer(second)!.Score);
    }

    [Fact]
    public void Nobody_sees_anybody_elses_cards_or_what_is_still_to_come()
    {
        var s = Started(ParlorGames.CrazyEights, 4, seed: 3);
        for (var i = 0; i < 60 && s.Eights!.Stage == EightsStage.Playing; i++, s = PlayOn(s))
        {
            foreach (var me in s.Eights.Players.Select(p => p.SeatId))
            {
                // Everybody else's cards and the stock all go round one place.
                var other = Copy(s);
                var r = other.Eights!;
                var hidden = r.Players.Where(p => p.SeatId != me).SelectMany(p => p.Cards).Concat(r.Stock).ToList();
                var turned = new Queue<string>([.. hidden.Skip(1), hidden[0]]);
                foreach (var p in r.Players.Where(p => p.SeatId != me)) p.Cards = [.. p.Cards.Select(_ => turned.Dequeue())];
                r.Stock = [.. turned];
                if (r.Up != me && r.Drawn is not null) r.Drawn = "9C";
                Assert.Equal(Json(Phone(s, me)), Json(Phone(other, me)));
                Assert.Equal(CardHints.For(s, me), CardHints.For(other, me));
                Assert.Equal(r.Up == me, CardHints.For(s, me) is not null);
            }
        }
        Assert.Equal(EightsStage.HandOver, s.Eights!.Stage);
    }

    [Theory]
    [InlineData("QS", null, "2S 3S 4D", "3S|The three of spades")] // the other spade can follow on either, and the three costs more
    [InlineData("QS", null, "2S 5D 5H 5C", "2S|The two of spades")]
    [InlineData("QS", null, "QH 9H 7H 4S", "QH|The queen of hearts")] // two hearts to follow
    [InlineData("QS", null, "8D 2S", "2S|The two of spades")] // keep the eight
    [InlineData("QS", null, "8D 2H 3H 4C", "8D H|An eight, and ask for hearts")]
    [InlineData("QS", null, "8D", "8D S|An eight, and ask for spades")]
    [InlineData("QS", null, "2H 3D", "|Draw a card")]
    [InlineData("8S", 'D', "2S 3D", "3D|The three of diamonds")]
    public void A_hint_says_which_card_and_why(string top, char? asked, string cards, string expected)
    {
        var (move, title) = (expected.Split('|')[0], expected.Split('|')[1]);
        var advice = EightsHints.For(new(Cards(cards), top, asked, 5, CanDraw: true, HasDrawn: false));
        Assert.Equal((move, title), ($"{advice.Card} {advice.Suit}".Trim(), advice.Hint.Title));
    }

    [Fact]
    public void A_hint_gets_rid_of_what_is_expensive_when_somebody_is_about_to_go_out()
    {
        var seen = new EightsSeen(Cards("KS 2S 3S 8H 4C"), "QS", null, 5, CanDraw: true, HasDrawn: false);
        Assert.NotEqual("8H", EightsHints.For(seen).Card);
        var hurry = EightsHints.For(seen with { Fewest = 1 });
        Assert.Equal(("8H", 'S'), (hurry.Card, hurry.Suit));
        Assert.Contains("Somebody is down to one card, and an eight left in your hand counts 50 against you", hurry.Hint.Why);
        Assert.Contains("it would count 10 against you", EightsHints.For(seen with { Fewest = 1, Cards = Cards("KS 2S 3S") }).Hint.Why);
    }

    [Fact]
    public void Playing_by_the_hints_beats_laying_whatever_fits()
    {
        // One of four follows the hints. By chance alone they'd come first in a quarter of the games.
        var won = 0;
        const int Games = 200;
        Parallel.For(0, Games, seed =>
        {
            var s = Started(ParlorGames.CrazyEights, 4, hands: 3, seed: seed);
            while (!s.BetweenRounds)
            {
                var r = s.Eights!;
                if (r.Stage == EightsStage.HandOver || r.Up == Seat(1)) { s = PlayOn(s); continue; }
                var fits = CrazyEights.Find(r, r.Up!.Value)!.Cards.Find(c => CrazyEights.Fits(r, c));
                s = fits is null ? Draw(s) : Lay(s, fits, fits[1]);
            }
            if (s.FindPlayer(Seat(1))!.Score == 3) Interlocked.Increment(ref won);
        });
        Assert.InRange(won, Games * 35 / 100, Games);
    }
}
