using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Ring for Service (#176): who was first, a question that stops where it was, and answers nobody else can read.</summary>
public class RingForServiceTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, PersonalDeck? deck = null, bool butler = false, RingStyle bells = RingStyle.FirstToRing)
    {
        var s = ParlorEngine.NewEvening(seed, ContentRating.Family, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        if (butler) s = Do(s, new UseAiHost(T0, On: true, Voice: false));
        return Do(s, new StartRound(T0, ParlorGames.RingForService.Id, pace, Bells: bells));
    }

    private static RingView View(ParlorState s) => ParlorProjector.Stage(s, T0).Ring!;
    private static RingBellView? Bell(ParlorState s, int player) => ParlorProjector.Player(s, Seat(player), T0).Bell;

    /// <summary>On to the next question, at a moment the tests can count from.</summary>
    private static ParlorState Ask(ParlorState s, DateTimeOffset? at = null) => Do(s, new GoOn(at ?? T0, null, s.Round, s.Ring!.Index));
    private static ParlorState Ring(ParlorState s, int player, DateTimeOffset? at = null) => Do(s, new RingBell(at ?? T0, Seat(player), s.Round, s.Ring!.Index, s.Ring.Tries.Count));
    private static ParlorState Answer(ParlorState s, bool right, DateTimeOffset? at = null)
    {
        var r = s.Ring!;
        return Do(s, new AnswerRing(at ?? T0, r.RangBy!.Value, s.Round, r.Index, right ? r.Now!.Right : RingForService.Left(r).First(i => i != r.Now!.Right)));
    }
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    private static List<int> Tips(ParlorState s) => View(s).Seats.Select(x => x.Tips).ToList();

    // ------------------------------------------------------------------ everyone answers (#186)

    private static ParlorState Everyone(int players, Pace pace = Pace.Normal) => Ask(Started(players, pace, bells: RingStyle.Everyone));

    /// <summary>So many seconds after the answers went up.</summary>
    private static ParlorState Pick(ParlorState s, int player, bool right, double seconds, int? ms = null)
    {
        var q = s.Ring!.Now!;
        return Do(s, new AnswerRing(RingForService.OpensAt(s.Ring).AddSeconds(seconds), Seat(player), s.Round, s.Ring.Index, right ? q.Right : (q.Right + 1) % 4, ms));
    }

    [Fact]
    public void Everyone_answers_and_the_fastest_right_ones_get_the_most()
    {
        var s = Everyone(6);
        Assert.Equal(RingStyle.Everyone, Started(2, bells: default).Ring!.Style); // it's how it's played unless the host says otherwise
        var opens = T0 + s.Ring!.Now!.Words * RingForService.PerWord + TimeSpan.FromSeconds(0.5);
        Assert.Equal((s.Ring.Now.Text, opens, opens.AddSeconds(12)), (View(s).Question, View(s).OpensAt!.Value, View(s).Deadline!.Value));
        for (var i = 0; i < 6; i++) Assert.Equal(View(s).Answers.Select(a => a.Text), Bell(s, i)!.Choices.Select(c => c.Text));
        Assert.Equal(4, View(s).Answers.Count);

        // Nobody gets ahead by tapping before the question could be read, and there's no bell to hit.
        Assert.Same(s, Pick(s, 0, right: true, seconds: -2));
        Assert.Same(s, Ring(s, 0));
        Assert.Same(s, Do(s, new PassQuestion(T0, Seat(0), 1, 0)));

        s = Pick(Pick(Pick(Pick(Pick(s, 3, false, 0.8), 1, true, 2), 0, true, 4), 2, true, 4.5), 4, true, 6);
        Assert.Equal([true, true, true, true, true, false], View(s).Seats.Select(x => x.Out));
        Assert.Equal([0, 0, 0, 0, 0, 0], Tips(s)); // not before everyone has
        Assert.Same(s, Pick(s, 3, true, 7)); // the first one stands
        Assert.Equal((0, (int?)null), (Bell(s, 3)!.Choices.Count, Bell(s, 5)!.Picked));
        Assert.Equal((s.Ring!.Now!.Right + 1) % 4, Bell(s, 3)!.Picked);

        s = Pick(s, 5, false, 9);
        Assert.Equal((RingStage.Told, "Player 2"), (View(s).Stage, View(s).GotByName));
        Assert.Equal([2, 3, 1, 0, 1, 0], Tips(s));
        var right = View(s).Answers.Single(a => a.Right == true);
        Assert.Equal([("Player 2", 2000, 3), ("Player 1", 4000, 2), ("Player 3", 4500, 1), ("Player 5", 6000, 1)], right.Picks.Select(p => (p.Name, p.Ms, p.Tips)));
        Assert.Equal(["Player 4", "Player 6"], View(s).Answers.Where(a => a.Right == false).SelectMany(a => a.Picks).Select(p => p.Name));
        Assert.Equal(View(s).Answer, right.Text);

        // A new question, and nothing left over from the last one.
        var next = Ask(s);
        Assert.All(View(next).Seats, x => Assert.False(x.Out));
        Assert.All(View(next).Answers, a => Assert.Equal((null, 0), (a.Right, a.Picks.Count)));
        Assert.Null(View(next).Answer);
    }

    [Fact]
    public void A_phone_far_away_says_how_long_its_player_took_and_is_believed_within_reason()
    {
        var s = Everyone(3);
        // Half a second of their three was the connection. Player 1 was first here, and wasn't the fastest.
        s = Pick(Pick(s, 0, true, 2.8, ms: 2800), 1, true, 3, ms: 2500);
        // And nobody took no time at all.
        s = Pick(s, 2, true, 5, ms: 0);
        Assert.Equal([("Player 2", 2500), ("Player 1", 2800), ("Player 3", 4000)], View(s).Answers.Single(a => a.Right == true).Picks.Select(p => (p.Name, p.Ms)));
        Assert.Equal([2, 3, 1], Tips(s));
        // Nor longer than it was, or before the answers were up.
        var odd = Pick(Pick(Pick(Ask(s), 0, true, 1, ms: 90_000), 1, true, -0.2, ms: -5), 2, false, 2, ms: int.MinValue);
        Assert.Equal([0, 1000], View(odd).Answers.Single(a => a.Right == true).Picks.Select(p => p.Ms));
    }

    [Fact]
    public void When_the_time_is_up_it_is_told_to_everyone_and_nobody_waits_for_somebody_who_has_gone()
    {
        var s = TimeUp(Pick(Everyone(3), 1, true, 2));
        Assert.Equal((RingStage.Told, "Player 2"), (View(s).Stage, View(s).GotByName));
        Assert.Equal([0, 3, 0], Tips(s));
        s = TimeUp(Ask(s));
        Assert.Equal((RingStage.Told, (string?)null), (View(s).Stage, View(s).GotByName));

        s = Pick(Pick(Ask(s), 0, true, 1), 1, true, 2);
        Assert.Equal(RingStage.Asking, View(s).Stage);
        Assert.Equal(RingStage.Told, View(Do(s, new RemoveParlorPlayer(T0, Seat(2)))).Stage);
        // Somebody who had answered, and isn't there any more, takes nothing from the others.
        var gone = Pick(Do(s, new RemoveParlorPlayer(T0, Seat(0))), 2, true, 3);
        Assert.Equal([6, 2], Tips(gone));
    }

    [Fact]
    public void Until_its_told_no_screen_says_who_is_right_or_what_anyone_picked()
    {
        var s = Everyone(4);
        var some = Pick(Pick(s, 0, right: true, 1), 1, right: false, 2);
        foreach (var now in new[] { s, some })
        {
            var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(now));
            foreach (var q in other.Ring!.Questions) (q.Right, q.Note) = ((q.Right + 1) % 4, "Another note");
            Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(now, T0)), GameJson.Serialize(ParlorProjector.Stage(other, T0)));
            foreach (var p in now.Players) Assert.Equal(GameJson.Serialize(ParlorProjector.Player(now, p.SeatId, T0)), GameJson.Serialize(ParlorProjector.Player(other, p.SeatId, T0)));
        }
        // What they picked is on their own phone only.
        var changed = GameJson.Deserialize<ParlorState>(GameJson.Serialize(some));
        changed.Ring!.Picks[0] = changed.Ring.Picks[0] with { Choice = (changed.Ring.Picks[0].Choice + 1) % 4, Ms = 9 };
        Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(some, T0)), GameJson.Serialize(ParlorProjector.Stage(changed, T0)));
        for (var i = 0; i < 4; i++)
            Assert.Equal(i != 0, GameJson.Serialize(ParlorProjector.Player(some, Seat(i), T0)) == GameJson.Serialize(ParlorProjector.Player(changed, Seat(i), T0)));
    }

    [Fact]
    public void The_recap_tells_who_was_quickest_when_everyone_answers()
    {
        var s = Pick(Pick(Everyone(2), 0, true, 3.24), 1, true, 4);
        var question = s.Ring!.Now!.Text;
        s = Pick(Pick(Ask(s), 0, false, 1), 1, true, 6);
        while (!s.Ring!.IsOver) s = s.Ring.Stage == RingStage.Told ? Ask(s) : TimeUp(s);
        Assert.Equal(["Player 2 collected the most tips: 5.", $"Player 1 took 3.2 seconds to get “{question}”"], Assert.Single(s.Notes).Moments.Select(m => m.Text));
    }

    [Fact]
    public void The_butler_explains_the_way_its_being_played()
    {
        var facts = new[] { RingStyle.Everyone, RingStyle.FirstToRing }.Select(x => string.Join(" ", Assert.Single(Started(2, butler: true, bells: x).Cues).Facts)).ToList();
        Assert.Contains("everybody picks an answer", facts[0]);
        Assert.Contains("the first to ring answers it", facts[1]);
    }

    // ------------------------------------------------------------------ the first to ring: a question

    [Fact]
    public void Ten_questions_come_by_themselves_and_the_most_tips_win()
    {
        var s = Started(3);
        Assert.Equal((RingStage.Ready, -1, 10, (string?)null), (View(s).Stage, View(s).Number, View(s).Count, View(s).Question));
        var asked = new List<string>();
        for (var i = 0; i < RingForService.QuestionsPerRound; i++)
        {
            s = TimeUp(s);
            Assert.Equal((RingStage.Asking, i), (View(s).Stage, View(s).Number));
            asked.Add(View(s).Question!);
            s = i switch
            {
                < 4 => Answer(Ring(s, 0), right: true),
                < 6 => Answer(Ring(s, 1), right: true),
                _ => TimeUp(s), // nobody knows it
            };
            Assert.Equal(RingStage.Told, View(s).Stage);
            Assert.Equal(s.Ring!.Now!.Answers[s.Ring.Now.Right], View(s).Answer);
            Assert.Equal(i < 4 ? "Player 1" : i < 6 ? "Player 2" : null, View(s).GotByName);
        }
        s = TimeUp(s);
        Assert.Equal((RingStage.Scores, true), (View(s).Stage, s.BetweenRounds));
        Assert.Equal(10, asked.Distinct().Count());
        Assert.Equal([8, 4, 0], Tips(s));
        // Places, like the other games. Nothing for nothing.
        Assert.Equal([3, 2, 0], s.Players.Select(p => p.Score));
        Assert.Equal([3, 2, 0], View(s).Seats.Select(x => x.Points!.Value));
        Assert.Null(ParlorEngine.NextDueAt(s));
        Assert.Null(Bell(s, 0));
    }

    [Fact]
    public void A_ring_stops_the_question_where_it_was()
    {
        var s = Ask(Started(3));
        var (whole, words) = (s.Ring!.Now!.Text, s.Ring.Now.Words);
        Assert.Equal((whole, false, T0), (View(s).Question, View(s).Cut, View(s).AskedAt!.Value));
        Assert.Equal(T0 + words * RingForService.PerWord + TimeSpan.FromSeconds(12), View(s).Deadline);

        // Two and a bit words' time later, three words are up.
        var rung = Ring(s, 1, T0 + 2.5 * RingForService.PerWord);
        Assert.Equal((RingStage.Answering, true, string.Join(' ', whole.Split(' ').Take(3))), (View(rung).Stage, View(rung).Cut, View(rung).Question));
        Assert.Equal(((Guid?)Seat(1), (DateTimeOffset?)null), (View(rung).RangBy, View(rung).AskedAt));
        // No screen has the rest of it, the ringer's included.
        for (var i = 0; i < 3; i++) Assert.DoesNotContain(string.Join(' ', whole.Split(' ').Skip(2)), GameJson.Serialize(ParlorProjector.Player(rung, Seat(i), T0)));

        // Wrong: the others get all of it, at once.
        var open = Answer(rung, right: false, T0.AddSeconds(5));
        Assert.Equal((RingStage.Asking, whole, false, (DateTimeOffset?)null), (View(open).Stage, View(open).Question, View(open).Cut, View(open).AskedAt));
        Assert.Equal(T0.AddSeconds(5 + 12), View(open).Deadline);
        Assert.Equal("Player 2", Assert.Single(View(open).Tries).Name);
        Assert.False(View(Ring(open, 0, T0.AddSeconds(5))).Cut);

        // Anyone who waits for the end hears the end.
        Assert.False(View(Ring(s, 1, T0 + words * RingForService.PerWord)).Cut);
    }

    [Fact]
    public void Only_the_first_ring_counts_and_a_late_one_is_not_for_the_next_chance()
    {
        var s = Ask(Started(4));
        var rung = Ring(s, 2);
        Assert.Same(rung, Ring(rung, 0)); // a moment later
        var open = Answer(rung, right: false);
        // This one left its phone before anybody had answered.
        Assert.Same(open, Do(open, new RingBell(T0, Seat(0), 1, 0, Try: 0)));
        Assert.Same(open, Ring(open, 2)); // one try each
        Assert.False(Bell(open, 2)!.CanRing);
        Assert.True(Bell(open, 0)!.CanRing);
        Assert.Equal(Seat(0), View(Ring(open, 0)).RangBy);
        // Nor does a ring for the last question count for this one.
        var next = Ask(Answer(Ring(open, 0), right: true));
        Assert.Same(next, Do(next, new RingBell(T0, Seat(1), 1, 0, 0)));
    }

    [Fact]
    public void Time_runs_out_on_the_server_and_a_tap_made_in_time_still_counts()
    {
        var s = Ask(Started(3));
        var end = View(s).Deadline!.Value;
        Assert.Equal(end.AddSeconds(1), ParlorEngine.NextDueAt(s));
        Assert.Equal(RingStage.Answering, View(Ring(s, 0, end.AddSeconds(0.5))).Stage);
        Assert.Same(s, Ring(s, 0, end.AddSeconds(1)));

        // Ringing and then saying nothing is a wrong answer.
        var rung = TimeUp(Ring(Ask(Answer(Ring(s, 0), right: true)), 0));
        Assert.Equal((RingStage.Asking, 1), (View(rung).Stage, Tips(rung)[0]));
        Assert.Equal(new RingTryView("Player 1", null), Assert.Single(View(rung).Tries));
        Assert.Equal(4, Bell(Ring(rung, 1), 1)!.Choices.Count); // it told nobody anything
    }

    // ------------------------------------------------------------------ the answers

    [Fact]
    public void Wrong_costs_a_tip_but_never_more_than_you_have()
    {
        var s = Answer(Ring(Ask(Started(3)), 0), right: false);
        Assert.Equal([0, 0, 0], Tips(s));
        s = Answer(Ring(s, 1), right: true);
        Assert.Equal([0, 2, 0], Tips(s));
        s = Answer(Ring(Ask(s), 1), right: false);
        Assert.Equal([0, 1, 0], Tips(s));
    }

    [Fact]
    public void What_it_is_not_is_taken_off_the_list_and_the_last_one_left_is_not_a_gift()
    {
        var s = Ask(Started(6));
        for (var i = 0; i < 3; i++)
        {
            s = Ring(s, i);
            Assert.Equal(4 - i, Bell(s, i)!.Choices.Count);
            Assert.DoesNotContain(Bell(s, i)!.Choices, c => View(s).Tries.Any(t => t.Answer == c.Text));
            Assert.Throws<GameRuleException>(() => Do(s, new AnswerRing(T0, Seat(i), 1, 0, 9)));
            s = Answer(s, right: false);
        }
        Assert.Equal((RingStage.Told, (Guid?)null, 3), (View(s).Stage, View(s).GotBy, View(s).Tries.Count));
    }

    [Fact]
    public void When_nobody_is_left_to_ring_the_tv_tells()
    {
        // With two, the other one still gets their chance; after that there's nobody.
        var s = Answer(Ring(Ask(Started(2)), 0), right: false);
        Assert.Equal(RingStage.Asking, View(s).Stage);
        Assert.Equal(RingStage.Told, View(Answer(Ring(s, 1), right: false)).Stage);
        // Not knowing it counts as having had it.
        s = Do(s, new PassQuestion(T0, Seat(1), 1, 0));
        Assert.Equal((RingStage.Told, (string?)null), (View(s).Stage, View(s).GotByName));
        Assert.Equal([0, 0], Tips(s)); // and it's free

        s = Ask(s);
        var passed = Do(s, new PassQuestion(T0, Seat(0), 1, 1));
        Assert.Equal([true, false], View(passed).Seats.Select(x => x.Out));
        Assert.Same(passed, Ring(passed, 0));
        Assert.Same(passed, Do(passed, new PassQuestion(T0, Seat(0), 1, 1)));
        Assert.Equal([false, false], View(Ask(Do(passed, new PassQuestion(T0, Seat(1), 1, 1)))).Seats.Select(x => x.Out)); // a new question, a new chance
    }

    /// <summary>Would any screen look different had the right answer been another one? Until it's told, none may.</summary>
    [Fact]
    public void No_screen_says_which_answer_is_right_before_its_told()
    {
        var late = Guid.NewGuid();
        var s = Do(Ask(Started(4)), new AddParlorPlayer(T0, late, "Late", false, false));
        var rung = Ring(s, 1);
        var again = Ring(Answer(rung, right: false), 2);
        foreach (var now in new[] { s, rung, again, Answer(again, right: false) })
        {
            var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(now));
            foreach (var q in other.Ring!.Questions) (q.Right, q.Note) = ((q.Right + 1) % 4, "Another note");
            Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(now, T0)), GameJson.Serialize(ParlorProjector.Stage(other, T0)));
            foreach (var p in now.Players) Assert.Equal(GameJson.Serialize(ParlorProjector.Player(now, p.SeatId, T0)), GameJson.Serialize(ParlorProjector.Player(other, p.SeatId, T0)));
        }
        // What there is to choose from is on one phone only, and the questions to come on none.
        for (var i = 0; i < 4; i++) Assert.Equal(i == 1, Bell(rung, i)!.Choices.Count > 0);
        Assert.Null(ParlorProjector.Player(rung, late, T0).Bell);
        Assert.Contains("next round", Assert.Throws<GameRuleException>(() => Do(s, new RingBell(T0, late, 1, 0, 0))).Message);
        Assert.Equal(1, Decks.RingForService.Family.Count(q => GameJson.Serialize(ParlorProjector.Player(s, Seat(0), T0)).Contains(q.Question)));
    }

    [Fact]
    public void The_right_answer_is_not_always_in_the_same_place()
    {
        var places = Enumerable.Range(1, 8).SelectMany(seed => Started(2, seed: seed).Ring!.Questions).GroupBy(q => q.Right).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(4, places.Count);
        Assert.All(places.Values, n => Assert.InRange(n, 8, 40));
    }

    // ------------------------------------------------------------------ the clock, and who goes on

    [Fact]
    public void With_a_clock_only_the_host_can_go_on_early_and_without_one_anybody_can()
    {
        var s = Started(2);
        Assert.Throws<GameRuleException>(() => Do(s, new GoOn(T0, Seat(0), 1, -1)));
        Assert.False(Bell(s, 0)!.CanGoOn);
        var asked = Ask(s);
        Assert.Equal(0, View(asked).Number);
        Assert.Same(asked, Do(asked, new GoOn(T0, null, 1, -1))); // tapped twice

        s = Started(2, Pace.NoClock);
        Assert.Null(View(s).Deadline);
        Assert.True(Bell(s, 1)!.CanGoOn);
        s = Do(s, new GoOn(T0, Seat(1), 1, -1));
        Assert.Equal((RingStage.Asking, (DateTimeOffset?)null), (View(s).Stage, View(s).Deadline));
        Assert.False(Bell(s, 1)!.CanGoOn);
        s = Ring(s, 0, T0.AddHours(1));
        Assert.Null(View(s).Deadline);
        // The host can still say that nobody knows it.
        s = TimeUp(Do(Ask(Answer(s, right: true)), new CallTime(T0)));
        Assert.Equal((RingStage.Told, 1, (Guid?)null), (View(s).Stage, View(s).Number, View(s).GotBy));
    }

    [Fact]
    public void The_butler_gets_a_moment_to_open_and_is_quiet_once_the_questions_begin()
    {
        var (without, with) = (Started(2), Started(2, butler: true));
        Assert.Equal(View(without).Deadline!.Value.AddSeconds(10), View(with).Deadline);
        var cue = Assert.Single(with.Cues);
        Assert.True(EveningHost.Fits(with, cue));
        Assert.False(EveningHost.Fits(Ask(with), cue));
        Assert.DoesNotContain(with.Ring!.Questions, q => cue.Facts.Any(f => f.Contains(q.Text)));
    }

    // ------------------------------------------------------------------ people leaving, the recap, the deck

    [Fact]
    public void When_someone_leaves_the_others_play_on()
    {
        // The one who rang: the bells open again, and it isn't anybody's wrong answer.
        var s = Do(Ring(Ask(Started(4)), 3), new RemoveParlorPlayer(T0, Seat(3)));
        Assert.Equal((RingStage.Asking, 0, 3), (View(s).Stage, View(s).Tries.Count, View(s).Seats.Count));
        // The last one who could still ring.
        s = Answer(Ring(Answer(Ring(s, 0), right: false), 1), right: false);
        Assert.Equal(RingStage.Asking, View(s).Stage);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(2)));
        Assert.Equal(RingStage.Told, View(s).Stage);
        Assert.Equal(["Player 1", "Player 2"], View(s).Tries.Select(t => t.Name));
        // And one alone has nobody to ring against.
        s = Answer(Ring(Ask(s), 0), right: true);
        s = Do(s, new RemoveParlorPlayer(T0, Seat(1)));
        Assert.Equal((RingStage.Scores, true, 3), (View(s).Stage, View(s).CutShort, s.Players[0].Score));
    }

    [Fact]
    public void The_recap_tells_the_tips_and_the_quickest_ring()
    {
        var s = Ask(Started(2));
        s = Answer(Ring(s, 0, T0 + s.Ring!.Now!.Words * RingForService.PerWord), right: true); // waited for the end: nothing to tell
        Assert.Null(s.Ring!.Quickest);
        s = Ask(s);
        s = Answer(Ring(s, 1, T0 + 1.5 * RingForService.PerWord), right: true);
        var question = s.Ring!.Now!;
        s = Ask(s);
        s = Answer(Ring(s, 0, T0 + 3.5 * RingForService.PerWord), right: true); // early, but not as early
        while (!s.Ring!.IsOver) s = s.Ring.Stage == RingStage.Told ? Ask(s) : TimeUp(s);
        var note = Assert.Single(s.Notes);
        Assert.Equal(["Player 1 collected the most tips: 4.", $"Player 2 needed only 2 of the {question.Words} words of “{question.Text}”"], note.Moments.Select(m => m.Text));
        Assert.Empty(s.Keepsakes);
    }

    [Fact]
    public void A_hosts_own_questions_come_first_and_every_deck_is_checked()
    {
        var own = new TriviaCard("What did Dad lose twice in Mexico?", "The car keys", ["His hat", "The map", "His temper"]);
        var s = Started(2, deck: new PersonalDeck { Title = "Mexico", RingForService = [own] });
        var dealt = s.Ring!.Questions.Single(q => q.Text == own.Question);
        Assert.Equal(("The car keys", 4), (dealt.Answers[dealt.Right], dealt.Answers.Distinct().Count()));

        Assert.Empty(Decks.RingForService.Problems());
        Assert.All(Decks.RingForService.Family.Concat(Decks.RingForService.Mature), q => Assert.InRange(q.Question.Length, 1, ParlorDecks.MaxCard));
        var bad = string.Join("\n", new TriviaDeck
        {
            Family = [new("Which wine?", "Red", ["White", "Reds"]), new("Which wine?", new string('x', 41), ["a", "b", "c"], new string('n', 141))],
            Mature = Decks.RingForService.Mature,
        }.Problems());
        foreach (var expected in new[] { "needs at least 80 questions, and has 2", "“Which wine?” is in the family deck twice", "needs 3 wrong answers, and has 2", "“Red” and “Reds”", "1–40 characters", "1–140 characters", "isn't right for a Family party" })
            Assert.Contains(expected, bad);
    }
}
