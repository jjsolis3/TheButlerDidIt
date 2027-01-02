using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Who decides what's played next (#196): the host, a vote, or a programme for the evening.</summary>
public class WhatsNextTests
{
    private static ParlorState Voting(int people, ContentRating rating = ContentRating.Family) => Do(Evening(people, rating: rating), new PickNextBy(T0, NextBy.Vote));
    private static VoteView Tv(ParlorState s) => ParlorProjector.Stage(s, T0).Vote!;
    private static ParlorState Hearts(ParlorState s, int player, params ParlorGame[] games) => Do(s, new GiveHearts(T0, Seat(player), s.Vote!.Number, [.. games.Select(g => g.Id)]));
    private static ParlorState Count(ParlorState s) => Do(s, new CountHearts(T0, s.Vote!.Number));

    /// <summary>A round from beginning to end, without playing it.</summary>
    private static ParlorState Play(ParlorState s, ParlorGame? game = null)
    {
        s = Copy(Do(s, new StartRound(T0, (game ?? ParlorGames.RingForService).Id, Pace.NoClock)));
        if (s.Ring is not { } ring) { s.ClearRound(); s.Notes.Add(new() { Round = s.Round, GameId = s.GameId! }); return s; }
        (ring.Index, ring.Stage) = (ring.Questions.Count - 1, RingStage.Told);
        return Do(s, new GoOn(T0, null, s.Round, ring.Index));
    }

    // ------------------------------------------------------------------ the vote

    [Fact]
    public void The_room_votes_and_the_most_hearts_win()
    {
        var s = Voting(3);
        Assert.Equal(ParlorPhase.Lobby, s.Phase);
        s = Hearts(s, 1, ParlorGames.DoodleRelay, ParlorGames.BlendIn);
        s = Hearts(s, 2, ParlorGames.BlendIn);
        Assert.Equal([true, true, false], Tv(s).Voters.Select(v => v.Voted));
        s = Hearts(s, 3); // doesn't mind
        Assert.False(Tv(s).Counted); // in the lobby the host decides when: more people may be at the door

        s = Count(s);
        var vote = Tv(s);
        Assert.Equal((true, ParlorGames.BlendIn.Id), (vote.Counted, vote.Winner));
        Assert.Equal([(ParlorGames.BlendIn.Id, 2), (ParlorGames.DoodleRelay.Id, 1)], vote.Games.Take(2).Select(g => (g.Id, g.Hearts!.Value)));
        Assert.All(vote.Games.Skip(2), g => Assert.Equal(0, g.Hearts));

        // The round is dealt, and the vote has done its job.
        s = Do(s, new StartRound(T0, vote.Winner!, Pace.Normal));
        Assert.Null(s.Vote);
    }

    [Fact]
    public void After_every_round_there_is_another_and_it_is_counted_when_everybody_has_voted()
    {
        var s = Play(Count(Voting(3)));
        Assert.Equal((2, false), (Tv(s).Number, Tv(s).Counted));
        s = Hearts(Hearts(s, 1, ParlorGames.SlipUp), 2, ParlorGames.SlipUp);
        Assert.Same(s, Hearts(s, 1, ParlorGames.BlendIn)); // once each
        Assert.Same(s, Do(s, new GiveHearts(T0, Seat(3), 1, [ParlorGames.BlendIn.Id]))); // for the vote before this one
        Assert.True(Tv(Hearts(s, 3, ParlorGames.SlipUp)).Counted);
        // Or when the only one who hadn't has left.
        Assert.True(Tv(Do(s, new RemoveParlorPlayer(T0, Seat(3)))).Counted);
    }

    [Fact]
    public void Nobody_sees_what_anybody_likes_before_it_is_counted()
    {
        var (one, other) = (Hearts(Voting(3), 1, ParlorGames.DoodleRelay), Hearts(Voting(3), 1, ParlorGames.SlipUp));
        Assert.Equal(Json(ParlorProjector.Stage(one, T0)), Json(ParlorProjector.Stage(other, T0)));
        Assert.Equal(Json(Phone(one, Seat(2))), Json(Phone(other, Seat(2))));
        Assert.Equal([ParlorGames.DoodleRelay.Id], Phone(one, Seat(1)).Hearts!);
        Assert.Null(Phone(one, Seat(2)).Hearts);
        Assert.All(Tv(one).Games, g => Assert.Null(g.Hearts));
    }

    [Fact]
    public void Only_what_can_be_played_is_on_the_ballot()
    {
        var two = Tv(Voting(2)).Games.Select(g => g.Id).ToList();
        Assert.Contains(ParlorGames.RingForService.Id, two);
        Assert.Contains(ParlorGames.Cheat.Id, two); // it takes three, but one can be a bot
        Assert.DoesNotContain(ParlorGames.NobodyLeaves.Id, two);
        Assert.DoesNotContain(ParlorGames.Poker.Id, two);
        Assert.Contains(ParlorGames.Poker.Id, Tv(Voting(4, ContentRating.Mature)).Games.Select(g => g.Id));
        Assert.Throws<GameRuleException>(() => Hearts(Voting(4), 1, ParlorGames.Poker));
        Assert.Throws<GameRuleException>(() => Hearts(Voting(4), 1, [.. ParlorGames.All.Take(WhatsNext.Hearts + 1)]));

        // Hearts for something that can't be played any more don't count.
        var s = Count(Do(Hearts(Hearts(Voting(4), 1, ParlorGames.NobodyLeaves), 2, ParlorGames.NobodyLeaves, ParlorGames.SlipUp), new RemoveParlorPlayer(T0, Seat(4))));
        Assert.Equal(ParlorGames.SlipUp.Id, Tv(s).Winner);
    }

    [Fact]
    public void When_it_is_a_tie_it_is_what_has_not_been_played_for_the_longest()
    {
        var s = Play(Play(Play(Evening(3), ParlorGames.DoodleRelay), ParlorGames.SlipUp));
        s = Do(s, new PickNextBy(T0, NextBy.Vote));
        s = Hearts(Hearts(Hearts(s, 1, ParlorGames.SlipUp, ParlorGames.DoodleRelay), 2, ParlorGames.SlipUp, ParlorGames.DoodleRelay), 3, ParlorGames.RingForService);
        Assert.Equal(ParlorGames.DoodleRelay.Id, Tv(s).Winner);
        // And when nobody minds, something new.
        s = Do(s, new PickNextBy(T0, NextBy.Vote)); // vote again
        Assert.Equal((2, false), (Tv(s).Number, Tv(s).Counted));
        s = Hearts(Hearts(Hearts(s, 1), 2), 3);
        Assert.DoesNotContain(Tv(s).Winner, s.Notes.Select(n => n.GameId));
    }

    [Fact]
    public void The_host_can_take_it_back_or_turn_it_on_during_a_round()
    {
        var s = Voting(3);
        Assert.Same(s, Do(s, new PickNextBy(T0, NextBy.Vote))); // it's on already
        s = Do(s, new PickNextBy(T0, NextBy.Host));
        Assert.Null(ParlorProjector.Stage(s, T0).Vote);

        s = Do(s, new StartRound(T0, ParlorGames.RingForService.Id, Pace.NoClock));
        s = Do(s, new PickNextBy(T0, NextBy.Vote));
        Assert.Null(s.Vote); // not now
        (s.Ring!.Index, s.Ring.Stage) = (s.Ring.Questions.Count - 1, RingStage.Told);
        s = Do(s, new GoOn(T0, null, s.Round, s.Ring.Index));
        Assert.NotNull(s.Vote);
        Assert.Null(Do(s, new EndEvening(T0)).Vote);
    }

    [Fact]
    public void A_vote_stands_while_everybody_reads_how_it_goes()
    {
        var s = Count(Hearts(Voting(3), 1, ParlorGames.SlipUp));
        s = Do(s, new StartRound(T0, ParlorGames.SlipUp.Id, Pace.Normal, Explain: true));
        Assert.Null(ParlorProjector.Stage(s, T0).Vote);
        s = Do(s, new PickAnotherGame(T0, 1));
        Assert.Equal(ParlorGames.SlipUp.Id, Tv(s).Winner);
    }

    // ------------------------------------------------------------------ the programme

    private static ParlorState Planned(int people, int minutes, ContentRating rating = ContentRating.Family, long seed = 7) =>
        Do(Evening(people, seed, rating), new PlanEvening(T0, minutes, Pace.Normal));

    [Theory]
    [InlineData(3, 30)]
    [InlineData(6, 60)]
    [InlineData(6, 120)]
    [InlineData(12, 90)]
    [InlineData(4, 180)]
    public void A_programme_fills_the_time_with_different_things(int people, int minutes)
    {
        for (var seed = 1; seed <= 20; seed++)
        {
            var s = Planned(people, minutes, seed: seed);
            Assert.Equal(NextBy.Programme, s.NextBy);
            var games = s.Plan!.Games.Select(g => ParlorGames.Find(g.GameId)!).ToList();
            Assert.InRange(s.Plan.Games.Sum(g => g.Minutes), minutes - 10, minutes + 5);
            Assert.True(games[0].BreaksTheIce, games[0].Title);
            Assert.All(games, g => Assert.True(!g.AdultsOnly && g.MinPlayers <= people));
            // Nothing twice, nor two of a kind in a row, while there was something else to play in the time that was left.
            for (var (i, left) = (1, minutes - s.Plan.Games[0].Minutes); i < games.Count; left -= s.Plan.Games[i++].Minutes)
            {
                var others = WhatsNext.Ballot(s).Where(g => people >= g.MinPlayers && !games.Take(i).Contains(g) && WhatsNext.MinutesFor(g, people, Pace.Normal) <= left + 4).ToList();
                Assert.True(!games.Take(i).Contains(games[i]) || others.Count == 0, games[i].Title);
                Assert.True(games[i].Mood != games[i - 1].Mood || others.All(g => g.Mood == games[i].Mood), games[i].Title);
            }
        }
        Assert.NotEqual(Planned(people, minutes, seed: 1).Plan!.Games.Select(g => g.GameId), Planned(people, minutes, seed: 2).Plan!.Games.Select(g => g.GameId));
    }

    [Fact]
    public void A_programme_remembers_what_was_played_also_when_it_was_something_else()
    {
        var s = Planned(4, 60);
        var (first, second) = (ParlorGames.Find(s.Plan!.Games[0].GameId)!, s.Plan.Games[1].GameId);
        s = Play(s, first);
        var tv = ParlorProjector.Stage(s, T0).Plan!;
        Assert.NotNull(tv.Games[0].Winners);
        Assert.Null(tv.Games[1].Winners);
        Assert.Equal(tv.Games.Skip(1).Sum(g => g.Minutes), tv.Left);

        var other = ParlorGames.All.First(g => !g.AdultsOnly && g.Id != second && g != first);
        s = Play(s, other);
        Assert.Equal([first.Id, other.Id, second], s.Plan!.Games.Take(3).Select(g => g.GameId));
        Assert.Equal(second, s.Plan.Next!.GameId); // it's still to come
    }

    [Fact]
    public void The_host_can_swap_a_game_take_it_off_or_ask_for_another_line_up()
    {
        var s = Play(Planned(5, 90), ParlorGames.Find(Planned(5, 90).Plan!.Games[0].GameId));
        var (played, next, count) = (s.Plan!.Games[0], s.Plan.Games[1], s.Plan.Games.Count);

        var swapped = Do(s, new SwapPlanned(T0, next.Id, Pace.Normal));
        Assert.NotEqual(next.GameId, swapped.Plan!.Games[1].GameId);
        Assert.Equal(count, swapped.Plan.Games.Count);
        Assert.Same(swapped, Do(swapped, new SwapPlanned(T0, next.Id, Pace.Normal))); // a second tap: that one's gone
        Assert.Same(s, Do(s, new SwapPlanned(T0, played.Id, Pace.Normal))); // what's been played has been played

        var dropped = Do(s, new DropPlanned(T0, next.Id));
        Assert.Equal(count - 1, dropped.Plan!.Games.Count);
        Assert.Same(dropped, Do(dropped, new DropPlanned(T0, next.Id)));

        var again = Do(s, new PlanEvening(T0, 30, Pace.Quick));
        Assert.Equal(played.Id, again.Plan!.Games[0].Id);
        Assert.InRange(again.Plan.Games.Skip(1).Sum(g => g.Minutes), 20, 35);
    }

    [Fact]
    public void A_programme_needs_people_and_a_length_that_is_offered()
    {
        Assert.Throws<GameRuleException>(() => Planned(1, 60));
        Assert.Throws<GameRuleException>(() => Planned(4, 45));
        Assert.All(WhatsNext.MinutesToChoose, m => Assert.NotEmpty(Planned(2, m).Plan!.Games));
    }

    [Fact]
    public void Every_game_says_what_it_asks_of_people_and_takes_a_sensible_time()
    {
        Assert.Contains(ParlorGames.All, g => g.BreaksTheIce && g.MinPlayers == 2);
        foreach (var game in ParlorGames.All)
            foreach (var people in new[] { 2, 6, 12 })
            {
                Assert.InRange(WhatsNext.MinutesFor(game, people, Pace.Normal), 5, 30);
                Assert.True(WhatsNext.MinutesFor(game, people, Pace.Quick) <= WhatsNext.MinutesFor(game, people, Pace.Relaxed));
            }
    }
}
