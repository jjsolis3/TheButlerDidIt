using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Slip-Up (#159): teams and turns, a clock that stands still for the buzzer, and who settles it.</summary>
public class SlipUpTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7)
    {
        var s = ParlorEngine.NewEvening(seed, ContentRating.Family);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}"), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.SlipUp.Id, pace));
    }

    private static SlipView View(ParlorState s) => ParlorProjector.Stage(s, T0).Slip!;
    private static SlipPartView? Part(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Part;
    private static List<Guid> In(ParlorState s, SlipRole role) => s.Slip!.Seats.Select(x => x.SeatId).Where(x => SlipUp.RoleOf(s.Slip, x) == role).ToList();
    private static Guid Describer(ParlorState s) => In(s, SlipRole.Describer).Single();

    private static ParlorState Begin(ParlorState s, DateTimeOffset? at = null) => Do(s, new BeginTurn(at ?? T0, Describer(s), s.Round, s.Slip!.Turn));
    private static ParlorState Done(ParlorState s, bool guessed = true, DateTimeOffset? at = null) => Do(s, new PhraseDone(at ?? T0, Describer(s), s.Round, s.Slip!.Turn, s.Slip.Cards.Count, guessed));
    private static ParlorState Press(ParlorState s, DateTimeOffset? at = null, Guid? by = null) => Do(s, new Buzz(at ?? T0, by ?? In(s, SlipRole.Buzzer)[0], s.Round, s.Slip!.Turn, s.Slip.Cards.Count));
    private static ParlorState Settle(ParlorState s, bool slip, Guid? by = null, DateTimeOffset? at = null) => Do(s, new SettleBuzz(at ?? T0, by, s.Round, s.Slip!.Turn, s.Slip.Cards.Count, slip));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    private static int Score(ParlorState s, Guid seat) => s.FindPlayer(seat)!.Score;

    // ------------------------------------------------------------------ teams and turns

    [Theory]
    [InlineData(4, 2, 4)]
    [InlineData(5, 3, 6)]
    [InlineData(8, 4, 8)]
    [InlineData(12, 6, 12)]
    public void Two_teams_take_turns_until_everyone_has_described(int players, int biggest, int turns)
    {
        var s = Started(players);
        Assert.Equal([biggest, players - biggest], View(s).Sides.Select(x => x.Seats.Count));
        Assert.Equal((turns, true), (View(s).TurnCount, View(s).Sides.All(x => x.Team)));
        var (described, rules) = (new List<Guid>(), new List<string>());
        for (var i = 0; i < turns; i++)
        {
            var side = View(s).Sides[i % 2];
            Assert.Equal((i, SlipStage.Ready), (View(s).Turn, View(s).Stage));
            Assert.Contains(Describer(s), side.Seats.Select(x => x.SeatId));
            Assert.Equal(side.Seats.Count - 1, In(s, SlipRole.Guesser).Count);
            Assert.Equal(players - side.Seats.Count, In(s, SlipRole.Buzzer).Count);
            described.Add(Describer(s));
            rules.Add(View(s).Rule!);
            s = TimeUp(Begin(s));
        }
        Assert.Equal((SlipStage.Scores, true), (View(s).Stage, s.BetweenRounds));
        Assert.Equal(players, described.Distinct().Count());
        // Both teams by the same rule, then a new one.
        for (var i = 0; i < turns; i += 2) Assert.Equal(rules[i], rules[i + 1]);
        Assert.Equal(biggest, rules.Distinct().Count());
    }

    [Fact]
    public void Three_players_take_every_part_with_and_against_each_other()
    {
        var s = Started(3);
        Assert.Equal((3, false, 6), (View(s).Sides.Count, View(s).Sides.Any(x => x.Team), View(s).TurnCount));
        var turns = new List<(Guid, Guid, Guid)>();
        for (var i = 0; i < 6; i++)
        {
            turns.Add((Describer(s), In(s, SlipRole.Guesser).Single(), In(s, SlipRole.Buzzer).Single()));
            s = TimeUp(Begin(s));
        }
        Assert.Equal(6, turns.Distinct().Count()); // all six ways to share out three parts

        // A phrase is a point for both who got it there; a slip for the one who caught it.
        s = Begin(Do(s, new StartRound(T0, ParlorGames.SlipUp.Id, Pace.Normal)));
        var (describer, guesser, buzzer) = (Describer(s), In(s, SlipRole.Guesser)[0], In(s, SlipRole.Buzzer)[0]);
        s = Settle(Press(Done(Done(s))), slip: true);
        Assert.Equal([2, 2, 1], new[] { describer, guesser, buzzer }.Select(x => SlipUp.SideOf(s.Slip!, x)!.Points));
        Assert.Equal(6, Started(3).Slip!.Turns.Count(t => t.Guesser is not null));
    }

    // ------------------------------------------------------------------ who sees the phrase

    /// <summary>
    /// The guessers look at the TV and at each other's phones. Had the phrase been another one, would any of those be
    /// different? If not, it can't be read from them.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(7)]
    public void The_phrase_is_on_the_describers_and_the_buzzers_phones_only(int players)
    {
        var late = Guid.NewGuid();
        var s = Do(Done(Begin(Started(players))), new AddParlorPlayer(T0, late, "Late", false, false));
        foreach (var now in new[] { s, Press(s) })
        {
            var phrase = now.Slip!.Open!.Phrase;
            var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(now));
            other.Slip!.Open!.Phrase = "Something else";
            string Tv(ParlorState x) => GameJson.Serialize(ParlorProjector.Stage(x, T0));
            string Phone(ParlorState x, Guid seat) => GameJson.Serialize(ParlorProjector.Player(x, seat, T0));
            Assert.Equal(Tv(now), Tv(other));
            foreach (var seat in In(now, SlipRole.Guesser).Append(late)) Assert.Equal(Phone(now, seat), Phone(other, seat));
            Assert.All(In(now, SlipRole.Buzzer).Append(Describer(now)), seat => Assert.Equal(phrase, Part(now, seat)!.Phrase));
            Assert.Null(Part(now, late));
            Assert.Single(View(now).Cards); // the one before it is done with, and may be seen
        }
        // Between turns nobody has one yet, the next describer included.
        s = TimeUp(s);
        Assert.All(s.Slip!.Seats, x => Assert.Null(Part(s, x.SeatId)!.Phrase));
        Assert.Equal([SlipCardResult.Guessed, SlipCardResult.OutOfTime], View(s).Cards.Select(c => c.Result));
    }

    // ------------------------------------------------------------------ a turn

    [Fact]
    public void The_clock_waits_for_whoever_is_up_or_the_host()
    {
        var s = Started(4);
        Assert.Null(ParlorEngine.NextDueAt(s));
        Assert.Contains("your turn", Assert.Throws<GameRuleException>(() => Do(s, new BeginTurn(T0, In(s, SlipRole.Buzzer)[0], 1, 0))).Message);
        var begun = Begin(s);
        Assert.Equal((SlipStage.Talking, T0.AddSeconds(60), 1), (View(begun).Stage, View(begun).Deadline!.Value, View(begun).Card));
        Assert.Same(begun, Do(begun, new BeginTurn(T0, null, 1, 0))); // the host tapped too
        Assert.Equal(SlipStage.Talking, View(Do(s, new BeginTurn(T0, null, 1, 0))).Stage);

        // Calling time ends the turn; a tap made in time still counts, one after that doesn't.
        begun = Do(begun, new CallTime(T0.AddSeconds(20)));
        begun = Done(begun, at: T0.AddSeconds(20.5));
        Assert.Equal(1, View(begun).Sides[0].Points);
        Assert.Same(begun, Done(begun, at: T0.AddSeconds(21)));
        Assert.Equal(T0.AddSeconds(21), ParlorEngine.NextDueAt(begun)); // and the turn is over then, not four seconds later
        Assert.Equal((1, SlipStage.Ready), (View(TimeUp(begun)).Turn, View(TimeUp(begun)).Stage));
    }

    [Fact]
    public void Three_skips_a_turn_and_only_the_describer_moves_on()
    {
        var s = Begin(Started(4));
        Assert.Throws<GameRuleException>(() => Do(s, new PhraseDone(T0, In(s, SlipRole.Guesser)[0], 1, 0, 1, true)));
        for (var i = 3; i > 0; i--)
        {
            Assert.Equal(i, Part(s, Describer(s))!.SkipsLeft);
            s = Done(s, guessed: false);
        }
        Assert.Contains("No skips left", Assert.Throws<GameRuleException>(() => Done(s, guessed: false)).Message);
        Assert.Equal((0, 4), (View(s).Sides.Sum(x => x.Points), View(s).Card));
        Assert.Equal(3, Part(Begin(TimeUp(s)), Describer(TimeUp(s)))!.SkipsLeft); // a new turn, new skips
    }

    [Fact]
    public void Without_a_clock_a_turn_is_five_phrases()
    {
        var s = Begin(Started(4, Pace.NoClock));
        s = Settle(Press(Done(Done(s), guessed: false)), slip: false); // a false alarm isn't a phrase
        Assert.Null(View(s).Deadline);
        s = Done(Settle(Press(Done(s)), slip: true));
        Assert.Equal((1, SlipStage.Ready, 5), (View(s).Turn, View(s).Stage, View(s).Cards.Count));
        Assert.Equal([3, 1], View(s).Sides.Select(x => x.Points));
    }

    // ------------------------------------------------------------------ the buzzer

    [Fact]
    public void The_first_buzz_stops_the_clock_and_a_slip_is_their_point()
    {
        var s = Begin(Started(6));
        Assert.Contains("the buzzer", Assert.Throws<GameRuleException>(() => Press(s, by: In(s, SlipRole.Guesser)[0])).Message);
        var (first, second) = (In(s, SlipRole.Buzzer)[0], In(s, SlipRole.Buzzer)[1]);
        s = Press(s, T0.AddSeconds(18), first);
        Assert.Equal((SlipStage.Buzzed, 42, (DateTimeOffset?)null, first), (View(s).Stage, View(s).PausedSeconds!.Value, View(s).Deadline, View(s).BuzzedBy!.SeatId));
        Assert.Null(ParlorEngine.NextDueAt(s)); // it waits as long as they argue
        Assert.Same(s, Press(s, T0.AddSeconds(18), second));
        Assert.Same(s, Done(s));

        s = Settle(s, slip: true, at: T0.AddMinutes(5));
        Assert.Equal((SlipStage.Talking, T0.AddMinutes(5).AddSeconds(42), 2), (View(s).Stage, View(s).Deadline!.Value, View(s).Card));
        Assert.Equal([0, 1], View(s).Sides.Select(x => x.Points));
        Assert.Equal(SlipCardResult.Slipped, View(s).Cards.Single().Result);
        Assert.Same(s, Do(s, new SettleBuzz(T0, null, 1, 0, 1, true))); // settled already
        Assert.Same(s, Do(s, new Buzz(T0, second, 1, 0, 1))); // a buzz about the phrase before isn't about this one
    }

    [Fact]
    public void A_false_alarm_gives_the_describer_five_seconds_more_on_the_same_phrase()
    {
        var s = Begin(Started(4));
        var phrase = Part(s, Describer(s))!.Phrase;
        s = Settle(Press(s, T0.AddSeconds(10)), slip: false, at: T0.AddSeconds(30));
        Assert.Equal((T0.AddSeconds(30 + 50 + 5), phrase, 1), (View(s).Deadline!.Value, Part(s, Describer(s))!.Phrase, View(s).Card));
        Assert.Equal(0, View(s).Sides.Sum(x => x.Points));
        // Just after the bell, but before the tick: nothing was left, so they get the five seconds only.
        s = Press(s, T0.AddSeconds(85.5));
        Assert.Equal(0, View(s).PausedSeconds);
        Assert.Equal(T0.AddSeconds(95), View(Settle(s, slip: false, at: T0.AddSeconds(90))).Deadline);
    }

    [Fact]
    public void You_can_rule_against_yourself_and_the_host_settles_the_rest()
    {
        var s = Press(Begin(Started(6)));
        var (describer, buzzed, other, guesser) = (Describer(s), In(s, SlipRole.Buzzer)[0], In(s, SlipRole.Buzzer)[1], In(s, SlipRole.Guesser)[0]);
        foreach (var (seat, slip) in new[] { (describer, false), (buzzed, true), (other, true), (other, false), (guesser, true), (guesser, false) })
            Assert.Throws<GameRuleException>(() => Settle(s, slip, seat));
        foreach (var (seat, slip) in new (Guid?, bool)[] { (describer, true), (buzzed, false), (null, true), (null, false) })
            Assert.Equal((SlipStage.Talking, slip ? 2 : 1), (View(Settle(s, slip, seat)).Stage, View(Settle(s, slip, seat)).Card));
    }

    // ------------------------------------------------------------------ the scores, and people leaving

    [Fact]
    public void The_winners_take_three_points_each_and_the_others_one_if_they_scored()
    {
        var s = Done(Done(Begin(Started(5))));
        s = Done(Begin(TimeUp(s)));
        while (!s.Slip!.IsOver) s = s.Slip.Stage == SlipStage.Ready ? Begin(s) : TimeUp(s);
        Assert.Equal([2, 1], View(s).Sides.Select(x => x.Points));
        foreach (var (i, points) in new[] { (0, 3), (1, 1) })
            Assert.All(View(s).Sides[i].Seats, x => Assert.Equal((points, points), (x.Points!.Value, Score(s, x.SeatId))));
        Assert.Equal(((string?)null, (SlipPersonView?)null), (View(s).Rule, View(s).Describer));
        Assert.Null(Part(s, s.Players[0].SeatId));

        // Level: both win. Nothing at all: nobody does.
        s = Done(Begin(TimeUp(Done(Begin(Started(4))))));
        while (!s.Slip!.IsOver) s = s.Slip.Stage == SlipStage.Ready ? Begin(s) : TimeUp(s);
        Assert.All(s.Players, p => Assert.Equal(3, p.Score));
        s = Started(4);
        while (!s.Slip!.IsOver) s = s.Slip.Stage == SlipStage.Ready ? Begin(s) : TimeUp(s);
        Assert.All(s.Players, p => Assert.Equal(0, p.Score));
    }

    [Fact]
    public void When_someone_leaves_their_team_keeps_its_turns()
    {
        var s = Started(6);
        var (up, team) = (Describer(s), View(s).Sides[0].Seats.Select(x => x.SeatId).ToList());
        // Before their turn: a teammate takes it.
        var ready = Do(s, new RemoveParlorPlayer(T0, up));
        Assert.Equal((0, SlipStage.Ready, 6), (View(ready).Turn, View(ready).Stage, View(ready).TurnCount));
        Assert.Contains(Describer(ready), team.Where(x => x != up));

        // In the middle of it: that turn is over, and what they had counts.
        foreach (var buzzed in new[] { false, true })
        {
            var talking = Done(Begin(s));
            if (buzzed) talking = Press(talking);
            talking = Do(talking, new RemoveParlorPlayer(T0, up));
            Assert.Equal((1, SlipStage.Ready, 1), (View(talking).Turn, View(talking).Stage, View(talking).Sides[0].Points));
            Assert.Null(View(talking).CardsBy);
            while (!talking.Slip!.IsOver) talking = talking.Slip.Stage == SlipStage.Ready ? Begin(talking) : TimeUp(talking);
            Assert.False(View(talking).CutShort);
        }

        // Whoever buzzed: the clock goes on from where it stood.
        var gone = Press(Begin(s), T0.AddSeconds(20));
        gone = Do(gone, new RemoveParlorPlayer(T0.AddSeconds(60), View(gone).BuzzedBy!.SeatId));
        Assert.Equal((SlipStage.Talking, T0.AddSeconds(100)), (View(gone).Stage, View(gone).Deadline!.Value));
        // Somebody else: nothing stops.
        var on = Do(Press(Begin(s)), new RemoveParlorPlayer(T0, In(s, SlipRole.Guesser)[0]));
        Assert.Equal(SlipStage.Buzzed, View(on).Stage);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void Too_few_to_play_on_ends_the_round_with_the_points_so_far(int players)
    {
        foreach (var stage in new[] { SlipStage.Ready, SlipStage.Talking, SlipStage.Buzzed })
            foreach (var role in Enum.GetValues<SlipRole>())
            {
                var s = TimeUp(Done(Begin(Started(players))));
                var winners = s.Slip!.Sides.Where(x => x.Points == 1).SelectMany(x => x.Seats).ToList();
                if (stage != SlipStage.Ready) s = Begin(s);
                if (stage == SlipStage.Buzzed) s = Press(s);
                var leaves = In(s, role)[0];
                s = Do(s, new RemoveParlorPlayer(T0, leaves));
                Assert.Equal((SlipStage.Scores, true, true), (View(s).Stage, View(s).CutShort, s.BetweenRounds));
                Assert.All(s.Players, p => Assert.Equal(winners.Contains(p.SeatId) ? 3 : 0, p.Score));
                Assert.Null(ParlorEngine.NextDueAt(s));
                Assert.NotNull(ParlorProjector.Player(s, s.Players[0].SeatId, T0));
            }
    }

    // ------------------------------------------------------------------ the deck

    [Fact]
    public void Phrases_do_not_come_back_until_the_deck_is_empty_and_a_reloaded_game_draws_the_same()
    {
        var s = Begin(Started(4));
        var drawn = new List<string>();
        for (var i = 0; i < Decks.SlipUp.Family.Count; i++)
        {
            drawn.Add(Part(s, Describer(s))!.Phrase!);
            var again = Done(GameJson.Deserialize<ParlorState>(GameJson.Serialize(s)));
            s = Done(s);
            Assert.Equal(GameJson.Serialize(s), GameJson.Serialize(again));
        }
        Assert.Equal(Decks.SlipUp.Family.Order(), drawn.Order());
        Assert.NotNull(Part(s, Describer(s))!.Phrase); // and then it starts again

        Assert.Empty(Decks.Problems());
        var bad = string.Join("\n", new SlipDeck { Family = ["Beer"], Mature = [.. Decks.SlipUp.Mature, "first date"], Rules = [new string('x', 51)] }.Problems());
        foreach (var expected in new[] { "the family deck needs at least 100", "the rules deck needs at least 20", "twice", "1–50 characters", "isn't right for a Family party" })
            Assert.Contains(expected, bad);
    }
}
