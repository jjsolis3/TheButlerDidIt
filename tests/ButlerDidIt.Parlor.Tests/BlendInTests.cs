using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Blend In (#158): clues in turn, the vote, the impostor's last try, and above all who may know what.</summary>
public class BlendInTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, ContentRating rating = ContentRating.Family)
    {
        var s = ParlorEngine.NewEvening(seed, rating);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}"), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, ParlorGames.BlendIn.Id, pace));
    }

    private static BlendView View(ParlorState s) => ParlorProjector.Stage(s, T0).Blend!;
    private static BlendCardView Card(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).Card!;
    private static string Tv(ParlorState s) => GameJson.Serialize(ParlorProjector.Stage(s, T0));
    private static string Phone(ParlorState s, Guid seat) => GameJson.Serialize(ParlorProjector.Player(s, seat, T0));
    private static List<Guid> Others(ParlorState s) => s.Blend!.Seats.Select(x => x.SeatId).Where(x => x != s.Blend.Impostor).ToList();

    private static ParlorState Clue(ParlorState s, string text) => Do(s, new GiveClue(T0, s.Blend!.Speaker!.Value, s.Round, s.Blend.Turn, text));

    private static ParlorState AllClues(ParlorState s)
    {
        while (s.Blend!.Stage == BlendStage.Clues) s = Clue(s, $"clue{(char)('a' + s.Blend.Turn)}{(char)('a' + s.Blend.Turn)}");
        return s;
    }

    private static ParlorState Vote(ParlorState s, Guid from, Guid to) => Do(s, new CastVote(T0, from, s.Round, to));

    /// <summary>Everyone votes: the given number of others for the impostor, everyone else for the first of the others (who votes for the impostor).</summary>
    private static ParlorState Votes(ParlorState s, int forImpostor)
    {
        var (impostor, others) = (s.Blend!.Impostor, Others(s));
        foreach (var (i, seat) in others.Index()) s = Vote(s, seat, i < forImpostor ? impostor : others[i == 0 ? 1 : 0]);
        return Vote(s, impostor, others[0]);
    }

    private static int Score(ParlorState s, Guid seat) => s.FindPlayer(seat)!.Score;

    // ------------------------------------------------------------------ who may know what

    /// <summary>The same evening, had another word been the secret, or someone else the impostor.</summary>
    private static ParlorState Had(ParlorState s, string? secret = null, Guid? impostor = null)
    {
        var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        if (secret is not null) other.Blend!.Secret = secret;
        if (impostor is { } seat) other.Blend!.Impostor = seat;
        return other;
    }

    /// <summary>
    /// The word is on the board for all to see, so searching a screen for it proves nothing. Instead: had the secret been
    /// another, would this screen be any different? If not, nobody can read the secret from it, however they look.
    /// </summary>
    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(11)] // and a latecomer makes a full table
    public void No_screen_depends_on_a_secret_it_should_not_know(int players)
    {
        var s = Started(players);
        var late = Guid.NewGuid();
        s = Do(s, new AddParlorPlayer(T0, late, "Late", false, false));
        while (s.Blend!.Stage is BlendStage.Clues or BlendStage.Voting)
        {
            Check(s);
            if (s.Blend.Stage == BlendStage.Clues) { s = AllCluesStep(s); continue; }
            var next = s.Blend.Seats.Select(x => x.SeatId).First(x => !s.Blend.Votes.ContainsKey(x));
            s = Vote(s, next, next == s.Blend.Impostor ? Others(s)[0] : s.Blend.Impostor);
        }

        // Caught: now everyone may know who it was, and the impostor still mustn't know the word. The TV is in front of them.
        Assert.Equal(BlendStage.Guessing, s.Blend.Stage);
        foreach (var word in s.Blend.Words)
        {
            Assert.Equal(Tv(s), Tv(Had(s, secret: word)));
            Assert.Equal(Phone(s, s.Blend.Impostor), Phone(Had(s, secret: word), s.Blend.Impostor));
        }

        ParlorState AllCluesStep(ParlorState x) => Clue(x, $"clue{(char)('a' + x.Blend!.Turn)}{(char)('a' + x.Blend.Turn)}");

        void Check(ParlorState now)
        {
            var (impostor, others) = (now.Blend!.Impostor, Others(now));
            foreach (var word in now.Blend.Words)
            {
                var other = Had(now, secret: word);
                Assert.Equal(Tv(now), Tv(other));
                Assert.Equal(Phone(now, impostor), Phone(other, impostor));
                Assert.Equal(Phone(now, late), Phone(other, late));
            }
            foreach (var someoneElse in others)
            {
                var other = Had(now, impostor: someoneElse);
                Assert.Equal(Tv(now), Tv(other));
                Assert.Equal(Phone(now, late), Phone(other, late));
                // Knowing the word says you aren't the impostor, and nothing about who is.
                foreach (var seat in others.Where(x => x != someoneElse)) Assert.Equal(Phone(now, seat), Phone(other, seat));
            }
            Assert.Equal((true, null), (Card(now, impostor).Impostor, Card(now, impostor).Word));
            Assert.All(others, seat => Assert.Equal((false, now.Blend.Secret), (Card(now, seat).Impostor, Card(now, seat).Word)));
            Assert.Null(ParlorProjector.Player(now, late, T0).Card);
            Assert.Null(View(now).Result);
        }
    }

    [Fact]
    public void A_vote_is_on_nobody_elses_screen_until_they_are_all_in()
    {
        var s = AllClues(Started(4));
        var (a, b) = (Others(s)[0], Others(s)[1]);
        var before = s;
        s = Vote(s, a, b);
        Assert.Equal(b, Card(s, a).Vote);
        // Had they voted for someone else, every other screen would be the same.
        var other = Vote(before, a, s.Blend!.Impostor);
        Assert.Equal(Tv(s), Tv(other));
        foreach (var seat in s.Blend.Seats.Select(x => x.SeatId).Where(x => x != a)) Assert.Equal(Phone(s, seat), Phone(other, seat));
        Assert.Equal([a], View(s).Seats.Where(x => x.Done).Select(x => x.SeatId));
    }

    [Fact]
    public void A_refused_clue_says_the_same_to_everyone_whichever_word_is_the_secret()
    {
        var s = Started(4);
        foreach (var word in s.Blend!.Words)
        {
            var clue = word.Split(' ', '-')[0];
            foreach (var impostor in s.Blend.Seats.Select(x => x.SeatId))
                Assert.Contains("on the board", Refused(Had(s, secret: word, impostor: impostor), clue));
        }
        static string Refused(ParlorState s, string clue) => Assert.Throws<GameRuleException>(() => Clue(s, clue)).Message;
    }

    [Fact]
    public void Anyone_can_be_the_impostor_wherever_they_sit_and_any_word_the_secret()
    {
        var deals = Enumerable.Range(0, 600).Select(i => Started(4, seed: i).Blend!).ToList();
        var places = deals.CountBy(r => r.Seats.FindIndex(x => x.SeatId == r.Impostor)).ToDictionary();
        var words = deals.CountBy(r => r.Words.IndexOf(r.Secret)).ToDictionary();
        Assert.All(Enumerable.Range(0, 4), i => Assert.InRange(places[i], 110, 190)); // 150 each, give or take
        Assert.All(Enumerable.Range(0, 16), i => Assert.InRange(words[i], 18, 60)); // 37 or so
    }

    // ------------------------------------------------------------------ clues

    [Theory]
    [InlineData(3, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 1)]
    [InlineData(12, 1)]
    public void Everyone_gives_a_clue_in_turn_and_a_small_group_goes_round_twice(int players, int times)
    {
        var s = Started(players);
        var order = View(s).Seats.Select(x => x.SeatId).ToList();
        for (var i = 0; i < players * times; i++)
        {
            Assert.Equal((BlendStage.Clues, order[i % players], players * times - i), (View(s).Stage, View(s).Speaker!.Value, View(s).CluesLeft));
            Assert.Equal([order[i % players]], order.Where(x => Card(s, x).CanClue));
            s = Clue(s, $"clue{(char)('a' + i)}{(char)('a' + i)}");
        }
        Assert.Equal((BlendStage.Voting, players * times), (View(s).Stage, View(s).Clues.Count));
        Assert.All(order, x => Assert.True(Card(s, x).CanVote));
    }

    [Fact]
    public void A_clue_is_one_new_word_that_is_not_on_the_board()
    {
        var s = Started(3);
        foreach (var (text, problem) in new[] { (" ", "Write a word"), ("two words", "one word"), (new string('x', 25), "under 24") })
            Assert.Contains(problem, Assert.Throws<GameRuleException>(() => Clue(s, text)).Message);
        s = Clue(s, "Sunny");
        Assert.Contains("already said", Assert.Throws<GameRuleException>(() => Clue(s, "sunny!")).Message);
        var mine = s.Blend!.Speaker!.Value;
        s = Clue(s, "salty");
        Assert.Same(s, Do(s, new GiveClue(T0, mine, 1, 1, "again"))); // it isn't their turn any more
        Assert.Equal(["Sunny", "salty"], View(s).Clues.Select(c => c.Text));
    }

    [Fact]
    public void When_the_time_runs_out_the_turn_passes_and_the_host_can_hide_a_clue()
    {
        var s = Started(3);
        var due = ParlorEngine.NextDueAt(s)!.Value;
        Assert.Equal(T0 + BlendIn.TimeFor(Pace.Normal, BlendStage.Clues) + ParlorEngine.Grace, due);
        s = Do(s, new GiveClue(due.AddSeconds(-1), s.Blend!.Speaker!.Value, 1, 0, "")); // an empty phone isn't told off
        s = Do(s, new ParlorTick(due));
        Assert.Equal((null, false, 1), (View(s).Clues[0].Text, View(s).Clues[0].Hidden, View(s).Turn));
        s = Clue(s, "rude");
        s = Do(s, new HideClue(T0, 1, 1, true));
        Assert.Equal((null, true), (View(s).Clues[1].Text, View(s).Clues[1].Hidden));
        Assert.DoesNotContain("rude", Tv(s) + string.Concat(s.Blend!.Seats.Select(x => Phone(s, x.SeatId))));
        Assert.Equal("rude", View(Do(s, new HideClue(T0, 1, 1, false))).Clues[1].Text);
    }

    // ------------------------------------------------------------------ the vote, the last try and the points

    [Fact]
    public void An_impostor_the_room_cannot_agree_on_gets_away()
    {
        var s = Votes(AllClues(Started(5)), forImpostor: 2); // 2 for the impostor, 3 for someone else
        var impostor = s.Blend!.Impostor;
        Assert.Equal((BlendStage.Scores, BlendOutcome.GotAway, s.Blend.Secret), (View(s).Stage, View(s).Result!.Outcome, View(s).Result!.Word));
        Assert.Equal([1, 1, 0, 0], Others(s).Select(x => Score(s, x))); // the two who knew still get their point
        Assert.Equal((3, true), (Score(s, impostor), s.BetweenRounds));

        // A tie isn't an answer either: three players, a vote each.
        s = AllClues(Started(3));
        var (i, o) = (s.Blend!.Impostor, Others(s));
        s = Vote(Vote(Vote(s, o[0], i), o[1], o[0]), i, o[1]);
        Assert.Equal(BlendOutcome.GotAway, View(s).Result!.Outcome);
    }

    [Theory]
    [InlineData(true, BlendOutcome.NamedIt, 2, 1)]
    [InlineData(false, BlendOutcome.Caught, 0, 2)]
    public void A_caught_impostor_has_one_try_at_the_word(bool knows, BlendOutcome outcome, int impostorPoints, int othersPoints)
    {
        var s = Votes(AllClues(Started(4)), forImpostor: 3);
        var (impostor, r) = (s.Blend!.Impostor, s.Blend);
        Assert.Equal((BlendStage.Guessing, true, 4), (View(s).Stage, Card(s, impostor).CanGuess, View(s).Result!.Votes.Count));
        Assert.Equal(((string?)null, (BlendOutcome?)null), (View(s).Result!.Word, View(s).Result!.Outcome));
        Assert.Same(s, Do(s, new GuessWord(T0, Others(s)[0], 1, r.Secret))); // nobody can guess for them
        Assert.Throws<GameRuleException>(() => Do(s, new GuessWord(T0, impostor, 1, "Not on the board")));
        s = Do(s, new GuessWord(T0, impostor, 1, knows ? r.Secret : r.Words.First(w => w != r.Secret)));
        Assert.Equal((outcome, r.Secret), (View(s).Result!.Outcome!.Value, View(s).Result!.Word));
        Assert.Equal(impostorPoints, Score(s, impostor));
        Assert.All(Others(s), x => Assert.Equal((othersPoints, othersPoints), (Score(s, x), View(s).Result!.Points[x])));
        Assert.Null(ParlorProjector.Player(s, impostor, T0).Card);
    }

    [Fact]
    public void Votes_are_final_never_for_yourself_and_time_closes_the_vote()
    {
        var s = AllClues(Started(4));
        var (impostor, others) = (s.Blend!.Impostor, Others(s));
        Assert.Contains("yourself", Assert.Throws<GameRuleException>(() => Vote(s, others[0], others[0])).Message);
        Assert.Contains("who's playing", Assert.Throws<GameRuleException>(() => Vote(s, others[0], Guid.NewGuid())).Message);
        s = Vote(s, others[0], impostor);
        Assert.Same(s, Vote(s, others[0], others[1]));
        s = Do(s, new CallTime(T0));
        s = Do(s, new ParlorTick(T0 + ParlorEngine.Grace));
        Assert.Equal(BlendStage.Guessing, View(s).Stage); // one vote, and it's for the impostor
        s = Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value)); // and they never say a word
        Assert.Equal((BlendOutcome.Caught, null), (View(s).Result!.Outcome, View(s).Result!.Guess));

        var silent = Do(Do(AllClues(Started(4)), new CallTime(T0)), new ParlorTick(T0 + ParlorEngine.Grace));
        Assert.Equal(BlendOutcome.GotAway, View(silent).Result!.Outcome); // nobody voted
    }

    // ------------------------------------------------------------------ people leaving

    [Fact]
    public void Someone_leaving_is_skipped_and_their_clues_and_the_votes_for_them_go()
    {
        var s = Started(6);
        s = Clue(s, "sunny");
        var (gone, next) = (s.Blend!.Seats.First(x => x.SeatId != s.Blend.Impostor && x.SeatId != s.Blend.Seats[0].SeatId).SeatId, 0);
        // Play up to their turn, then they leave in the middle of it.
        while (s.Blend!.Speaker != gone) s = Clue(s, $"word{(char)('a' + next)}{(char)('a' + next++)}");
        var turn = s.Blend.Turn;
        s = Do(s, new RemoveParlorPlayer(T0.AddSeconds(5), gone));
        Assert.Equal((turn + 1, 5), (View(s).Turn, View(s).Seats.Count));
        Assert.NotEqual(gone, View(s).Speaker);

        s = AllClues(s);
        var leaving = Others(s)[0];
        var voter = Others(s)[1];
        s = Vote(s, voter, leaving);
        s = Do(s, new RemoveParlorPlayer(T0, leaving));
        Assert.DoesNotContain(View(s).Clues, c => c.SeatId == leaving);
        Assert.True(Card(s, voter).CanVote); // the one they voted for has gone
        foreach (var seat in s.Blend!.Seats.Select(x => x.SeatId).Where(x => x != Others(s)[^1])) s = Vote(s, seat, seat == s.Blend!.Impostor ? voter : s.Blend.Impostor);
        s = Do(s, new RemoveParlorPlayer(T0, Others(s)[^1])); // the last one everybody was waiting for
        Assert.Equal(BlendStage.Guessing, View(s).Stage);
    }

    [Fact]
    public void Without_an_impostor_or_enough_people_the_round_is_called_off()
    {
        foreach (var impostorLeaves in new[] { true, false })
        {
            var s = Clue(Started(impostorLeaves ? 5 : 3), "sunny");
            s = Do(s, new RemoveParlorPlayer(T0, impostorLeaves ? s.Blend!.Impostor : Others(s)[0]));
            Assert.Equal((BlendOutcome.CalledOff, true), (View(s).Result!.Outcome!.Value, s.BetweenRounds));
            Assert.All(s.Players, p => Assert.Equal(0, p.Score));
            Assert.NotNull(View(s).Result!.ImpostorName);
        }
        // Gone at the very end: caught all the same.
        var late = Votes(AllClues(Started(4)), forImpostor: 3);
        late = Do(late, new RemoveParlorPlayer(T0, late.Blend!.Impostor));
        Assert.Equal((BlendOutcome.Caught, 6), (View(late).Result!.Outcome!.Value, late.Players.Sum(p => p.Score)));
    }

    // ------------------------------------------------------------------ the deck

    [Fact]
    public void An_evening_gets_a_new_board_every_round_and_a_broken_deck_is_refused()
    {
        var s = Started(3);
        var topics = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            topics.Add(View(s).Topic);
            Assert.Equal(16, View(s).Words.Distinct().Count());
            s = Votes(AllClues(s), forImpostor: 1);
            if (s.Blend!.Stage == BlendStage.Guessing) s = Do(s, new GuessWord(T0, s.Blend.Impostor, s.Round, s.Blend.Secret));
            s = Do(s, new StartRound(T0, ParlorGames.BlendIn.Id, Pace.NoClock));
        }
        Assert.Equal(20, topics.Distinct().Count());
        Assert.Null(ParlorEngine.NextDueAt(s));
        Assert.Empty(Decks.Problems());

        var bad = new TopicDeck { Family = [new("Beer", ["Star", "Stars", " Wave"]), new("Beer", [])], Mature = Decks.BlendIn.Mature };
        var problems = string.Join("\n", bad.Problems());
        foreach (var expected in new[] { "at least 20 topics", "twice", "needs 16 words, and has 3", "the same word", "no spaces around it", "isn't right for a Family party" })
            Assert.Contains(expected, problems);
    }
}
