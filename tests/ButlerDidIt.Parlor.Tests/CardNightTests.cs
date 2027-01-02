using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>A whole night of Poker or Blackjack (#196): people who come and go, breaks, blinds that go up, and what it's all worth.</summary>
public class CardNightTests
{
    private static ParlorState Night(ParlorGame game, int people, int bots = 0, int minutes = 60, bool secondChance = true, long seed = 7, Pace pace = Pace.Normal) =>
        Do(Evening(people, seed, ContentRating.Mature), new StartRound(T0, game.Id, pace, new CardTable(null, Bots: bots, Night: true, Minutes: minutes, SecondChance: secondChance)));

    private static ParlorState PokerNightOf(int people, int bots = 0, bool secondChance = true, int minutes = 60) => Night(ParlorGames.Poker, people, bots, minutes, secondChance);

    /// <summary>A hand just dealt, with these chips before the blinds, and cards, from the small blind round to the dealer.</summary>
    private static ParlorState Rig(ParlorState s, string board, params (int Chips, string Cards)[] table)
    {
        s = Copy(s);
        var r = s.Poker!;
        r.Board = [.. board.Split(' ')];
        foreach (var (p, (chips, cards)) in Table(r).Zip(table))
            (p.Began, p.Chips, p.Cards) = (chips, chips - p.InPot, [.. cards.Split(' ')]);
        return s;
    }

    private static List<PokerPlayer> Table(PokerRound r)
    {
        var at = r.Players.FindIndex(p => p.SeatId == r.Button);
        return Enumerable.Range(1, r.Players.Count).Select(i => r.Players[(at + i) % r.Players.Count]).Where(p => p.Cards.Count > 0).ToList();
    }

    private static ParlorState Move(ParlorState s, PokerMove move, int to = 0, DateTimeOffset? at = null) => Do(s, new MakePokerMove(at ?? T0, s.Poker!.Up!.Value, s.Round, s.Poker.Turn, move, to));
    private static ParlorState AllIn(ParlorState s) => s.Poker!.Players.First(p => p.SeatId == s.Poker.Up) is var p && Poker.CanRaiseTo(s.Poker, p) is { } range ? Move(s, PokerMove.Raise, range.Most) : Move(s, s.Poker.Bet > p.Street ? PokerMove.Call : PokerMove.Check);
    private static ParlorState Next(ParlorState s, DateTimeOffset? at = null) => Do(s, new NextHand(at ?? T0, null, s.Round, ((ICardGame)s.Current!).Hand));

    /// <summary>Everybody folds to the big blind.</summary>
    private static ParlorState FoldOut(ParlorState s, DateTimeOffset? at = null)
    {
        while (s.Poker!.Stage == PokerStage.Betting) s = Move(s, PokerMove.Fold, at: at);
        return s;
    }

    private static int Score(ParlorState s, Guid seat) => s.FindPlayer(seat)!.Score;
    private static TableSeatView Chair(ParlorState s, Guid seat) => Phone(s, seat).Seat!;

    // ------------------------------------------------------------------ poker: the blinds

    [Fact]
    public void Everybody_begins_with_a_hundred_big_blinds_and_the_blinds_go_up_with_the_clock()
    {
        var s = PokerNightOf(3);
        Assert.All(s.Poker!.Players, p => Assert.Equal(PokerNight.StartWith, p.Chips + p.InPot));
        Assert.Equal((10, 20), (s.Poker.SmallBlind, s.Poker.BigBlind));
        Assert.Equal(T0.AddMinutes(6), s.Poker.Night!.LevelEnds);

        // Ten hands in five minutes: still the same. It isn't about the number of hands.
        for (var i = 0; i < 10; i++) s = Next(FoldOut(s, T0.AddMinutes(5)), T0.AddMinutes(5));
        Assert.Equal((11, 10), (s.Poker!.Hand, s.Poker.SmallBlind));

        // Time's up during a hand: nothing changes until the next one.
        s = FoldOut(s, T0.AddMinutes(7));
        Assert.Equal(10, s.Poker!.SmallBlind);
        s = Next(s, T0.AddMinutes(7));
        Assert.Equal((2, 15, 30), (s.Poker!.Night!.Level, s.Poker.SmallBlind, s.Poker.BigBlind));
        Assert.Equal(T0.AddMinutes(13), s.Poker.Night.LevelEnds);

        // However long a hand takes, it's one level at a time.
        s = Next(FoldOut(s, T0.AddHours(1)), T0.AddHours(1));
        Assert.Equal((3, 25), (s.Poker!.Night!.Level, s.Poker.SmallBlind));
    }

    [Theory]
    [InlineData(30, 3)]
    [InlineData(120, 12)]
    public void How_long_it_takes_decides_how_long_a_level_is(int minutes, int level) => Assert.Equal(T0.AddMinutes(level), PokerNightOf(2, minutes: minutes).Poker!.Night!.LevelEnds);

    [Fact]
    public void The_blinds_keep_going_up_by_less_than_double_or_so_and_never_run_out()
    {
        var blinds = Enumerable.Range(1, 30).Select(PokerNight.SmallBlind).ToList();
        Assert.All(blinds.Zip(blinds.Skip(1)), x => Assert.InRange(x.Second / (double)x.First, 1, 2));
        Assert.Equal(blinds.Order(), blinds);
        // By the tenth level twelve players' chips are about thirty big blinds together, so somebody is always nearly out.
        Assert.InRange(12 * PokerNight.StartWith / (2 * PokerNight.SmallBlind(10)), 10, 40);
    }

    [Fact]
    public void Only_blackjack_and_poker_have_nights_and_only_as_long_as_offered()
    {
        Assert.Throws<GameRuleException>(() => Night(ParlorGames.Cheat, 3));
        Assert.Throws<GameRuleException>(() => PokerNightOf(3, minutes: 45));
    }

    // ------------------------------------------------------------------ poker: out, and back again

    /// <summary>Three at the table. The dealer wins it all from the small blind, who had less, while the big blind folds.</summary>
    private static (ParlorState S, Guid Winner, Guid Out, Guid Other) Knockout(bool secondChance = true)
    {
        var s = Rig(PokerNightOf(3, secondChance: secondChance), "2S 7H 9C JD 3C", (500, "KS KH"), (3_000, "4S 5H"), (2_500, "AS AH"));
        var table = Table(s.Poker!);
        s = Move(AllIn(AllIn(s)), PokerMove.Fold); // dealer first, then the small blind, then the big one
        Assert.Equal(PokerStage.HandOver, s.Poker!.Stage);
        return (s, table[2].SeatId, table[0].SeatId, table[1].SeatId);
    }

    [Fact]
    public void Knocking_somebody_out_is_worth_a_point_there_and_then()
    {
        var (s, winner, gone, other) = Knockout();
        Assert.Equal((1, 0, 0), (Score(s, winner), Score(s, gone), Score(s, other)));
        var tv = ParlorProjector.Stage(s, T0).Poker!;
        var knockout = Assert.Single(tv.Night!.Knockouts);
        Assert.Equal((s.FindPlayer(gone)!.Name, s.FindPlayer(winner)!.Name), (knockout.Name, Assert.Single(knockout.By)));
        Assert.Equal(3, tv.Players.Single(p => p.SeatId == gone).Place);
        Assert.Empty(ParlorProjector.Stage(Next(s), T0).Poker!.Night!.Knockouts); // that was the last hand
    }

    [Fact]
    public void Whoever_is_out_early_can_come_back_once_with_what_everybody_began_with()
    {
        var (s, _, gone, _) = Knockout();
        Assert.Equal((PokerNight.StartWith, (int?)null, false), (Chair(s, gone).AgainWith, Chair(s, gone).Place, Chair(s, gone).CanStepAway));
        s = Do(s, new SitDown(T0, gone, s.Round));
        Assert.True(Chair(s, gone).Coming);
        Assert.Contains(s.FindPlayer(gone)!.Name, ParlorProjector.Stage(s, T0).Poker!.Night!.Arriving);
        Assert.Same(s, Do(s, new SitDown(T0, gone, s.Round))); // a second tap

        s = Next(s);
        var back = Poker.Find(s.Poker!, gone)!;
        Assert.Equal((PokerNight.StartWith, (int?)null, 2), (back.Chips + back.InPot, back.OutIn, back.Cards.Count));
        // That was it. Out again is out.
        back.OutIn = s.Poker!.Hand;
        Assert.False(Poker.CanComeBack(s.Poker, back));
    }

    [Fact]
    public void Nobody_comes_back_after_the_first_levels_or_when_the_host_said_so()
    {
        var (s, _, gone, _) = Knockout(secondChance: false);
        Assert.Equal(((int?)null, (int?)3), (Chair(s, gone).AgainWith, Chair(s, gone).Place));
        Assert.Throws<GameRuleException>(() => Do(s, new SitDown(T0, gone, s.Round)));

        (s, _, gone, _) = Knockout();
        s.Poker!.Night!.Level = PokerNight.OpenUntil;
        Assert.NotNull(Chair(s, gone).AgainWith);
        s.Poker.Night.Level++;
        Assert.Null(Chair(s, gone).AgainWith);
        Assert.Throws<GameRuleException>(() => Do(s, new SitDown(T0, gone, s.Round)));
    }

    [Fact]
    public void With_everybody_else_out_it_waits_a_moment_for_them_to_come_back()
    {
        var s = Rig(PokerNightOf(2), "2S 7H 9C JD 3C", (2_000, "KS KH"), (2_000, "AS AH"));
        var (loser, winner) = (Table(s.Poker!)[0].SeatId, Table(s.Poker!)[1].SeatId);
        s = AllIn(AllIn(s));
        Assert.True(ParlorProjector.Stage(s, T0).Poker!.Night!.Waiting);
        Assert.Equal(T0 + PokerNight.TimeToComeBack, s.Poker!.Deadline);
        // Whoever has just won it all can't hurry past them.
        Assert.False(Phone(s, winner).Cards!.CanGoOn);
        Assert.Same(s, Do(s, new NextHand(T0, winner, s.Round, s.Poker.Hand)));

        var back = Do(s, new SitDown(T0, loser, s.Round));
        Assert.Equal(T0 + PokerNight.TimeForTheOthers, back.Poker!.Deadline);
        back = TimeUp(back);
        Assert.Equal((PokerStage.Betting, 2), (back.Poker!.Stage, back.Poker.Hand));

        // And if they don't, that's the night.
        s = TimeUp(s);
        Assert.Equal(PokerStage.Scores, s.Poker!.Stage);
        Assert.Equal((10 + 1, 0), (Score(s, winner), Score(s, loser))); // with two, second place is no achievement
    }

    [Fact]
    public void Somebody_who_comes_late_sits_down_with_the_next_hand()
    {
        var s = Do(PokerNightOf(2), new AddParlorPlayer(T0, Seat(9), "Zoe", IsHost: false, IsLocal: false));
        Assert.True(Chair(s, Seat(9)).CanSitDown);
        Assert.Null(Phone(s, Seat(9)).Cards);
        s = Do(s, new SitDown(T0, Seat(9), s.Round));
        Assert.Equal(["Zoe"], ParlorProjector.Stage(s, T0).Poker!.Night!.Arriving);
        Assert.Equal(2, s.Poker!.Players.Count);
        s = Next(FoldOut(s));
        Assert.Equal((3, 3), (s.Poker!.Players.Count, s.Poker.Seats.Count));
        Assert.Equal(2, Phone(s, Seat(9)).Cards!.Cards.Count);

        // With the doors closed, they're too late.
        s = Do(s, new AddParlorPlayer(T0, Seat(10), "Max", IsHost: false, IsLocal: false));
        s.Poker!.Night!.Level = PokerNight.OpenUntil + 1;
        Assert.False(Chair(s, Seat(10)).CanSitDown);
        Assert.Throws<GameRuleException>(() => Do(s, new SitDown(T0, Seat(10), s.Round)));
    }

    [Fact]
    public void Somebody_the_host_began_without_can_still_sit_down()
    {
        var s = Do(Evening(3, rating: ContentRating.Mature), new StartRound(T0, ParlorGames.Poker.Id, Pace.Normal, new(null, Night: true), Without: [Seat(3)]));
        Assert.Null(s.FindPlaying(Seat(3)));
        s = Next(FoldOut(Do(s, new SitDown(T0, Seat(3), s.Round))));
        Assert.NotNull(s.FindPlaying(Seat(3))); // or they'd win nothing
        Assert.Equal(3, s.Poker!.Players.Count);
    }

    // ------------------------------------------------------------------ stepping away

    [Fact]
    public void Nobody_waits_for_somebody_who_has_stepped_away_and_their_chips_stay()
    {
        var s = PokerNightOf(3);
        var up = s.Poker!.Up!.Value;
        s = Do(s, new StepAway(T0, up, s.Round));
        Assert.True(Poker.Find(s.Poker!, up)!.Folded); // it was their turn
        Assert.NotEqual(up, s.Poker!.Up);
        Assert.Equal((true, false), (Chair(s, up).CanSitDown, Chair(s, up).CanStepAway));
        Assert.True(ParlorProjector.Stage(s, T0).Poker!.Players.Single(p => p.SeatId == up).Resting);

        // They still pay their blinds, and the others never see them think.
        for (var hand = 0; hand < 3; hand++)
        {
            while (s.Poker!.Stage == PokerStage.Betting)
            {
                Assert.NotEqual(up, s.Poker.Up);
                s = Move(s, PokerMove.Fold);
            }
            s = Next(s);
        }
        Assert.InRange(Poker.Find(s.Poker!, up)!.Chips, PokerNight.StartWith - 60, PokerNight.StartWith + 60);

        s = Do(s, new SitDown(T0, up, s.Round));
        Assert.False(Poker.Find(s.Poker!, up)!.Resting);
        Assert.False(Chair(s, up).Coming); // they never lost their chair
    }

    [Fact]
    public void With_everybody_away_the_table_waits_and_whoever_is_back_first_goes_on()
    {
        var s = PokerNightOf(2, bots: 1);
        s = Do(Do(s, new StepAway(T0, Seat(1), s.Round)), new StepAway(T0, Seat(2), s.Round));
        while (s.Poker!.Stage == PokerStage.Betting) s = TimeUp(s); // the bot, if it's up
        var hand = s.Poker.Hand;
        s = Do(s, new ParlorTick(T0.AddMinutes(1)));
        Assert.Equal((new TableBreakView(On: true, Nobody: true), (DateTimeOffset?)null, hand), (ParlorProjector.Stage(s, T0).Break, s.Poker!.Deadline, s.Poker.Hand));
        Assert.Null(ParlorEngine.NextDueAt(s));

        s = Do(s, new SitDown(T0.AddMinutes(31), Seat(2), s.Round));
        Assert.Equal((PokerStage.Betting, hand + 1, 1), (s.Poker!.Stage, s.Poker.Hand, s.Poker.Night!.Level)); // half an hour later, and still the first level
        Assert.Null(s.Poker.Break);
    }

    [Fact]
    public void Going_on_without_somebody_only_makes_them_step_away()
    {
        foreach (var game in new[] { ParlorGames.Poker, ParlorGames.Blackjack })
        {
            var s = Night(game, 3);
            s = Do(s, new SitOut(T0, Seat(2)));
            Assert.NotNull(s.FindPlaying(Seat(2)));
            Assert.Contains(s.Current!.Seats, x => x.SeatId == Seat(2));
            Assert.True(Chair(s, Seat(2)).CanSitDown);
            Assert.Same(s, Do(s, new SitOut(T0, Seat(2))));
        }
    }

    [Fact]
    public void Somebody_who_leaves_the_party_is_gone()
    {
        var s = Do(PokerNightOf(3), new RemoveParlorPlayer(T0, Seat(2)));
        s = Next(FoldOut(s));
        Assert.Equal(2, s.Poker!.Players.Count);
        s = Do(Night(ParlorGames.Blackjack, 2), new RemoveParlorPlayer(T0, Seat(2)));
        Assert.Single(s.Blackjack!.Players);
        // And when that was the last one, it's over: bots don't play for nobody.
        s = Do(Night(ParlorGames.Blackjack, 1, bots: 2), new RemoveParlorPlayer(T0, Seat(1)));
        Assert.True(s.Blackjack!.IsOver);
    }

    // ------------------------------------------------------------------ breaks

    [Fact]
    public void A_break_comes_after_the_hand_and_stops_every_clock()
    {
        var s = PokerNightOf(3);
        s = Do(s, new CallBreak(T0, s.Round, On: true));
        Assert.Equal(new TableBreakView(On: false, Nobody: false), ParlorProjector.Stage(s, T0).Break);
        Assert.NotNull(s.Poker!.Deadline); // the hand is played first

        s = FoldOut(s, T0.AddMinutes(1));
        var tv = ParlorProjector.Stage(s, T0);
        Assert.Equal((new TableBreakView(On: true, Nobody: false), (DateTimeOffset?)null, (DateTimeOffset?)null), (tv.Break, tv.Poker!.Deadline, tv.Poker.Night!.LevelEnds));
        Assert.False(Phone(s, Seat(1)).Cards!.CanGoOn);
        Assert.Same(s, Do(s, new NextHand(T0.AddMinutes(2), Seat(1), s.Round, s.Poker!.Hand)));

        // Twenty minutes of it don't count for the blinds.
        s = Do(s, new CallBreak(T0.AddMinutes(21), s.Round, On: false));
        Assert.Equal((2, PokerStage.Betting, 1, T0.AddMinutes(26)), (s.Poker!.Hand, s.Poker.Stage, s.Poker.Night!.Level, s.Poker.Night.LevelEnds));
        Assert.Null(ParlorProjector.Stage(s, T0).Break);
    }

    [Fact]
    public void The_host_can_change_their_mind_about_a_break_or_end_it_with_the_next_hand()
    {
        var s = Started(ParlorGames.CrazyEights, 2, hands: 3); // any card game can have one
        s = Do(Do(s, new CallBreak(T0, s.Round, On: true)), new CallBreak(T0, s.Round, On: false));
        Assert.Null(((ICardGame)s.Current!).Break);
        Assert.Same(s, Do(s, new CallBreak(T0, s.Round, On: false)));

        s = Do(s, new CallBreak(T0, s.Round, On: true));
        while (!((ICardGame)s.Current!).HandIsOver) s = PlayOn(s);
        Assert.Null(ParlorEngine.NextDueAt(s));
        s = Next(s);
        Assert.Equal((2, (TableBreak?)null), (s.Eights!.Hand, s.Eights.Break));
    }

    [Fact]
    public void There_is_no_break_before_the_scores()
    {
        var s = Started(ParlorGames.CrazyEights, 2, hands: 1);
        Assert.Same(s, Do(s, new CallBreak(T0, s.Round, On: true)));

        // Called for first, and then it turns out to be the last hand.
        s = Started(ParlorGames.CrazyEights, 2, hands: 3);
        s = Do(Do(s, new CallBreak(T0, s.Round, On: true)), new LastHand(T0, s.Round));
        while (!((ICardGame)s.Current!).HandIsOver) s = PlayOn(s);
        Assert.Null(s.Eights!.Break);
        Assert.NotNull(s.Eights.Deadline);
    }

    [Fact]
    public void Ending_it_during_a_break_goes_straight_to_the_scores()
    {
        var s = Do(PokerNightOf(3), new CallBreak(T0, 1, On: true));
        s = FoldOut(s);
        s = Do(s, new LastHand(T0, s.Round));
        Assert.Equal((PokerStage.Scores, true), (s.Poker!.Stage, s.BetweenRounds));
    }

    // ------------------------------------------------------------------ what a poker night is worth

    [Fact]
    public void The_last_three_get_ten_six_and_three_and_a_point_for_everybody_they_knocked_out()
    {
        var s = Rig(PokerNightOf(4, secondChance: false), "2S 7H 9C JD 3C", (1_000, "KS KH"), (1_500, "QS QH"), (2_000, "TS TH"), (3_500, "AS AH"));
        var table = Table(s.Poker!).Select(p => p.SeatId).ToList();
        while (s.Poker!.Stage == PokerStage.Betting) s = AllIn(s);
        // All out in the same hand: whoever had more when they went comes first.
        s = TimeUp(s);
        Assert.Equal(PokerStage.Scores, s.Poker!.Stage);
        Assert.Equal([0, 3, 6, 10 + 3], table.Select(x => Score(s, x)));
        Assert.Equal([0, 3, 6, 13], table.Select(x => s.Poker.Points.GetValueOrDefault(x)));
        Assert.Equal([4, 3, 2, 1], table.Select(x => Poker.Ranking(s.Poker).Select(p => p.SeatId).ToList().IndexOf(x) + 1));

        var moment = Assert.Single(Assert.Single(s.Notes).Moments).Text;
        Assert.Equal($"{s.FindPlayer(table[3])!.Name} won the poker night, with every chip on the table. Next came {s.FindPlayer(table[2])!.Name} and {s.FindPlayer(table[1])!.Name}.", moment);
        Assert.Equal((1, 3), (s.Notes[0].Feats[table[3]][Feats.NightsWon.Id], s.Notes[0].Feats[table[3]][Feats.Knockouts.Id]));
    }

    [Fact]
    public void Stopped_early_the_chips_decide_and_nobody_is_the_champion()
    {
        var s = PokerNightOf(3);
        s = TimeUp(FoldOut(Do(s, new LastHand(T0, s.Round))));
        Assert.Equal([0, 6, 10], s.Players.Select(p => p.Score).Order());
        Assert.DoesNotContain(s.Notes[0].Feats.Values, x => x.ContainsKey(Feats.NightsWon.Id));
        Assert.Contains("with the most chips when it ended", s.Notes[0].Moments[0].Text);
    }

    [Fact]
    public void A_pot_that_is_split_splits_the_knockout_too()
    {
        var s = Rig(PokerNightOf(3), "2S 7H 9C JD 3C", (500, "KS KH"), (2_500, "AC AD"), (3_000, "AS AH"));
        var table = Table(s.Poker!).Select(p => p.SeatId).ToList();
        while (s.Poker!.Stage == PokerStage.Betting) s = AllIn(s);
        Assert.Equal([0, 1, 1], table.Select(x => Score(s, x)));
    }

    /// <summary>It has to end, and the chips have to add up, whoever plays it and however badly.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_poker_night_played_by_the_clock_ends_with_one_winner(long seed)
    {
        var rng = new Random((int)seed);
        var s = Night(ParlorGames.Poker, 6, seed: seed);
        var (now, stacks) = (T0, 6);
        while (!s.Poker!.IsOver)
        {
            now += TimeSpan.FromSeconds(6);
            if (s.Poker.Stage == PokerStage.HandOver)
            {
                Assert.Equal(stacks * PokerNight.StartWith, s.Poker.Players.Sum(p => p.Chips));
                foreach (var p in s.Poker.Players.Where(p => Poker.CanComeBack(s.Poker, p) && rng.Next(2) == 0).ToList())
                {
                    s = Do(s, new SitDown(now, p.SeatId, s.Round));
                    stacks++;
                }
                s = Next(s, now);
                continue;
            }
            var me = Poker.Find(s.Poker, s.Poker.Up!.Value)!;
            s = rng.Next(10) switch
            {
                0 when Poker.CanRaiseTo(s.Poker, me) is { } all => Move(s, PokerMove.Raise, all.Most, now),
                < 4 when Poker.CanRaiseTo(s.Poker, me) is { } some => Move(s, PokerMove.Raise, some.Least, now),
                _ when s.Poker.Bet == me.Street => Move(s, PokerMove.Check, at: now),
                < 7 => Move(s, PokerMove.Call, at: now),
                _ => Move(s, PokerMove.Fold, at: now),
            };
        }
        var champion = Assert.Single(s.Poker.Players, p => p.Chips > 0);
        Assert.Equal(stacks * PokerNight.StartWith, champion.Chips);
        Assert.Equal(champion.SeatId, Assert.Single(s.Notes).Winners[0].SeatId);
        Assert.InRange(now - T0, TimeSpan.FromMinutes(1), TimeSpan.FromHours(2));
        // Everybody was knocked out by somebody, some of them twice, and now and then by two people at once.
        Assert.True(s.Poker.Points.Values.Sum() - PokerNight.ByPlace.Sum() >= stacks - 1);
    }

    [Fact]
    public void A_poker_night_ends_when_only_bots_are_left()
    {
        var s = Rig(PokerNightOf(1, bots: 2, secondChance: false), "2S 7H 9C JD 3C", (2_000, "4S 5H"), (2_000, "4D 5D"), (2_000, "4C 5C"));
        var me = Poker.Find(s.Poker!, Seat(1))!;
        (me.Chips, me.Folded) = (0, true);
        while (s.Poker!.Stage == PokerStage.Betting) s = TimeUp(s);
        s = TimeUp(s);
        Assert.True(s.Poker!.IsOver);
    }

    // ------------------------------------------------------------------ blackjack

    /// <summary>A hand in which these people win or lose this much. The cards are dealt, and then they're made to say so.</summary>
    private static ParlorState Hand(ParlorState s, params int[] changes)
    {
        foreach (var p in s.Blackjack!.Players.Where(p => !p.Resting && !Bots.IsBot(s.Blackjack, p.SeatId)).ToList())
            s = Do(s, new PlaceBet(T0, p.SeatId, s.Round, s.Blackjack!.Hand, 10));
        if (s.Blackjack!.Stage == BlackjackStage.Settled) return s; // the house had blackjack
        s = Copy(s);
        s.Blackjack!.House = ["TS", "8S"];
        foreach (var (p, change) in s.Blackjack.Players.Where(p => p.Hands.Count > 0).Zip(changes))
            p.Hands = [new() { Bet = Math.Abs(change), Cards = change > 0 ? ["TH", "9H"] : change < 0 ? ["TH", "7H"] : ["TH", "8H"], Done = true }];
        return Do(s, new ParlorTick(s.Blackjack.Deadline!.Value.AddSeconds(10)));
    }

    private static ParlorState BlackjackNightOf(int people, int bots = 0) => Night(ParlorGames.Blackjack, people, bots);

    /// <summary>So many hands, with the last one still on the table.</summary>
    private static ParlorState Hands(ParlorState s, int count, params int[] changes)
    {
        for (var i = 1; i <= count; i++) s = i == count ? Hand(s, changes) : Next(Hand(s, changes));
        return s;
    }

    [Fact]
    public void Every_ten_hands_whoever_won_the_most_gets_points_and_it_starts_again()
    {
        var s = BlackjackNightOf(4);
        // (A hand where the house had blackjack counts as well, and everybody lost the same.)
        s = Hands(s, 9, 30, 20, 10, -10);
        Assert.Equal(1, ParlorProjector.Stage(s, T0).Blackjack!.Night!.ToGo);
        Assert.All(s.Players, p => Assert.Equal(0, p.Score));
        foreach (var (p, so) in s.Blackjack!.Players.Zip([100, 60, 30, -50])) p.SoFar = so;
        s = Hands(Next(s), 1, 10, 10, 10, 10);

        Assert.Equal([3, 2, 1, 0], s.Players.Select(p => p.Score));
        var night = ParlorProjector.Stage(s, T0).Blackjack!.Night!;
        Assert.Equal((true, 10), (night.JustScored, night.ToGo));
        Assert.Equal([(3, "Player 1"), (2, "Player 2"), (1, "Player 3"), (0, "Player 4")], night.Last.Select(x => (x.Points, x.Name)));
        Assert.All(s.Blackjack!.Players, p => Assert.Equal(0, p.SoFar));
        Assert.True(s.Blackjack.Deadline - T0 > Blackjack.TimeToLook(Pace.Normal)); // there's more to look at

        s = Next(s);
        Assert.False(ParlorProjector.Stage(s, T0).Blackjack!.Night!.JustScored);
        Assert.False(s.Blackjack!.IsOver); // and on it goes
    }

    [Fact]
    public void Nobody_gets_points_for_losing_least()
    {
        var s = Hands(BlackjackNightOf(2), 9, 0, 0);
        foreach (var p in s.Blackjack!.Players) p.SoFar = -50;
        s = Hands(Next(s), 1, 10, -10);
        Assert.Equal(1, s.Blackjack!.Night!.Scored);
        Assert.All(s.Players, p => Assert.Equal(0, p.Score));
    }

    [Fact]
    public void Stopping_in_between_counts_when_there_were_enough_hands()
    {
        foreach (var (hands, counts) in new[] { (4, true), (5, true), (14, false), (15, true) })
        {
            var s = Hands(BlackjackNightOf(2), hands, 10, -10);
            s.Blackjack!.Players[0].SoFar = 10;
            var before = s.Players[0].Score;
            s = Next(Do(s, new LastHand(T0, s.Round)));
            Assert.True(s.Blackjack!.IsOver);
            Assert.Equal(counts ? 3 : 0, s.Players[0].Score - before); // the first time anything counts: it's all there has been
        }
    }

    [Fact]
    public void At_a_blackjack_night_people_come_and_go()
    {
        var s = Do(BlackjackNightOf(2), new AddParlorPlayer(T0, Seat(9), "Zoe", IsHost: false, IsLocal: false));
        Assert.True(Chair(s, Seat(9)).CanSitDown);
        s = Do(s, new SitDown(T0, Seat(9), s.Round));
        Assert.Equal(Blackjack.StartWith, Blackjack.Find(s.Blackjack!, Seat(9))!.Chips);
        Assert.True(Phone(s, Seat(9)).Turn!.CanBet); // nobody has cards yet, so they're just in time

        // Gone before their bet was played for: it comes back. And nobody waits for them.
        s = Do(s, new PlaceBet(T0, Seat(9), s.Round, 1, 50));
        s = Do(s, new StepAway(T0, Seat(9), s.Round));
        Assert.Equal((Blackjack.StartWith, (int?)null), (Blackjack.Find(s.Blackjack!, Seat(9))!.Chips, Blackjack.Find(s.Blackjack!, Seat(9))!.Bet));
        Assert.False(Phone(s, Seat(9)).Turn!.CanBet);
        s = Do(Do(s, new PlaceBet(T0, Seat(1), s.Round, 1, 10)), new PlaceBet(T0, Seat(2), s.Round, 1, 10));
        Assert.NotEqual(BlackjackStage.Betting, s.Blackjack!.Stage);
        Assert.Empty(Blackjack.Find(s.Blackjack, Seat(9))!.Hands);

        s = Do(s, new SitDown(T0, Seat(9), s.Round));
        Assert.False(Blackjack.Find(s.Blackjack!, Seat(9))!.Resting);
    }

    [Fact]
    public void Somebody_who_steps_away_in_the_middle_of_a_hand_stands()
    {
        var s = BlackjackNightOf(2);
        s = Do(Do(s, new PlaceBet(T0, Seat(1), s.Round, 1, 10)), new PlaceBet(T0, Seat(2), s.Round, 1, 10));
        s = Copy(s);
        (s.Blackjack!.Stage, s.Blackjack.House) = (BlackjackStage.Playing, ["TS", "8S"]);
        foreach (var p in s.Blackjack.Players) p.Hands = [new() { Bet = 10, Cards = ["TH", "9H"] }];
        s = Do(s, new StepAway(T0, Seat(1), s.Round));
        Assert.Equal((BlackjackStage.Playing, 2), (s.Blackjack!.Stage, s.Blackjack.Players[0].Hands[0].Cards.Count));
        s = Do(s, new StepAway(T0, Seat(2), s.Round));
        Assert.Equal(BlackjackStage.Settled, s.Blackjack!.Stage);
        Assert.All(s.Blackjack.Players, p => Assert.Equal(10, p.Change));

        // Both away: it waits.
        s = TimeUp(s);
        Assert.Equal(new TableBreakView(true, true), ParlorProjector.Stage(s, T0).Break);
        s = Do(s, new SitDown(T0, Seat(1), s.Round));
        Assert.Equal((BlackjackStage.Betting, 2), (s.Blackjack!.Stage, s.Blackjack.Hand));
    }

    [Fact]
    public void Somebody_who_lets_two_bets_go_by_has_stepped_away()
    {
        var s = BlackjackNightOf(2);
        ParlorState Round(ParlorState x)
        {
            x = TimeUp(Do(x, new PlaceBet(T0, Seat(1), x.Round, x.Blackjack!.Hand, 10)));
            while (x.Blackjack!.Stage == BlackjackStage.Playing) x = TimeUp(x);
            return x;
        }
        s = Round(s);
        Assert.False(s.Blackjack!.Players[1].Resting);
        s = Next(s);
        s = Round(s);
        Assert.True(s.Blackjack!.Players[1].Resting);
        // From now on the cards come as soon as the other one has bet.
        s = Next(s);
        s = Do(s, new PlaceBet(T0, Seat(1), s.Round, s.Blackjack!.Hand, 10));
        Assert.NotEqual(BlackjackStage.Betting, s.Blackjack!.Stage);
        // In an ordinary game nobody is taken for gone.
        var usual = Started(ParlorGames.Blackjack, 2, hands: 5);
        for (var i = 0; i < 3; i++) usual = Next(Round(usual));
        Assert.False(usual.Blackjack!.Players[1].Resting);
    }

    [Fact]
    public void Nobody_bets_so_everybody_has_stepped_away()
    {
        var s = BlackjackNightOf(2, bots: 1);
        s = TimeUp(s);
        Assert.Equal(BlackjackStage.Betting, s.Blackjack!.Stage);
        s = TimeUp(s);
        Assert.Equal(new TableBreakView(true, true), ParlorProjector.Stage(s, T0).Break);
        Assert.Null(ParlorEngine.NextDueAt(s)); // the bots don't play on without them
    }

    [Fact]
    public void A_bot_gives_up_its_chair()
    {
        var s = Do(Night(ParlorGames.Blackjack, 1, bots: 11), new AddParlorPlayer(T0, Seat(9), "Zoe", IsHost: false, IsLocal: false));
        Assert.Equal(12, s.Blackjack!.Players.Count);
        s = Do(s, new SitDown(T0, Seat(9), s.Round));
        Assert.Equal((12, 10), (s.Blackjack!.Players.Count, s.Blackjack.Seats.Count(x => x.IsBot)));
    }

    [Fact]
    public void At_any_other_game_there_is_no_sitting_down_later()
    {
        var s = Do(Started(ParlorGames.Blackjack, 2, hands: 5), new AddParlorPlayer(T0, Seat(9), "Zoe", IsHost: false, IsLocal: false));
        Assert.Null(Phone(s, Seat(9)).Seat);
        Assert.Same(s, Do(s, new SitDown(T0, Seat(9), s.Round)));
        Assert.Same(s, Do(s, new StepAway(T0, Seat(1), s.Round)));
    }

    // ------------------------------------------------------------------ everything else

    [Fact]
    public void A_night_has_its_own_explanation()
    {
        foreach (var game in new[] { ParlorGames.Blackjack, ParlorGames.Poker })
        {
            var s = Do(Evening(3, rating: ContentRating.Mature), new StartRound(T0, game.Id, Pace.Normal, new(null, Night: true), Explain: true));
            var rules = ParlorProjector.Stage(s, T0).Rules!;
            Assert.Equal(HowItGoes.For(game, 3, night: true)!.Aim, rules.Aim);
            Assert.NotEqual(HowItGoes.For(game, 3)!.Aim, rules.Aim);
            foreach (var p in s.Players.ToList()) s = Do(s, new HaveReadRules(T0, p.SeatId, 1));
            Assert.True(((ICardGame)s.Current!).IsNight);
            Assert.Equal([$"{game.Id}/night"], s.Explained);
        }
    }

    [Fact]
    public void A_game_from_before_there_were_nights_goes_on()
    {
        var s = Started(ParlorGames.Poker, 3, hands: 5);
        var json = Json(s).Replace(",\"night\":null", "").Replace(",\"break\":null", "").Replace(",\"knockouts\":[]", "").Replace(",\"resting\":false", "");
        var old = ButlerDidIt.Game.GameJson.Deserialize<ParlorState>(json);
        Assert.Equal((false, 5), (((ICardGame)old.Current!).IsNight, old.Poker!.Hands));
        old = Next(FoldOut(old));
        Assert.Equal(2, old.Poker!.Hand);
    }

    /// <summary>What the TV and the others' phones get doesn't change with anybody's cards, nor with who the room thinks it's waiting for.</summary>
    [Fact]
    public void A_night_keeps_everybodys_cards_as_secret_as_an_ordinary_game()
    {
        var s = PokerNightOf(3);
        var other = Copy(s);
        var mine = Poker.Find(other.Poker!, Seat(1))!;
        mine.Cards = [.. Engine.Cards.Pack.Except(other.Poker!.Board).Except(other.Poker.Players.SelectMany(p => p.Cards)).Take(2)];
        Assert.Equal(Json(ParlorProjector.Stage(s, T0)), Json(ParlorProjector.Stage(other, T0)));
        Assert.Equal(Json(Phone(s, Seat(2))), Json(Phone(other, Seat(2))));
        Assert.NotEqual(Json(Phone(s, Seat(1))), Json(Phone(other, Seat(1))));
    }
}
