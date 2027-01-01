using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Poker (#165): which hand wins, whose turn it is, what a raise may be, who gets which pot, and whose cards are whose business.</summary>
public class PokerTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 22, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static Guid Seat(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, CardTable? table = null)
    {
        var s = ParlorEngine.NewEvening(seed, ContentRating.Mature);
        for (var i = 1; i <= players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i}", IsHost: i == 1, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.Poker.Id, pace, table));
    }

    /// <summary>Whoever is up does this.</summary>
    private static ParlorState Move(ParlorState s, PokerMove move, int to = 0) => Do(s, new MakePokerMove(T0, s.Poker!.Up!.Value, s.Round, s.Poker.Turn, move, to));
    private static ParlorState Moves(ParlorState s, params PokerMove[] moves) => moves.Aggregate(s, (x, m) => Move(x, m));
    private static ParlorState Next(ParlorState s) => Do(s, new NextHand(T0, null, s.Round, s.Poker!.Hand));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(s.Poker!.Deadline!.Value.AddSeconds(1)));
    private static PokerCardsView Phone(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Cards!;

    /// <summary>The players from the dealer's left round to the dealer: small blind, big blind, … , dealer.</summary>
    private static List<PokerPlayer> Table(ParlorState s)
    {
        var at = s.Poker!.Players.FindIndex(p => p.SeatId == s.Poker.Button);
        return Enumerable.Range(1, s.Poker.Players.Count).Select(i => s.Poker.Players[(at + i) % s.Poker.Players.Count]).ToList();
    }

    /// <summary>A hand just dealt, with these chips (before the blinds) and cards, from the small blind round to the dealer.</summary>
    private static ParlorState Rigged(string board, params (int Chips, string Cards)[] table)
    {
        var s = Started(table.Length);
        s.Poker!.Board = [.. board.Split(' ')];
        foreach (var (p, (chips, cards)) in Table(s).Zip(table))
        {
            Assert.True(chips >= p.InPot);
            (p.Began, p.Chips, p.Cards) = (chips, chips - p.InPot, [.. cards.Split(' ')]);
        }
        return s;
    }

    // ------------------------------------------------------------------ which hand wins

    [Theory]
    [InlineData("AS KS QS JS TS 2H 3D", PokerKind.StraightFlush, "a royal flush")]
    [InlineData("9H 8H 7H 6H 5H AH KH", PokerKind.StraightFlush, "a straight flush, nine high")]
    [InlineData("5D 4D 3D 2D AD KH QH", PokerKind.StraightFlush, "a straight flush, five high")]
    [InlineData("7S 7H 7D 7C KS KH 2D", PokerKind.FourOfAKind, "four sevens")]
    [InlineData("KS KH KD 4C 4S 9H 2D", PokerKind.FullHouse, "a full house, kings over fours")]
    [InlineData("KS KH KD 4C 4S 4H 2D", PokerKind.FullHouse, "a full house, kings over fours")]
    [InlineData("KS KH KD 4C 4S 9H 9D", PokerKind.FullHouse, "a full house, kings over nines")]
    [InlineData("AC 9C 7C 4C 2C 5H 3D", PokerKind.Flush, "a flush, ace high")]
    [InlineData("TS 9H 8D 7C 6S 2H 2D", PokerKind.Straight, "a straight, ten high")]
    [InlineData("AS 2H 3D 4C 5S KH KD", PokerKind.Straight, "a straight, five high")]
    [InlineData("QS KH AD 2C 3S 7H 8D", PokerKind.HighCard, "ace high")]
    [InlineData("6S 6H 6D AC KS 9H 2D", PokerKind.ThreeOfAKind, "three sixes")]
    [InlineData("KS KH 4D 4C 9S 9H 2D", PokerKind.TwoPair, "two pair, kings and nines")]
    [InlineData("TS TH", PokerKind.Pair, "a pair of tens")]
    [InlineData("QS 2H", PokerKind.HighCard, "queen high")]
    public void A_hand_is_called_by_its_name(string cards, PokerKind kind, string name)
    {
        var hand = PokerHands.Best(cards.Split(' '));
        Assert.Equal((kind, name), (hand.Kind, hand.Name));
    }

    [Theory]
    [InlineData("KS KH 4D 4C 9S", "KD KC 4H 4S 8S")] // the same two pair: the fifth card decides
    [InlineData("KS KH 4D 4C 9S", "QS QH JD JC AS")]
    [InlineData("AS QH 9D 5C 3S", "AH QD 9C 5S 2H")]
    [InlineData("6S 5H 4D 3C 2S", "AS 2H 3D 4C 5S")] // a five-high straight is the lowest
    [InlineData("3S 3H 3D 2C 2S", "2H 2D 2C AC AS")]
    [InlineData("AC 9C 7C 4C 2C", "AD 9D 7D 3D 2D")]
    public void The_better_hand_wins(string better, string worse) =>
        Assert.True(PokerHands.Best(better.Split(' ')).Score > PokerHands.Best(worse.Split(' ')).Score);

    [Fact]
    public void Seven_cards_are_worth_their_best_five()
    {
        var rng = new SeededRandom(42);
        for (var n = 0; n < 400; n++)
        {
            var seven = rng.Pick(Cards.Pack, 7);
            var best = (from i in Enumerable.Range(0, 7) from j in Enumerable.Range(i + 1, 6 - i)
                        select PokerHands.Best(seven.Where((_, at) => at != i && at != j).ToList()).Score).Max();
            Assert.Equal(best, PokerHands.Best(seven).Score);
        }
    }

    // ------------------------------------------------------------------ dealing and turns

    [Fact]
    public void Two_cards_each_blinds_in_and_the_player_after_them_starts()
    {
        var s = Started(4);
        var t = Table(s);
        Assert.Equal((1, 10, 10, 20), (s.Poker!.Hand, s.Poker.Hands, s.Poker.SmallBlind, s.Poker.BigBlind));
        Assert.Equal([10, 20, 0, 0], t.Select(p => p.InPot));
        Assert.Equal(t[2].SeatId, s.Poker.Up);
        Assert.Equal(4 * 2 + 5, t.SelectMany(p => p.Cards).Concat(s.Poker.Board).Distinct().Count());
        Assert.Equal(T0.AddSeconds(30), s.Poker.Deadline);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(6)]
    [InlineData(12)]
    public void It_is_one_deck_so_no_card_is_ever_in_two_places(int players)
    {
        var dealt = new List<string>();
        for (var seed = 1; seed <= 5; seed++)
        {
            var s = Started(players, seed: seed);
            for (; s.Poker!.Stage != PokerStage.Scores; s = Next(s))
            {
                var cards = s.Poker.Players.SelectMany(p => p.Cards).Concat(s.Poker.Board).ToList();
                Assert.Equal(players * 2 + 5, cards.Count);
                Assert.Equal(cards.Count, cards.Distinct().Count());
                Assert.All(cards, c => Assert.Contains(c, Cards.Pack));
                dealt.Add(string.Join(' ', cards));
                while (s.Poker!.Stage == PokerStage.Betting) s = Move(s, PokerMove.Fold);
            }
        }
        Assert.Equal(dealt.Count, dealt.Distinct().Count()); // and every hand is shuffled anew
    }

    [Fact]
    public void A_game_saved_before_there_was_a_choice_goes_on_in_the_middle_of_a_hand()
    {
        var old = System.Text.Json.Nodes.JsonNode.Parse(GameJson.Serialize(Move(Started(3), PokerMove.Call)))!;
        foreach (var added in new[] { "lastCalled", "hints" }) Assert.True(old["poker"]!.AsObject().Remove(added), added);
        var s = GameJson.Deserialize<ParlorState>(old.ToJsonString());
        Assert.Equal((10, false, true), (s.Poker!.Hands, s.Poker.IsLastHand, s.Poker.Hints));
        for (var i = 0; i < 300 && !s.BetweenRounds; i++) s = TimeUp(s);
        Assert.Equal((true, 10), (s.BetweenRounds, s.Poker!.Hand));
    }

    [Fact]
    public void The_big_blind_has_a_say_and_then_the_cards_come_three_one_one()
    {
        var s = Moves(Started(3), PokerMove.Call, PokerMove.Call);
        Assert.Equal((0, Table(s)[1].SeatId), (s.Poker!.Shown, s.Poker.Up));
        Assert.Equal((0, 40), (Phone(s, s.Poker.Up!.Value).ToCall, Phone(s, s.Poker.Up.Value).RaiseFrom));
        foreach (var shown in new[] { 3, 4, 5 })
        {
            s = shown == 3 ? Move(s, PokerMove.Check) : Moves(s, PokerMove.Check, PokerMove.Check, PokerMove.Check);
            Assert.Equal((shown, Table(s)[0].SeatId), (s.Poker!.Shown, s.Poker.Up)); // after the flop the small blind is first
        }
        s = Moves(s, PokerMove.Check, PokerMove.Check, PokerMove.Check);
        Assert.Equal(PokerStage.HandOver, s.Poker!.Stage);
        Assert.Equal(60, s.Poker.Pots.Sum(p => p.Chips));
    }

    [Fact]
    public void With_two_players_the_dealer_has_the_small_blind_and_goes_first_then_last()
    {
        var s = Started(2);
        var dealer = s.Poker!.Button;
        Assert.Equal((10, dealer), (Poker.Find(s.Poker, dealer)!.InPot, s.Poker.Up));
        s = Moves(s, PokerMove.Call, PokerMove.Check);
        Assert.Equal(3, s.Poker!.Shown);
        Assert.NotEqual(dealer, s.Poker.Up);
        s = Move(s, PokerMove.Fold);
        Assert.NotEqual(dealer, Next(s).Poker!.Button); // the button moves on
    }

    [Fact]
    public void A_tap_for_a_turn_that_has_passed_changes_nothing()
    {
        var s = Started(3);
        var call = new MakePokerMove(T0, s.Poker!.Up!.Value, s.Round, s.Poker.Turn, PokerMove.Call);
        var after = Do(s, call);
        Assert.Same(after, Do(after, call));
        Assert.Same(s, Do(s, new MakePokerMove(T0, Table(s)[0].SeatId, s.Round, s.Poker.Turn, PokerMove.Fold))); // not their turn
    }

    // ------------------------------------------------------------------ raising

    [Fact]
    public void A_raise_is_at_least_as_big_as_the_last_one()
    {
        var s = Started(4);
        Assert.Contains("between 40 and 1000", Assert.Throws<GameRuleException>(() => Move(s, PokerMove.Raise, 39)).Message);
        s = Move(s, PokerMove.Raise, 100); // 80 more
        Assert.Contains("between 180 and 1000", Assert.Throws<GameRuleException>(() => Move(s, PokerMove.Raise, 179)).Message);
        Assert.Contains("between 180 and 1000", Assert.Throws<GameRuleException>(() => Move(s, PokerMove.Raise, 1001)).Message);
        Assert.Contains("100 chips to stay in", Assert.Throws<GameRuleException>(() => Move(s, PokerMove.Check)).Message);
        s = Moves(Move(s, PokerMove.Raise, 180), PokerMove.Fold, PokerMove.Fold);
        // Back to the first raiser, who may raise again.
        Assert.Equal((Table(s)[2].SeatId, 80, 260), (s.Poker!.Up, Phone(s, s.Poker.Up!.Value).ToCall, Phone(s, s.Poker.Up.Value).RaiseFrom));
    }

    [Fact]
    public void All_in_for_less_than_a_raise_does_not_let_whoever_called_raise_again()
    {
        // Small blind, big blind, then the first to act, then the dealer with 150.
        var s = Rigged("2S 7H 9D JC 3S", (1000, "AS AH"), (1000, "KS KH"), (1000, "QS QH"), (150, "TS TH"));
        s = Move(s, PokerMove.Raise, 100);
        s = Move(s, PokerMove.Raise, 150); // all in: 50 more, where a raise would be 80
        s = Move(s, PokerMove.Call); // the small blind hadn't spoken, and could have raised
        s = Move(s, PokerMove.Fold);
        var first = s.Poker!.Up!.Value;
        Assert.Equal(Table(s)[2].SeatId, first);
        Assert.Equal((50, null), (Phone(s, first).ToCall, Phone(s, first).RaiseFrom));
        Assert.Contains("can't raise", Assert.Throws<GameRuleException>(() => Move(s, PokerMove.Raise, 400)).Message);
        Assert.Equal(3, Move(s, PokerMove.Call).Poker!.Shown);
    }

    [Fact]
    public void The_last_one_with_chips_has_nothing_to_bet_against()
    {
        var s = Rigged("2S 7H 9D JC 3S", (1000, "AS AH"), (200, "KS KH"), (1000, "4S 5H"));
        s = Move(s, PokerMove.Fold);
        s = Move(s, PokerMove.Raise, 1000);
        Assert.Null(Phone(s, s.Poker!.Up!.Value).RaiseFrom); // 200 doesn't cover it: call or fold
        s = Move(s, PokerMove.Call);
        // Straight to the last card, and what nobody could match went back.
        Assert.Equal((PokerStage.HandOver, 5, 400), (s.Poker!.Stage, s.Poker.Shown, s.Poker.Pots.Single().Chips));
        Assert.Equal((1200, 0, 1), (Table(s)[0].Chips, Table(s)[1].Chips, Table(s)[1].OutIn));
    }

    [Fact]
    public void Whoever_still_has_chips_is_not_asked_again_once_everyone_else_is_all_in()
    {
        var s = Rigged("2S 7H 9D JC 3S", (1000, "AS AH"), (200, "KS KH"), (1000, "4S 5H"));
        s = Move(Move(s, PokerMove.Fold), PokerMove.Raise, 500);
        s = Move(s, PokerMove.Call);
        Assert.Equal((PokerStage.HandOver, 5), (s.Poker!.Stage, s.Poker.Shown));
        Assert.Equal(1200, Table(s)[0].Chips);
    }

    // ------------------------------------------------------------------ the pots

    [Fact]
    public void Everyone_else_folding_wins_without_showing()
    {
        var s = Move(Started(3), PokerMove.Raise, 200);
        var raiser = Table(s)[2].SeatId;
        s = Moves(s, PokerMove.Fold, PokerMove.Fold);
        var pot = Assert.Single(s.Poker!.Pots);
        Assert.Equal((50, null), (pot.Chips, pot.Hand)); // the blinds and the 20 that matched them; the other 180 came back
        Assert.Equal(1030, Poker.Find(s.Poker, raiser)!.Chips);
        Assert.All(ParlorProjector.Stage(s, T0).Poker!.Players, p => Assert.Null(p.Cards));

        // Unless they want to. Once is enough.
        var show = new ShowCards(T0, raiser, s.Round, 1);
        Assert.True(Phone(s, raiser).CanShow);
        s = Do(s, show);
        Assert.Equal(Poker.Find(s.Poker!, raiser)!.Cards, ParlorProjector.Stage(s, T0).Poker!.Players.Single(p => p.SeatId == raiser).Cards);
        Assert.Same(s, Do(s, show));
        Assert.False(Phone(s, raiser).CanShow);
    }

    [Fact]
    public void Someone_all_in_wins_only_what_they_matched_and_the_rest_is_a_side_pot()
    {
        // The best hand has the fewest chips, the second best the next fewest.
        var s = Rigged("2S 7H 9D JC 3S", (300, "KS KH"), (100, "AS AH"), (1000, "QS QH"), (1000, "4D 5H"));
        s = Move(s, PokerMove.Raise, 1000);
        s = Move(s, PokerMove.Fold);
        s = Moves(s, PokerMove.Call, PokerMove.Call);
        Assert.Equal([(300, "a pair of aces"), (400, "a pair of kings")], s.Poker!.Pots.Select(p => (p.Chips, p.Hand!)));
        Assert.Equal([400, 300, 700, 1000], Table(s).Select(p => p.Chips));
        Assert.All(Table(s), p => Assert.Null(p.OutIn));
    }

    [Fact]
    public void Equal_hands_split_the_pot_and_an_odd_chip_goes_left_of_the_dealer()
    {
        // The board is everybody's best hand. The small blind folds with 15 in, so there are 55 chips for two.
        var s = Rigged("AS KS QS JS TS", (1000, "2H 3H"), (1000, "4H 5H"), (1000, "6H 7H"));
        s.Poker!.Players.First(p => p.SeatId == Table(s)[0].SeatId).InPot = 15;
        s = Moves(s, PokerMove.Call, PokerMove.Fold, PokerMove.Check);
        while (s.Poker!.Stage == PokerStage.Betting) s = Move(s, PokerMove.Check);
        var pot = s.Poker.Pots.Single();
        Assert.Equal((55, "a royal flush", 2), (pot.Chips, pot.Hand, pot.Winners.Count));
        Assert.Equal([0, 28, 27], Table(s).Select(p => p.Won));
    }

    [Fact]
    public void What_someone_put_in_before_they_left_stays_in_the_pot()
    {
        var s = Rigged("2S 7H 9D JC 3S", (1000, "AS AH"), (1000, "KS KH"), (1000, "QS QH"));
        s = Moves(Move(s, PokerMove.Raise, 300), PokerMove.Call, PokerMove.Call);
        var (small, big, dealer) = (Table(s)[0].SeatId, Table(s)[1].SeatId, Table(s)[2].SeatId);
        s = Do(s, new RemoveParlorPlayer(T0, big)); // not their turn: whoever is up keeps it
        Assert.Equal(small, s.Poker!.Up);
        s = Move(s, PokerMove.Check);
        Assert.Equal(dealer, s.Poker!.Up);
        s = Do(s, new RemoveParlorPlayer(T0, dealer)); // their turn, and it leaves one
        Assert.Equal((PokerStage.HandOver, 900, 1600), (s.Poker!.Stage, s.Poker.Pots.Single().Chips, Poker.Find(s.Poker, small)!.Chips));
        Assert.Equal([small], ParlorProjector.Stage(s, T0).Poker!.Players.Select(p => p.SeatId));
        Assert.True(Next(s).BetweenRounds);
    }

    // ------------------------------------------------------------------ the clock

    [Fact]
    public void Time_running_out_checks_when_it_is_free_and_folds_when_it_is_not()
    {
        var s = Started(3);
        var (first, big) = (s.Poker!.Up!.Value, Table(s)[1].SeatId);
        Assert.Same(s, Do(s, new ParlorTick(T0.AddSeconds(30)))); // a second for a tap on its way
        s = TimeUp(s);
        Assert.True(Poker.Find(s.Poker!, first) is { Folded: true, Away: true });
        s = Move(s, PokerMove.Call);
        s = TimeUp(s);
        Assert.True(Poker.Find(s.Poker!, big) is { Folded: false, Away: true });

        // The table doesn't wait the whole time for them again, until they're back.
        s = Move(s, PokerMove.Check);
        Assert.Equal((big, T0.AddSeconds(5)), (s.Poker!.Up, s.Poker.Deadline));
        s = Move(s, PokerMove.Check);
        Assert.False(Poker.Find(s.Poker!, big)!.Away);
    }

    [Fact]
    public void Without_a_clock_the_host_can_move_the_table_along()
    {
        var s = Started(3, Pace.NoClock);
        var first = s.Poker!.Up!.Value;
        Assert.Null(s.Poker.Deadline);
        s = Do(s, new CallTime(T0));
        s = Do(s, new ParlorTick(T0.AddSeconds(1)));
        Assert.True(Poker.Find(s.Poker!, first)!.Folded);
        Assert.Null(s.Poker!.Deadline);
    }

    // ------------------------------------------------------------------ the whole game

    [Fact]
    public void The_blinds_go_up_and_the_button_goes_round()
    {
        var s = Started(3);
        var dealers = new List<Guid>();
        var blinds = new List<int>();
        while (s.Poker!.Stage != PokerStage.Scores)
        {
            dealers.Add(s.Poker.Button);
            blinds.Add(s.Poker.BigBlind);
            s = Next(Moves(s, PokerMove.Fold, PokerMove.Fold));
        }
        Assert.Equal([20, 20, 40, 40, 60, 60, 100, 100, 200, 200], blinds);
        Assert.Equal(3, dealers.Take(3).Distinct().Count());
        Assert.Equal(dealers.Take(7), dealers.Skip(3));
    }

    [Fact]
    public void The_host_can_make_this_hand_the_last()
    {
        var s = Do(Started(3), new LastHand(T0, 1));
        var view = ParlorProjector.Stage(s, T0).Poker!;
        Assert.Equal((1, 10, true), (view.Hand, view.Hands, view.Last));
        s = Next(Moves(s, PokerMove.Fold, PokerMove.Fold));
        Assert.Equal(PokerStage.Scores, s.Poker!.Stage);
        // 1,010, then 1,000, then 990.
        Assert.Equal([3, 2, 0], new[] { 1, 2, 0 }.Select(i => s.FindPlayer(Table(s)[i].SeatId)!.Score));
    }

    [Fact]
    public void The_host_picks_how_many_hands_it_is_or_plays_until_one_player_has_every_chip()
    {
        var s = Started(3, table: new CardTable(Hands: 2));
        s = Next(Moves(s, PokerMove.Fold, PokerMove.Fold));
        Assert.True(ParlorProjector.Stage(s, T0).Poker!.Last);
        Assert.Equal(PokerStage.Scores, Next(Moves(s, PokerMove.Fold, PokerMove.Fold)).Poker!.Stage);

        // Without a number: far past the usual ten, while two still have chips.
        s = Started(3, table: new CardTable(Hands: null));
        for (var i = 1; i <= 30; i++)
        {
            Assert.Equal((i, null, false), (ParlorProjector.Stage(s, T0).Poker!.Hand, ParlorProjector.Stage(s, T0).Poker!.Hands, ParlorProjector.Stage(s, T0).Poker!.Last));
            foreach (var p in s.Poker!.Players) (p.Chips, p.InPot, p.Street) = (1_000, 0, 0); // the blinds would have eaten them up
            s = Next(Moves(s, PokerMove.Fold, PokerMove.Fold));
        }
        foreach (var p in s.Poker!.Players.Skip(1)) (p.Chips, p.InPot, p.Street) = (0, 0, 0);
        s.Poker.Stage = PokerStage.HandOver;
        Assert.True(ParlorProjector.Stage(s, T0).Poker!.Last);
        Assert.Equal(PokerStage.Scores, Next(s).Poker!.Stage);
    }

    [Fact]
    public void Who_lasted_longer_or_had_more_comes_first_among_those_who_are_out()
    {
        // Two lose everything to the third in one hand. The one who came into it with more is second.
        var s = Rigged("2S 7H 9D JC 3S", (700, "KS KH"), (500, "QS QH"), (1000, "AS AH"));
        s = Moves(Move(s, PokerMove.Raise, 1000), PokerMove.Call, PokerMove.Call);
        Assert.Equal([0, 0, 2200], Table(s).Select(p => p.Chips));
        s = Next(s);
        Assert.Equal(PokerStage.Scores, s.Poker!.Stage);
        Assert.Equal([2, 0, 3], Table(s).Select(p => s.FindPlayer(p.SeatId)!.Score));
    }

    [Fact]
    public void Chips_are_never_made_or_lost_whatever_people_do()
    {
        for (var seed = 1; seed <= 150; seed++)
        {
            var rng = new SeededRandom(seed);
            var players = 2 + rng.Next(8);
            var s = Started(players, seed: seed);
            var total = players * Poker.StartWith;
            for (var moves = 0; !s.BetweenRounds; moves++)
            {
                Assert.True(moves < 3_000, $"seed {seed} never ends");
                var r = s.Poker!;
                // Now and then somebody leaves, with what's in front of them.
                if (rng.Next(200) == 0 && r.Players.Where(p => !p.Gone).ToList() is { Count: > 0 } here)
                {
                    var who = here[rng.Next(here.Count)];
                    s = Do(s, new RemoveParlorPlayer(T0, who.SeatId));
                    total -= who.Chips;
                }
                else if (r.Stage == PokerStage.HandOver) s = Next(s);
                else if (rng.Next(30) == 0) s = TimeUp(s);
                else
                {
                    var me = Phone(s, r.Up!.Value);
                    Assert.True(me.IsUp);
                    s = (rng.Next(6), me) switch
                    {
                        (0, { ToCall: > 0 }) => Move(s, PokerMove.Fold),
                        (1 or 2, { RaiseFrom: { } from, RaiseTo: { } to }) => Move(s, PokerMove.Raise, rng.Next(4) == 0 ? to : from + rng.Next(Math.Min(200, to - from) + 1)),
                        (_, { ToCall: 0 }) => Move(s, PokerMove.Check),
                        _ => Move(s, PokerMove.Call),
                    };
                }
                var now = s.Poker!;
                Assert.Equal(total, now.Players.Sum(p => p.Chips) + (now.Stage == PokerStage.Betting ? now.Players.Sum(p => p.InPot) : 0));
                Assert.All(now.Players, p => Assert.True(p.Chips >= 0));
                if (now.Stage == PokerStage.HandOver) Assert.Equal(now.Pots.Sum(p => p.Chips), now.Players.Sum(p => p.Won));
            }
        }
    }

    // ------------------------------------------------------------------ the secrets

    [Fact]
    public void No_screen_depends_on_anyone_elses_cards_or_on_the_ones_to_come()
    {
        for (var seed = 1; seed <= 12; seed++)
        {
            var s = Started(4, seed: seed);
            for (var step = 0; s.Poker!.Stage == PokerStage.Betting; step++)
            {
                // The same hand, had everyone's cards and the rest of the board been others.
                var used = s.Poker.Players.SelectMany(p => p.Cards).Concat(s.Poker.Board).ToList();
                var others = new Queue<string>(Cards.Pack.Except(used));
                ParlorState Had(Guid? keep)
                {
                    var x = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
                    var fresh = new Queue<string>(others);
                    foreach (var p in x.Poker!.Players.Where(p => p.SeatId != keep)) p.Cards = [fresh.Dequeue(), fresh.Dequeue()];
                    for (var i = x.Poker.Shown; i < 5; i++) x.Poker.Board[i] = fresh.Dequeue();
                    return x;
                }
                Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(s, T0)), GameJson.Serialize(ParlorProjector.Stage(Had(null), T0)));
                foreach (var p in s.Poker.Players)
                    Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, p.SeatId, T0)), GameJson.Serialize(ParlorProjector.Player(Had(p.SeatId), p.SeatId, T0)));
                s = step == 1 ? Move(s, PokerMove.Fold) : Move(s, Phone(s, s.Poker.Up!.Value).ToCall > 0 ? PokerMove.Call : PokerMove.Check);
            }
            // At the showdown the cards still in are on the table. Whoever folded keeps theirs to themselves.
            var view = ParlorProjector.Stage(s, T0).Poker!;
            Assert.All(view.Players, p => Assert.Equal(p.Folded, p.Cards is null));
        }
    }

    [Fact]
    public void Someone_who_comes_late_watches_until_the_next_game()
    {
        var s = Do(Started(2), new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Null(ParlorProjector.Player(s, Seat(9), T0).Cards);
        Assert.Throws<GameRuleException>(() => Do(Move(s, PokerMove.Fold), new NextHand(T0, Seat(9), s.Round, 1)));
    }
}
