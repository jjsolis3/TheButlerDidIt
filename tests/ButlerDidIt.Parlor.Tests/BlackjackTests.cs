using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Blackjack (#165): everyone against the house at once, the sums, the bets, and the one card nobody may see.</summary>
public class BlackjackTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 21, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));
    private static readonly Guid A = Seat(1), B = Seat(2), C = Seat(3);

    private static Guid Seat(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(int players = 2, Pace pace = Pace.Normal, long seed = 7, ContentRating rating = ContentRating.Mature)
    {
        var s = ParlorEngine.NewEvening(seed, rating);
        for (var i = 1; i <= players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i}", IsHost: i == 1, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.Blackjack.Id, pace));
    }

    private static ParlorState Bet(ParlorState s, Guid seat, int chips) => Do(s, new PlaceBet(T0, seat, s.Round, s.Blackjack!.Hand, chips));
    private static ParlorState Play(ParlorState s, Guid seat, BlackjackMove move) =>
        Do(s, new PlayHand(T0, seat, s.Round, s.Blackjack!.Hand, Blackjack.Find(s.Blackjack, seat)!.Step, move));
    private static ParlorState Next(ParlorState s) => Do(s, new NextHand(T0, null, s.Round, s.Blackjack!.Hand));
    private static BlackjackPlayer P(ParlorState s, Guid seat) => Blackjack.Find(s.Blackjack!, seat)!;
    private static BlackjackTurnView Turn(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Turn!;

    /// <summary>Everyone has bet, and these are the cards that came. The house's first is face up.</summary>
    private static ParlorState Dealt(string house, string a, string b, int bet = 50)
    {
        var s = Started();
        s.Blackjack!.Stage = BlackjackStage.Playing;
        s.Blackjack.House = [.. house.Split(' ')];
        foreach (var (seat, cards) in new[] { (A, a), (B, b) })
        {
            var p = P(s, seat);
            (p.Bet, p.Chips, p.Hands) = (bet, Blackjack.StartWith - bet, [new BlackjackHand { Bet = bet, Cards = [.. cards.Split(' ')] }]);
        }
        return s;
    }

    // ------------------------------------------------------------------ the sums

    [Theory]
    [InlineData("KS 7H", 17, false)]
    [InlineData("AS 6H", 17, true)]
    [InlineData("AS 6H TD", 17, false)]
    [InlineData("AS AH", 12, true)]
    [InlineData("AS AH 9C", 21, true)]
    [InlineData("AS AH AD AC", 14, true)]
    [InlineData("AS KH", 21, true)]
    [InlineData("QS KH 2C", 22, false)]
    public void Aces_count_eleven_until_that_is_too_many(string cards, int total, bool soft) => Assert.Equal((total, soft), Blackjack.Count(cards.Split(' ')));

    // ------------------------------------------------------------------ betting

    [Fact]
    public void Everyone_bets_at_once_and_the_last_bet_deals_the_cards()
    {
        var s = Started(3);
        Assert.Equal((BlackjackStage.Betting, 1, T0.AddSeconds(20)), (s.Blackjack!.Stage, s.Blackjack.Hand, s.Blackjack.Deadline));
        s = Bet(Bet(s, B, 200), A, 10);
        Assert.Equal(BlackjackStage.Betting, s.Blackjack!.Stage);
        Assert.Equal((0, 190, 200), (P(s, B).Chips, P(s, A).Chips, P(s, C).Chips));
        Assert.Same(s, Bet(s, A, 50)); // a bet stands

        Assert.Contains("at least 10", Assert.Throws<GameRuleException>(() => Bet(s, C, 9)).Message);
        Assert.Contains("You have 200", Assert.Throws<GameRuleException>(() => Bet(s, C, 201)).Message);
        Assert.Contains("next round", Assert.Throws<GameRuleException>(() => Bet(Do(s, new AddParlorPlayer(T0, Seat(4), "Late", false, false)), Seat(4), 10)).Message);

        s = Bet(s, C, 20);
        Assert.NotEqual(BlackjackStage.Betting, s.Blackjack!.Stage);
        Assert.All(s.Blackjack.Players, p => Assert.Equal(2, p.Hands.Single().Cards.Count));
    }

    [Fact]
    public void Whoever_has_not_bet_in_time_sits_this_hand_out()
    {
        var s = Bet(Started(), A, 50);
        Assert.Same(s, Do(s, new ParlorTick(T0.AddSeconds(20)))); // a second for a tap on its way
        s = Do(s, new ParlorTick(T0.AddSeconds(21)));
        Assert.Single(P(s, A).Hands);
        Assert.Empty(P(s, B).Hands);
        Assert.Equal(200, P(s, B).Chips);
        Assert.Empty(Turn(s, B).Moves);

        // Nobody at all: on to the next hand, and to the scores in the end.
        s = Started();
        for (var i = 1; i <= Blackjack.Hands; i++)
        {
            Assert.Equal((i, BlackjackStage.Betting), (s.Blackjack!.Hand, s.Blackjack.Stage));
            s = Do(s, new ParlorTick(s.Blackjack.Deadline!.Value.AddSeconds(1)));
        }
        Assert.True(s.BetweenRounds);
    }

    // ------------------------------------------------------------------ playing

    [Fact]
    public void Standing_on_more_than_the_house_wins_the_bet_and_less_loses_it()
    {
        var s = Dealt(house: "KS 8H", a: "KH 9C", b: "TD 7D");
        s = Play(s, A, BlackjackMove.Stand);
        Assert.Equal(BlackjackStage.Playing, s.Blackjack!.Stage);
        s = Play(s, B, BlackjackMove.Stand);
        Assert.Equal(BlackjackStage.Settled, s.Blackjack!.Stage);
        Assert.Equal((BlackjackResult.Won, 250, 50), (P(s, A).Hands[0].Result, P(s, A).Chips, P(s, A).Change));
        Assert.Equal((BlackjackResult.Lost, 150, -50), (P(s, B).Hands[0].Result, P(s, B).Chips, P(s, B).Change));
        Assert.Equal(["KS", "8H"], s.Blackjack.House); // 18 stands
    }

    [Fact]
    public void Equal_is_a_push_and_21_from_the_start_pays_three_for_two()
    {
        var s = Dealt(house: "KS 8H", a: "9H 9C", b: "AD KD", bet: 25);
        P(s, B).Hands[0].Done = true;
        s = Play(s, A, BlackjackMove.Stand);
        Assert.Equal((BlackjackResult.Push, 200, 0), (P(s, A).Hands[0].Result, P(s, A).Chips, P(s, A).Change));
        Assert.Equal((BlackjackResult.Blackjack, 238, 38), (P(s, B).Hands[0].Result, P(s, B).Chips, P(s, B).Change)); // 37½, rounded up
    }

    [Fact]
    public void Three_cards_that_make_21_are_not_a_blackjack()
    {
        var s = Play(Dealt(house: "KS 8H", a: "7H 7C 7D", b: "KD QD"), B, BlackjackMove.Stand);
        s = Play(s, A, BlackjackMove.Stand);
        Assert.Equal((BlackjackResult.Won, 50), (P(s, A).Hands[0].Result, P(s, A).Change));
    }

    [Fact]
    public void The_house_has_looked_and_its_21_ends_the_hand_at_once()
    {
        // Deals hands until the house has 21 from the start, and until a player has.
        var (houses, players) = (0, 0);
        for (var seed = 1; seed < 400 && (houses == 0 || players == 0); seed++)
        {
            var s = Bet(Bet(Started(seed: seed), A, 50), B, 50);
            if (Blackjack.Count(s.Blackjack!.House) is (21, _) && s.Blackjack.House.Count == 2)
            {
                houses++;
                Assert.Equal(BlackjackStage.Settled, s.Blackjack.Stage);
                Assert.All(s.Blackjack.Players, p => Assert.Equal(Blackjack.Count(p.Hands[0].Cards).Total == 21 ? 0 : -50, p.Change));
            }
            else if (Blackjack.Count(P(s, A).Hands[0].Cards).Total == 21)
            {
                players++;
                Assert.Empty(Turn(s, A).Moves);
            }
        }
        Assert.True(houses > 0 && players > 0);
    }

    [Fact]
    public void The_house_draws_up_to_17_but_only_while_a_bet_depends_on_it()
    {
        var s = Dealt(house: "6S 5H", a: "KH 9C", b: "TD 7D");
        s = Play(Play(s, A, BlackjackMove.Stand), B, BlackjackMove.Stand);
        Assert.InRange(Blackjack.Count(s.Blackjack!.House).Total, 17, 26);
        Assert.True(Blackjack.Count(s.Blackjack.House.SkipLast(1).ToList()).Total < 17);

        s = Dealt(house: "6S 5H", a: "KH 9C 5D", b: "TD 7D 8S");
        foreach (var p in s.Blackjack!.Players) p.Hands[0].Done = true;
        s = Do(s, new ParlorTick(s.Blackjack.Deadline!.Value.AddSeconds(1)));
        Assert.Equal(["6S", "5H"], s.Blackjack!.House);
        Assert.All(s.Blackjack.Players, p => Assert.Equal(BlackjackResult.Bust, p.Hands[0].Result));
    }

    [Fact]
    public void A_double_tap_draws_one_card()
    {
        var s = Dealt(house: "KS 8H", a: "2H 3C", b: "TD 7D");
        var hit = new PlayHand(T0, A, s.Round, 1, 0, BlackjackMove.Hit);
        s = Do(s, hit);
        Assert.Equal(3, P(s, A).Hands[0].Cards.Count);
        Assert.Same(s, Do(s, hit));
        Assert.Equal(4, P(Play(s, A, BlackjackMove.Hit), A).Hands[0].Cards.Count);
    }

    [Fact]
    public void Doubling_takes_the_bet_again_and_one_card()
    {
        var s = Play(Dealt(house: "KS 8H", a: "6H 5C", b: "TD 7D"), A, BlackjackMove.Double);
        Assert.Equal((100, 100, 3, true), (P(s, A).Hands[0].Bet, P(s, A).Chips, P(s, A).Hands[0].Cards.Count, P(s, A).Hands[0].Done));
        // Not with fewer chips than the bet, nor after a third card.
        Assert.DoesNotContain(BlackjackMove.Double, Turn(Dealt("KS 8H", "6H 5C", "TD 7D", bet: 120), A).Moves);
        s = Play(Dealt(house: "KS 8H", a: "2H 3C", b: "TD 7D"), A, BlackjackMove.Hit);
        Assert.Equal([BlackjackMove.Hit, BlackjackMove.Stand], Turn(s, A).Moves);
        Assert.Throws<GameRuleException>(() => Play(s, A, BlackjackMove.Double));
    }

    [Fact]
    public void A_pair_can_be_split_once_into_two_hands()
    {
        var s = Dealt(house: "KS 8H", a: "TH KC", b: "TD 7D"); // worth the same, so it's a pair
        Assert.Contains(BlackjackMove.Split, Turn(s, A).Moves);
        Assert.DoesNotContain(BlackjackMove.Split, Turn(s, B).Moves);
        s = Play(s, A, BlackjackMove.Split);
        Assert.Equal(100, P(s, A).Chips);
        Assert.Equal(new[] { "TH", "KC" }, P(s, A).Hands.Select(h => h.Cards[0]));
        Assert.All(P(s, A).Hands, h => Assert.Equal((2, 50), (h.Cards.Count, h.Bet)));
        Assert.DoesNotContain(BlackjackMove.Split, Turn(s, A).Moves);

        // One after the other, and 21 in a split hand is a win like any other.
        foreach (var (hand, cards) in P(s, A).Hands.Zip(new[] { "TH AS", "KC 9S" })) (hand.Cards, hand.Done) = ([.. cards.Split(' ')], false);
        Assert.Equal(0, Turn(s, A).Active);
        s = Play(s, A, BlackjackMove.Stand);
        Assert.Equal(1, Turn(s, A).Active);
        s = Play(Play(s, A, BlackjackMove.Stand), B, BlackjackMove.Stand);
        Assert.Equal(new BlackjackResult?[] { BlackjackResult.Won, BlackjackResult.Won }, P(s, A).Hands.Select(h => h.Result));
        Assert.Equal((300, 100), (P(s, A).Chips, P(s, A).Change));

        // Split aces get one card each and no more.
        s = Play(Dealt(house: "KS 8H", a: "AH AC", b: "TD 7D"), A, BlackjackMove.Split);
        Assert.All(P(s, A).Hands, h => Assert.Equal((2, true), (h.Cards.Count, h.Done)));
    }

    [Fact]
    public void Running_out_of_time_stands_and_a_settled_hand_moves_on_by_itself()
    {
        var s = Dealt(house: "KS 8H", a: "KH 9C", b: "2D 3D");
        s = Do(s, new ParlorTick(s.Blackjack!.Deadline!.Value.AddSeconds(1)));
        Assert.Equal((BlackjackStage.Settled, BlackjackResult.Lost), (s.Blackjack!.Stage, P(s, B).Hands[0].Result));
        var next = Do(s, new ParlorTick(s.Blackjack.Deadline!.Value.AddSeconds(1)));
        Assert.Equal((BlackjackStage.Betting, 2), (next.Blackjack!.Stage, next.Blackjack.Hand));
        // Or as soon as anyone in the game says so, once.
        var tap = new NextHand(T0, B, s.Round, 1);
        next = Do(s, tap);
        Assert.Equal(2, next.Blackjack!.Hand);
        Assert.Same(next, Do(next, tap));
        Assert.Throws<GameRuleException>(() => Do(Do(s, new AddParlorPlayer(T0, C, "Late", false, false)), new NextHand(T0, C, s.Round, 1)));
    }

    // ------------------------------------------------------------------ the end

    [Fact]
    public void Whoever_runs_out_gets_a_few_chips_on_the_house()
    {
        var s = Dealt(house: "KS 8H", a: "TD 7D", b: "KH 9C", bet: 200);
        s = Next(Play(Play(s, A, BlackjackMove.Stand), B, BlackjackMove.Stand));
        Assert.Equal((Blackjack.OnTheHouse, true), (P(s, A).Chips, P(s, A).OnTheHouse));
        Assert.Equal((400, false), (P(s, B).Chips, P(s, B).OnTheHouse));
    }

    [Fact]
    public void The_most_chips_after_the_last_hand_take_the_points_and_the_next_game_starts_afresh()
    {
        var s = Started(4);
        s.Blackjack!.Stage = BlackjackStage.Settled;
        s.Blackjack.Hand = Blackjack.Hands;
        foreach (var (p, chips) in s.Blackjack.Players.Zip(new[] { 340, 90, 340, 200 })) p.Chips = chips;
        s = Next(s);
        Assert.Equal(BlackjackStage.Scores, s.Blackjack!.Stage);
        Assert.Equal([3, 0, 3, 2], s.Players.Select(p => p.Score)); // a shared first place, a second, and nothing for last
        Assert.Equal(3, ParlorProjector.Stage(s, T0).Blackjack!.Players[0].Points);

        s = Do(s, new StartRound(T0, ParlorGames.Blackjack.Id, Pace.Normal));
        Assert.All(s.Blackjack!.Players, p => Assert.Equal(Blackjack.StartWith, p.Chips));
    }

    [Fact]
    public void The_game_goes_on_without_someone_who_leaves()
    {
        var s = Bet(Bet(Started(3), A, 50), B, 50);
        s = Do(s, new RemoveParlorPlayer(T0, C)); // the only one still to bet
        Assert.NotEqual(BlackjackStage.Betting, s.Blackjack!.Stage);

        s = Play(Dealt(house: "KS 8H", a: "KH 9C", b: "TD 7D"), A, BlackjackMove.Stand);
        s = Do(s, new RemoveParlorPlayer(T0, B));
        Assert.Equal(BlackjackStage.Settled, s.Blackjack!.Stage);
        s = Do(s, new RemoveParlorPlayer(T0, A));
        Assert.True(s.BetweenRounds);
    }

    [Theory]
    [InlineData("blackjack"), InlineData("poker")]
    public void The_card_games_are_not_for_a_family_party(string game)
    {
        var s = ParlorEngine.NewEvening(1, ContentRating.Family);
        foreach (var seat in new[] { A, B }) s = Do(s, new AddParlorPlayer(T0, seat, seat == A ? "Ada" : "Ben", false, false));
        Assert.Contains("for grown-ups", Assert.Throws<GameRuleException>(() => Do(s, new StartRound(T0, game, Pace.Normal))).Message);
    }

    // ------------------------------------------------------------------ the one secret

    [Fact]
    public void Nothing_on_any_screen_depends_on_the_houses_second_card_until_it_is_turned()
    {
        var s = Dealt(house: "6S 5H", a: "KH 2C", b: "TD 7D");
        string Screens(ParlorState x) => GameJson.Serialize(ParlorProjector.Stage(x, T0)) + GameJson.Serialize(ParlorProjector.Player(x, A, T0)) + GameJson.Serialize(ParlorProjector.Player(x, B, T0));
        var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        other.Blackjack!.House[1] = "KD";
        Assert.Equal(Screens(s), Screens(other));
        Assert.Equal(["6S"], ParlorProjector.Stage(s, T0).Blackjack!.House);

        s = Play(Play(s, A, BlackjackMove.Stand), B, BlackjackMove.Stand);
        var view = ParlorProjector.Stage(s, T0).Blackjack!;
        Assert.Equal("5H", view.House[1]);
        Assert.Equal(Blackjack.Count(s.Blackjack!.House).Total, view.HouseTotal);
    }

    [Fact]
    public void Chips_are_only_ever_won_from_the_house_at_the_right_price()
    {
        // Whole games of random play: nobody goes below nothing, and every change is a bet, a double one, or three for two.
        for (var seed = 1; seed <= 60; seed++)
        {
            var rng = new SeededRandom(seed);
            var s = Started(4, seed: seed);
            for (var moves = 0; !s.BetweenRounds; moves++)
            {
                Assert.True(moves < 500);
                var r = s.Blackjack!;
                if (r.Stage == BlackjackStage.Settled)
                {
                    foreach (var p in r.Players.Where(p => p.Hands.Count > 0))
                        Assert.Equal(p.Hands.Sum(h => h.Result switch
                        {
                            BlackjackResult.Won => h.Bet, BlackjackResult.Push => 0, BlackjackResult.Blackjack => (3 * h.Bet + 1) / 2, _ => -h.Bet,
                        }), p.Change);
                    s = Next(s);
                    continue;
                }
                var seat = Seat(1 + rng.Next(4));
                var me = P(s, seat);
                if (r.Stage == BlackjackStage.Betting && me.Bet is null) s = Bet(s, seat, Blackjack.MinBet + rng.Next(me.Chips - Blackjack.MinBet + 1));
                else if (Blackjack.Moves(r, me) is { Count: > 0 } can) s = Play(s, seat, can[rng.Next(can.Count)]);
                Assert.All(s.Blackjack!.Players, p => Assert.True(p.Chips >= 0));
            }
        }
    }
}
