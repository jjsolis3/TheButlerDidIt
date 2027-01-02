using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>A phone that's gone quiet (#188): the host goes on without its player, who keeps their seat and their points.</summary>
public class SitOutTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Evening(int players)
    {
        var s = ParlorEngine.NewEvening(7, ContentRating.Mature);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return s;
    }

    public static TheoryData<string> Games => [.. ParlorGames.All.Select(g => g.Id)];

    /// <summary>The clock, and the host's taps, until the round is scored. Nobody does anything on their phone, unless the game can't end without it.</summary>
    private static ParlorState PlayOut(ParlorState s)
    {
        for (var i = 0; i < 400 && !s.BetweenRounds; i++)
        {
            var before = s;
            if (s.Butler is { } butler) s = AMoveIn(butler, s);
            else if (ParlorEngine.NextDueAt(s) is { } due) s = Do(s, new ParlorTick(due));
            if (ReferenceEquals(before, s)) s = s.Current switch
            {
                RelayRound r => Do(s, r.Shown < r.Pads[r.OpenPad].Pages.Count || r.Pads[r.OpenPad].Counted || !DoodleRelay.IsVoting(r, s) ? new TurnPage(T0, null, r.OpenPad, r.Shown) : new CountGuesses(T0, s.Round, r.OpenPad)),
                FlockRound { Stage: FlockStage.Sorting } r => Do(s, new CountFlocks(T0, r.Index)),
                FlockRound r => Do(s, new NextQuestion(T0, r.Index)),
                SlipRound r => Do(s, new BeginTurn(T0, null, s.Round, r.Turn)),
                ICardGame r => Do(s, new NextHand(T0, null, s.Round, r.Hand)),
                _ => Do(s, new CallTime(T0)),
            };
            Assert.NotSame(before, s);
        }
        Assert.True(s.BetweenRounds);
        return s;
    }

    /// <summary>Mind the Butler goes on until somebody has found everything, or the butler. So they open one door after the other.</summary>
    private static ParlorState AMoveIn(ButlerRound r, ParlorState s)
    {
        if (r.Stage == ButlerStage.Choosing) return Do(s, new TakeFloorPlan(T0, r.Sides.First(x => !x.Ready).ClueGiver, s.Round));
        if (r.Stage == ButlerStage.Clue) return Do(s, new GiveDoorClue(T0, r.Sides[r.Up].ClueGiver, s.Round, r.Turn, "Xyzzy", 1));
        var (door, openers) = (r.Doors.FindIndex(d => !d.Open), MindTheButler.Openers(r));
        foreach (var seat in openers) s = Do(s, new PointAtDoor(T0, seat, s.Round, r.Turn, r.Opened, door));
        return Do(s, new OpenDoor(T0, openers[0], s.Round, r.Turn, r.Opened, door));
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void In_every_game_the_round_goes_on_without_them_and_they_are_in_the_next_one(string game)
    {
        var s = Do(Evening(6), new StartRound(T0, game, Pace.Quick, new CardTable(1)));
        s.Players[2].Score = 5;
        s = Do(s, new SitOut(T0, Seat(2)));
        Assert.Equal((6, 5), (s.Players.Count, s.FindPlayer(Seat(2))!.Score));
        Assert.Same(s, Do(s, new SitOut(T0, Seat(2)))); // tapped twice
        // Their phone may come back at any moment, and still has a screen.
        Assert.Equal(Seat(2), ParlorProjector.Player(s, Seat(2), T0).SeatId);

        s = PlayOut(s);
        Assert.Equal(5, s.FindPlayer(Seat(2))!.Score);
        var next = Do(s, new StartRound(T0, game, Pace.Quick, new CardTable(1)));
        Assert.Contains(next.Current!.Seats, x => x.SeatId == Seat(2));
        Assert.Equal(6, next.Current.Seats.Count);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void A_round_can_start_without_them(string game)
    {
        var s = Do(Evening(6), new StartRound(T0, game, Pace.Quick, new CardTable(1), Without: [Seat(2), Seat(4), Guid.NewGuid()]));
        Assert.Equal([Seat(0), Seat(1), Seat(3), Seat(5)], s.Current!.Seats.Select(x => x.SeatId).Order());
        Assert.Equal([true, true, false, true, false, true], ParlorProjector.Stage(s, T0).Players.Select(p => p.InRound));
        s = Do(PlayOut(s), new StartRound(T0, game, Pace.Quick, new CardTable(1)));
        Assert.Equal(6, s.Current!.Seats.Count);
    }

    [Fact]
    public void Nobody_waits_for_them()
    {
        // The last one a step was waiting for, in games that wait in different ways.
        var relay = Do(Evening(4), new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.NoClock));
        foreach (var seat in relay.Relay!.Seats.Where(x => x.SeatId != Seat(3)))
            relay = Do(relay, new HandInPage(T0, seat.SeatId, relay.Round, 1, new Drawing { Strokes = [new Stroke(0, 0, [100, 100, 900, 900])] }, null));
        Assert.Equal(1, relay.Relay!.Step);
        Assert.Equal(2, Do(relay, new SitOut(T0, Seat(3))).Relay!.Step);

        var flock = Do(Evening(4), new StartRound(T0, ParlorGames.FlockTogether.Id, Pace.NoClock));
        for (var i = 0; i < 3; i++) flock = Do(flock, new HandInAnswer(T0, Seat(i), flock.Round, 0, "Bread"));
        Assert.Equal(FlockStage.Answering, flock.Flock!.Stage);
        flock = Do(flock, new SitOut(T0, Seat(3)));
        Assert.Equal(FlockStage.Sorting, flock.Flock!.Stage);
        // And not at the next question either.
        flock = Do(Do(flock, new CountFlocks(T0, 0)), new NextQuestion(T0, 0));
        Assert.Equal(3, flock.Flock!.Seats.Count);

        var house = Do(Evening(5), new StartRound(T0, ParlorGames.NobodyLeaves.Id, Pace.NoClock));
        var guest = house.House!.Parts.First(p => p.Value == HousePart.Guest).Key;
        foreach (var p in house.Players.Where(p => p.SeatId != guest).ToList()) house = Do(house, new HaveReadCard(T0, p.SeatId, house.Round));
        Assert.Equal(HouseStage.Night, Do(house, new SitOut(T0, guest)).House!.Stage);
    }

    [Fact]
    public void Too_few_is_still_too_few_and_between_rounds_there_is_nothing_to_sit_out()
    {
        var s = Evening(4);
        Assert.Same(s, Do(s, new SitOut(T0, Seat(1))));
        Assert.Contains("at least 4", Assert.Throws<GameRuleException>(() => Do(s, new StartRound(T0, ParlorGames.NobodyLeaves.Id, Pace.Normal, Without: [Seat(1)]))).Message);
        Assert.Throws<GameRuleException>(() => Do(s, new StartRound(T0, ParlorGames.Blackjack.Id, Pace.Normal, Without: [.. s.Players.Select(p => p.SeatId)])));
        // Somebody who came late wasn't in it to begin with.
        s = Do(Do(s, new StartRound(T0, ParlorGames.RingForService.Id, Pace.Normal)), new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Same(s, Do(s, new SitOut(T0, Seat(9))));
    }
}
