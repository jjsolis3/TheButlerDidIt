using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Bots in the card games (#181): they play without anybody, they get nothing for it, and they know no more than a person would.</summary>
public class BotTests
{
    public static IEnumerable<object[]> GamesAndPaces => from g in ParlorGames.All where g.HasBots from p in Enum.GetValues<Pace>() select (object[])[g.Id, p];
    public static readonly TheoryData<string> Games = new(ParlorGames.All.Where(g => g.HasBots).Select(g => g.Id));
    private static ParlorGame Game(string id) => ParlorGames.Find(id)!;

    [Theory]
    [MemberData(nameof(GamesAndPaces))]
    public void One_person_can_play_a_whole_game_with_them(string id, Pace pace)
    {
        var s = Started(Game(id), 1, bots: 3, hands: 4, pace: pace);
        Assert.Equal((4, 3), (s.Current!.Seats.Count, s.Current.Seats.Count(x => x.IsBot)));
        for (var i = 0; !s.BetweenRounds; i++)
        {
            Assert.True(i < 5_000, "it never ends");
            // Poker has no helper of its own here: the clock checks or folds, and without one they do it themselves.
            s = s.Poker is { Stage: PokerStage.Betting } r && r.Up == Seat(1)
                ? Do(s, new MakePokerMove(T0, Seat(1), 1, r.Turn, CardHints.Poker(r, Poker.Find(r, Seat(1))!).Move, CardHints.Poker(r, Poker.Find(r, Seat(1))!).To))
                : PlayOn(s);
            _ = (ParlorProjector.Stage(s, T0), Phone(s, Seat(1)));
        }
        Assert.Single(s.Players);
        Assert.InRange(s.Players[0].Score, 0, 3);
        Assert.Single(s.Notes);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void A_bot_has_a_clock_of_its_own_that_nobody_is_shown(string id)
    {
        var s = Started(Game(id), 1, bots: 5, hands: 3, pace: Pace.NoClock);
        var turns = 0;
        for (var i = 0; i < 400 && !s.BetweenRounds; i++)
        {
            var up = s.Poker?.Up ?? s.Eights?.Up ?? (s.Cheat is { Stage: CheatStage.Playing } c ? c.Up : null);
            if (up is not null && up != Seat(1))
            {
                turns++;
                Assert.NotNull(ParlorEngine.NextDueAt(s));
                var stage = ParlorProjector.Stage(s, T0);
                Assert.Null(stage.Poker?.Deadline ?? stage.Eights?.Deadline ?? stage.Cheat?.Deadline);
                var next = TimeUp(s);
                Assert.NotSame(s, next);
                s = next;
            }
            else if (up is not null && s.Poker is { } r)
            {
                Assert.Null(ParlorEngine.NextDueAt(s)); // a person can take all day
                s = Do(s, new MakePokerMove(T0, Seat(1), 1, r.Turn, Poker.ToCall(r, Poker.Find(r, Seat(1))!) > 0 ? PokerMove.Call : PokerMove.Check));
            }
            else s = PlayOn(s);
        }
        Assert.True(turns > 5 || s.Blackjack is not null); // in Blackjack nobody ever waits for one
    }

    [Fact]
    public void In_blackjack_they_bet_and_play_when_everybody_else_has()
    {
        var s = Started(ParlorGames.Blackjack, 2, bots: 4);
        Assert.Equal([false, false, true, true, true, true], ParlorProjector.Stage(s, T0).Blackjack!.Players.Select(p => p.Done));
        s = Do(s, new PlaceBet(T0, Seat(1), 1, 1, 50));
        Assert.All(s.Blackjack!.Players.Skip(1), p => Assert.Null(p.Bet));
        s = Do(s, new PlaceBet(T0, Seat(2), 1, 1, 50));
        Assert.All(s.Blackjack!.Players.Skip(2), p => Assert.Equal(20, p.Hands[0].Bet / (p.Hands[0].Bet == 40 ? 2 : 1))); // doubled, perhaps
        Assert.All(s.Blackjack.Players.Skip(2), p => Assert.All(p.Hands, h => Assert.True(h.Done)));

        // When nobody has bet, they don't play for themselves.
        s = TimeUp(Started(ParlorGames.Blackjack, 2, bots: 4, hands: 3));
        Assert.Equal((2, BlackjackStage.Betting), (s.Blackjack!.Hand, s.Blackjack.Stage));
        Assert.All(s.Blackjack.Players, p => Assert.Equal(Blackjack.StartWith, p.Chips));
    }

    [Fact]
    public void They_fill_the_chairs_there_are_and_take_nobodys_name()
    {
        var s = Evening(10);
        s = Do(Do(s, new AddParlorPlayer(T0, Seat(11), "the cook", false, false)), new StartRound(T0, ParlorGames.CrazyEights.Id, Pace.Normal, new CardTable(1, Bots: 9)));
        Assert.Equal(12, s.Current!.Seats.Count);
        Assert.DoesNotContain("The Cook", s.Current.Seats.Where(x => x.IsBot).Select(x => x.Name));
        for (var seed = 1; seed < 30; seed++)
        {
            var seats = Started(ParlorGames.Cheat, 1, bots: Bots.Most, seed: seed).Current!.Seats;
            Assert.Equal(12, seats.Select(x => x.SeatId).Distinct().Count());
            Assert.Equal(12, seats.Select(x => x.Name).Distinct().Count());
        }
        // The same ones for the same round, and others for the next.
        Assert.Equal(Started(ParlorGames.Cheat, 1, bots: 3).Current!.Seats, Started(ParlorGames.Cheat, 1, bots: 3).Current!.Seats);
    }

    [Fact]
    public void Only_the_card_games_have_them_and_only_so_many()
    {
        string Refused(ParlorGame game, int people, int bots) => Assert.Throws<GameRuleException>(() => Started(game, people, bots)).Message;
        Assert.Contains("needs at least 3 players", Refused(ParlorGames.DoodleRelay, 1, 5));
        Assert.Contains("needs at least 3 players", Refused(ParlorGames.Cheat, 1, 1));
        Assert.Contains("at most 11 bots", Refused(ParlorGames.Cheat, 1, 12));
        Assert.Contains("at most 11 bots", Refused(ParlorGames.Cheat, 3, -1));
        Assert.Contains("Somebody has to play", Refused(ParlorGames.Cheat, 0, 5));
        Assert.All(Started(ParlorGames.DoodleRelay, 3, 5).Current!.Seats, x => Assert.False(x.IsBot));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void When_the_last_person_leaves_they_do_not_play_on(string id)
    {
        var s = Started(Game(id), 2, bots: 3);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(1)));
        Assert.False(s.BetweenRounds);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(2)));
        Assert.True(s.BetweenRounds);
        Assert.Null(ParlorEngine.NextDueAt(s));
    }

    [Fact]
    public void Poker_is_over_when_only_bots_have_chips()
    {
        var s = Started(ParlorGames.Poker, 1, bots: 3, hands: null);
        var r = s.Poker!;
        foreach (var p in r.Players.Where(p => p.SeatId == Seat(1))) (p.Chips, p.Folded) = (0, true);
        while (s.Poker!.Stage == PokerStage.Betting) s = s.Poker.Up == Seat(1) ? Do(s, new MakePokerMove(T0, Seat(1), 1, s.Poker.Turn, PokerMove.Fold)) : TimeUp(s);
        Assert.True(s.Poker.IsLastHand);
        Assert.True(s.Poker.Players.Count(p => p.Chips > 0) > 1);
    }

    [Fact]
    public void The_points_a_bot_wins_are_nobodys()
    {
        var s = Started(ParlorGames.CrazyEights, 1, bots: 2);
        var r = s.Eights!;
        var bot = r.Players.First(p => p.SeatId != Seat(1));
        foreach (var p in r.Players) p.Cards = Cards(p == bot ? "2S" : p.SeatId == Seat(1) ? "3D" : "KD KH");
        (r.Pile, r.Up) = (["QS"], bot.SeatId);
        s = Do(TimeUp(s), new NextHand(T0, null, 1, 1)); // it lays its last card
        Assert.Equal((3, 2, 0), (s.Eights!.Points[bot.SeatId], s.Players.Single().Score, s.Eights.Points.GetValueOrDefault(s.Eights.Players.Single(p => p.Against == 20).SeatId)));
        // The recap says who won, and who got the points.
        var name = s.Eights.Seats.Single(x => x.SeatId == bot.SeatId).Name;
        Assert.Equal($"{name} had the fewest points left: 0.", s.Notes.Single().Moments.Single().Text);
        Assert.Equal(["Player 1"], s.Notes.Single().Winners.Select(w => w.Name));
        Assert.True(ParlorProjector.Stage(s, T0).Eights!.Players.Single(p => p.SeatId == bot.SeatId).Bot);
    }

    [Fact]
    public void A_bot_knows_no_more_than_somebody_in_its_chair_would()
    {
        // Everything it can't see is somewhere else, and it does the same.
        foreach (var game in new[] { ParlorGames.Poker, ParlorGames.CrazyEights, ParlorGames.Cheat })
        {
            var s = Started(game, 1, bots: 3, hands: 3, seed: 11);
            var moves = 0;
            for (var i = 0; i < 150 && !s.BetweenRounds; i++)
            {
                var other = Copy(s);
                Guid? up = null;
                if (other.Poker is { Stage: PokerStage.Betting } p && p.Up != Seat(1))
                {
                    up = p.Up;
                    var hidden = Turned(p.Players.Where(x => x.SeatId != up).SelectMany(x => x.Cards).Concat(p.Board.Skip(p.Shown)));
                    foreach (var x in p.Players.Where(x => x.SeatId != up)) x.Cards = [.. x.Cards.Select(_ => hidden.Dequeue())];
                    p.Board = [.. p.Board.Take(p.Shown), .. hidden];
                }
                else if (other.Eights is { Stage: EightsStage.Playing } e && e.Up != Seat(1))
                {
                    up = e.Up;
                    var hidden = Turned(e.Players.Where(x => x.SeatId != up).SelectMany(x => x.Cards).Concat(e.Stock));
                    foreach (var x in e.Players.Where(x => x.SeatId != up)) x.Cards = [.. x.Cards.Select(_ => hidden.Dequeue())];
                    e.Stock = [.. hidden];
                }
                else if (other.Cheat is { } c && ((c.Stage == CheatStage.Playing && c.Up != Seat(1)) || (c.Stage == CheatStage.Doubting && !Cheat.StillToSay(c).Any())))
                {
                    // For one bot after the other, when it's about doubting: each has its own cards to go by.
                    up = c.Stage == CheatStage.Playing ? c.Up : c.Players.First(x => x.SeatId != Seat(1) && x.SeatId != c.Claim!.SeatId).SeatId;
                    var hidden = Turned(c.Players.Where(x => x.SeatId != up).SelectMany(x => x.Cards).Concat(c.Pile.Where(x => x.SeatId != up).Select(x => x.Card)).Concat(c.Claim?.Cards ?? []));
                    foreach (var x in c.Players.Where(x => x.SeatId != up)) x.Cards = [.. x.Cards.Select(_ => hidden.Dequeue())];
                    c.Pile = [.. c.Pile.Select(x => x.SeatId == up ? x : x with { Card = hidden.Dequeue() })];
                    if (c.Claim is { } claim) claim.Cards = [.. claim.Cards.Select(_ => hidden.Dequeue())];
                    Assert.Equal(Json(CardHints.Seen(s.Cheat!, Cheat.Find(s.Cheat!, up!.Value)!)), Json(CardHints.Seen(c, Cheat.Find(c, up.Value)!)));
                    if (c.Stage == CheatStage.Doubting) up = null;
                }
                var next = s.Poker is { Stage: PokerStage.Betting } r && r.Up == Seat(1) ? Do(s, new MakePokerMove(T0, Seat(1), 1, r.Turn, Poker.ToCall(r, Poker.Find(r, Seat(1))!) > 0 ? PokerMove.Call : PokerMove.Check)) : PlayOn(s);
                if (up is not null)
                {
                    Assert.Equal(WhatItDid(s, next, up.Value), WhatItDid(other, TimeUp(other), up.Value));
                    moves++;
                }
                s = next;
            }
            Assert.True(moves > 10, $"{game.Title}: {moves}");
        }

        static Queue<string> Turned(IEnumerable<string> cards)
        {
            var all = cards.ToList();
            return new([.. all.Skip(1), all[0]]);
        }

        // Its chips, or the cards it still has. What it drew is luck.
        static string WhatItDid(ParlorState before, ParlorState after, Guid seat) =>
            after.Poker is { } p ? Json((Poker.Find(p, seat)!.Chips, Poker.Find(p, seat)!.Folded, p.Turn))
            : after.Eights is { } e ? $"{e.Last!.Move} {e.Last.Card} {e.Asked}"
            : string.Join(' ', Cheat.Find(after.Cheat!, seat)!.Cards);
    }

    [Fact]
    public void The_butler_is_told_who_is_not_a_guest()
    {
        var s = Do(Evening(2), new UseAiHost(T0, On: true, Voice: false));
        s = Do(s, new StartRound(T0, ParlorGames.Cheat.Id, Pace.Normal, new CardTable(1, Bots: 2)));
        var bots = s.Current!.Seats.Where(x => x.IsBot).Select(x => x.Name).ToList();
        Assert.Contains($"The app plays for the empty chairs: {bots[0]} and {bots[1]}.", s.Cues.Single().Facts);
        Assert.Contains("Playing: Player 1 and Player 2.", s.Cues.Single().Facts);
    }
}
