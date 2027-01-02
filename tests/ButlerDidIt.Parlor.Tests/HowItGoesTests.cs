using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Before the first round of a game (#191): everybody reads how it goes, and the clock waits for them.</summary>
public class HowItGoesTests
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

    private static StartRound Pick(ParlorGame game, RingStyle bells = RingStyle.Everyone, CardTable? table = null, params Guid[] without) =>
        new(T0, game.Id, Pace.Quick, table, bells, without, Explain: true);

    public static TheoryData<string> Explained => [.. ParlorGames.All.Where(g => g != ParlorGames.NobodyLeaves).Select(g => g.Id)];

    [Theory]
    [MemberData(nameof(Explained))]
    public void Every_game_is_explained_before_it_is_dealt_and_begins_when_everybody_has_read_it(string id)
    {
        var s = Do(Evening(4), Pick(ParlorGames.Find(id)!));
        Assert.Null(s.Current);
        Assert.Equal((0, false), (s.Round, s.BetweenRounds));
        Assert.Null(ParlorEngine.NextDueAt(s)); // no clock
        var rules = ParlorProjector.Player(s, Seat(1), T0).Stage.Rules!;
        Assert.Equal((id, 1, 4), (rules.Game.Id, rules.Round, rules.Readers.Count));

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(i, ParlorProjector.Stage(s, T0).Rules!.Readers.Count(r => r.Ready));
            s = Do(s, new HaveReadRules(T0.AddMinutes(3), Seat(i), 1));
        }
        Assert.Null(s.Rules);
        Assert.Equal((1, id, 4), (s.Round, s.GameId, s.Current!.Seats.Count));
        // The time starts now, not when the host picked it.
        Assert.True(s.Current.Deadline is null || s.Current.Deadline > T0.AddMinutes(3));
    }

    [Fact]
    public void The_explanations_fit_the_TV_and_say_something_different_for_every_game()
    {
        var all = ParlorGames.All.SelectMany(g => new[] { 3, 8 }.SelectMany(people => Enum.GetValues<RingStyle>().Select(bells => HowItGoes.For(g, people, bells)))).OfType<HowItGoes>().ToList();
        Assert.All(all, h =>
        {
            Assert.InRange(h.Steps.Count, 3, HowItGoes.MaxSteps);
            Assert.InRange(h.Aim.Length, 10, 100);
            Assert.All(h.Steps, step => Assert.InRange(step.Length, 10, 260));
        });
        // All but Nobody Leaves This House, and two of them are played in two ways.
        Assert.Equal(ParlorGames.All.Count - 1 + 2, all.Select(h => h.Key).Distinct().Count());
        Assert.Equal(all.Select(h => h.Key).Distinct().Count(), all.Select(h => h.Aim).Distinct().Count() - 1 /* Slip-Up's, with teams and without */);
    }

    [Fact]
    public void Every_game_can_be_read_about_before_there_is_a_party()
    {
        // The parlor games' own page (#194). Nobody Leaves This House is in it too, though it explains itself at the table.
        var all = ParlorGames.All.Select(HowItGoes.ForThePage).ToList();
        Assert.Equal(ParlorGames.All.Select(g => g.Id), all.Select(h => h.Key));
        Assert.Equal(all.Count, all.Select(h => h.Aim).Distinct().Count());
        Assert.All(all, h => Assert.InRange(h.Steps.Count, 3, HowItGoes.MaxSteps));
        Assert.Null(HowItGoes.For(ParlorGames.NobodyLeaves, 6, RingStyle.Everyone));
    }

    [Fact]
    public void Nobody_reads_it_twice_in_an_evening_but_another_way_to_play_is_another_game()
    {
        var s = Do(Evening(3), Pick(ParlorGames.RingForService));
        s = Do(s, new BeginAnyway(T0, 1));
        Assert.NotNull(s.Ring);
        s = OverNow(s);
        Assert.NotNull(Do(s, Pick(ParlorGames.RingForService)).Ring);
        Assert.NotNull(Do(s, Pick(ParlorGames.RingForService, RingStyle.FirstToRing)).Rules);
    }

    [Fact]
    public void A_game_that_was_played_without_explaining_it_needs_no_explaining_later()
    {
        var s = OverNow(Do(Evening(3), new StartRound(T0, ParlorGames.FlockTogether.Id, Pace.NoClock)));
        Assert.NotNull(Do(s, Pick(ParlorGames.FlockTogether)).Flock);
    }

    [Fact]
    public void Nobody_Leaves_This_House_explains_itself()
    {
        var s = Do(Evening(5), Pick(ParlorGames.NobodyLeaves));
        Assert.Equal(HouseStage.Briefing, s.House!.Stage);
    }

    [Fact]
    public void The_host_can_start_without_the_last_ones_or_pick_something_else()
    {
        var before = OverNow(Do(Evening(3), new StartRound(T0, ParlorGames.FlockTogether.Id, Pace.NoClock)));
        var s = Do(before, Pick(ParlorGames.BlendIn));
        // Only the explanation is on the screens, and the last round waits behind it.
        Assert.Null(ParlorProjector.Player(s, Seat(0), T0).Stage.Flock);
        Assert.NotNull(s.Flock);
        Assert.NotNull(Do(s, new BeginAnyway(T0, 2)).Blend);

        var back = Do(s, new PickAnotherGame(T0, 2));
        Assert.True(back.BetweenRounds);
        Assert.Equal((1, ParlorGames.FlockTogether.Id), (back.Round, back.GameId)); // the last round's scores are still up
        Assert.NotNull(back.Flock);
        // It was never played, so it's explained when they do pick it.
        Assert.NotNull(Do(back, Pick(ParlorGames.BlendIn)).Rules);
    }

    [Fact]
    public void Late_taps_and_taps_from_strangers_change_nothing()
    {
        var s = Do(Evening(3), Pick(ParlorGames.BlendIn));
        Assert.Same(s, Do(s, new HaveReadRules(T0, Seat(0), 2)));
        Assert.Same(s, Do(s, new HaveReadRules(T0, Seat(9), 1)));
        s = Do(s, new HaveReadRules(T0, Seat(0), 1));
        Assert.Same(s, Do(s, new HaveReadRules(T0, Seat(0), 1)));
        s = Do(s, new BeginAnyway(T0, 1));
        Assert.Same(s, Do(s, new HaveReadRules(T0, Seat(1), 1)));
        Assert.Same(s, Do(s, new BeginAnyway(T0, 1)));
        Assert.Same(s, Do(s, new PickAnotherGame(T0, 1)));
    }

    [Fact]
    public void Nothing_else_can_be_started_or_changed_meanwhile()
    {
        var s = Do(Evening(3), Pick(ParlorGames.BlendIn));
        Assert.Throws<GameRuleException>(() => Do(s, Pick(ParlorGames.FlockTogether)));
        Assert.Throws<GameRuleException>(() => Do(s, new UseDeck(T0, null)));
    }

    [Fact]
    public void A_round_that_cannot_be_played_is_refused_before_anybody_reads_about_it() =>
        Assert.Throws<GameRuleException>(() => Do(Evening(2), Pick(ParlorGames.BlendIn)));

    [Fact]
    public void Nobody_waits_for_a_phone_that_is_away()
    {
        var s = Do(Evening(5), Pick(ParlorGames.BlendIn, without: [Seat(3), Seat(4)]));
        Assert.Equal([Seat(0), Seat(1), Seat(2)], ParlorProjector.Stage(s, T0).Rules!.Readers.Select(r => r.SeatId));
        foreach (var i in new[] { 0, 1, 2 }) s = Do(s, new HaveReadRules(T0, Seat(i), 1));
        Assert.Equal(3, s.Blend!.Seats.Count);
        Assert.Equal(5, s.Players.Count);
    }

    [Fact]
    public void Somebody_who_comes_back_while_the_others_read_is_in_the_round()
    {
        var s = Do(Evening(5), Pick(ParlorGames.BlendIn, without: [Seat(3), Seat(4)]));
        s = Do(s, new HaveReadRules(T0, Seat(4), 1));
        foreach (var i in new[] { 0, 1, 2 }) s = Do(s, new HaveReadRules(T0, Seat(i), 1));
        Assert.Equal([Seat(0), Seat(1), Seat(2), Seat(4)], s.Blend!.Seats.Select(x => x.SeatId).Order());
    }

    [Fact]
    public void Somebody_who_joins_while_the_others_read_reads_along()
    {
        var s = Do(Evening(3), Pick(ParlorGames.BlendIn));
        s = Do(s, new AddParlorPlayer(T0, Seat(3), "Late", IsHost: false, IsLocal: false));
        foreach (var i in new[] { 0, 1, 2 }) s = Do(s, new HaveReadRules(T0, Seat(i), 1));
        Assert.NotNull(s.Rules);
        Assert.Equal(4, Do(s, new HaveReadRules(T0, Seat(3), 1)).Blend!.Seats.Count);
    }

    [Fact]
    public void When_the_last_one_to_read_leaves_it_begins_and_when_too_few_are_left_the_host_picks_again()
    {
        var s = Do(Evening(4), Pick(ParlorGames.BlendIn));
        foreach (var i in new[] { 0, 1, 2 }) s = Do(s, new HaveReadRules(T0, Seat(i), 1));
        Assert.Equal(3, Do(s, new RemoveParlorPlayer(T0, Seat(3))).Blend!.Seats.Count);

        s = Do(Do(Evening(3), Pick(ParlorGames.BlendIn)), new RemoveParlorPlayer(T0, Seat(0)));
        Assert.Null(s.Rules);
        Assert.Null(s.Current);
        Assert.True(s.BetweenRounds);
    }

    [Fact]
    public void Bots_read_nothing()
    {
        var s = Do(Evening(1), Pick(ParlorGames.CrazyEights, table: new CardTable(1, Bots: 2)));
        Assert.Single(ParlorProjector.Stage(s, T0).Rules!.Readers);
        Assert.Equal(3, Do(s, new HaveReadRules(T0, Seat(0), 1)).Eights!.Seats.Count);
    }

    [Fact]
    public void The_butler_introduces_the_game_while_they_read_and_only_once()
    {
        var s = Do(Do(Evening(3), new UseAiHost(T0, On: true, Voice: false)), Pick(ParlorGames.RingForService, RingStyle.FirstToRing));
        var cue = Assert.Single(s.Cues);
        Assert.Contains("word by word", string.Join(' ', cue.Facts));
        s = Do(s, new SayLine(T0, cue.Id, "Do read along."));
        Assert.Equal("Do read along.", ParlorProjector.Stage(s, T0).AiHost!.Line!.Text);

        var playing = Do(s, new BeginAnyway(T0, 1));
        Assert.Single(playing.Cues);
        Assert.Equal("Do read along.", ParlorProjector.Stage(playing, T0).AiHost!.Line!.Text); // until the first question

        // Picked something else: what was said about this one is not about the next.
        Assert.Empty(Do(s, new PickAnotherGame(T0, 1)).Cues);
    }

    [Fact]
    public void Ending_the_evening_puts_it_away()
    {
        var s = Do(Do(Evening(3), Pick(ParlorGames.BlendIn)), new EndEvening(T0));
        Assert.Null(s.Rules);
        Assert.Equal(ParlorPhase.Finished, s.Phase);
    }

    /// <summary>The quickest way to the end of a round: everybody but one leaves it, or the clock and the host run it out.</summary>
    private static ParlorState OverNow(ParlorState s)
    {
        for (var i = 0; i < 400 && !s.BetweenRounds; i++)
            s = s.Current switch
            {
                FlockRound { Stage: FlockStage.Answering } => Do(s, new CallTime(T0)) is var called ? Do(called, new ParlorTick(T0.AddMinutes(1))) : s,
                FlockRound { Stage: FlockStage.Sorting } r => Do(s, new CountFlocks(T0, r.Index)),
                FlockRound r => Do(s, new NextQuestion(T0, r.Index)),
                _ => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value)),
            };
        Assert.True(s.BetweenRounds);
        return s;
    }
}
