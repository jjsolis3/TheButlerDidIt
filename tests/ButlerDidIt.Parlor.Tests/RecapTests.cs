using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>What's kept of an evening for its recap, who sees it, and how its scores join a season (#167).</summary>
public class RecapTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));
    private static readonly string[] Names = ["Ada", "Ben", "Cleo", "Dev"];

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static string Json(ParlorState s, bool forHost = false) => GameJson.Serialize(ParlorProjector.Recap(s, forHost));

    private static ParlorState Started(ParlorGame game, int players, ContentRating rating = ContentRating.Mature)
    {
        var s = ParlorEngine.NewEvening(42, rating);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), Names[i], IsHost: i == 0, IsLocal: false));
        return Do(s, new StartRound(T0, game.Id, Pace.NoClock));
    }

    /// <summary>The same evening with something changed, so a test can start just before the end of a long round.</summary>
    private static ParlorState With(ParlorState s, Action<ParlorState> change)
    {
        var copy = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        change(copy);
        return copy;
    }

    private static RoundNote Note(ParlorState s) => Assert.Single(s.Notes);
    private static string Told(ParlorState s) => string.Join(" ", Note(s).Moments.Select(m => m.Text));

    // ------------------------------------------------------------------ Doodle Relay

    private static Drawing Doodle(int mark) => new() { Strokes = [new Stroke(1, 1, [mark, mark, 900, 901])] };

    /// <summary>Three players: each pad has a drawing, a guess, and a drawing of the guess. The first pad's owner likes the guess best, the others the last drawing.</summary>
    private static ParlorState RelayPlayed(ContentRating rating = ContentRating.Mature, Func<RelayPad, string>? guess = null, Action<ParlorState>? beforeTheEnd = null)
    {
        var s = Started(ParlorGames.DoodleRelay, 3, rating);
        while (s.Relay!.Stage == RelayStage.Passing)
            foreach (var (seat, _) in s.Relay.Seats.ToList())
            {
                var task = ParlorProjector.Player(s, seat, T0).Task!;
                s = Do(s, new HandInPage(T0, seat, s.Round, task.Step, task.Kind == RelayTask.Draw ? Doodle(100 * task.Step + s.Relay!.Seats.FindIndex(x => x.SeatId == seat)) : null,
                    task.Kind == RelayTask.Guess ? guess?.Invoke(DoodleRelay.PadWith(s.Relay!, seat)!) ?? "A guess" : null));
            }
        while (s.Relay!.Stage == RelayStage.Reveal)
        {
            var (pad, shown) = (s.Relay.OpenPad, s.Relay.Shown);
            if (shown == 3) s = Do(s, new PickFavorite(T0, s.Relay.Seats[pad].SeatId, pad, pad == 0 ? 1 : 2));
            if (shown == 3 && pad == 2 && beforeTheEnd is not null) s = With(s, beforeTheEnd);
            s = Do(s, new TurnPage(T0, null, pad, shown));
        }
        return s;
    }

    [Fact]
    public void A_round_notes_who_played_it_and_from_when_until_when()
    {
        var s = ParlorEngine.NewEvening(42, ContentRating.Mature);
        foreach (var name in Names.Take(2)) s = Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), name, IsHost: false, IsLocal: false));
        var people = s.Players.Select(p => p.SeatId).ToList();
        // Dealt at five past, for two people and a bot.
        s = Do(s, new StartRound(T0.AddMinutes(5), ParlorGames.Blackjack.Id, Pace.NoClock, new CardTable(1, 6, false, 1)));
        s = Do(s, new AddParlorPlayer(T0.AddMinutes(6), Guid.NewGuid(), "Cleo", IsHost: false, IsLocal: false)); // too late for this one
        foreach (var seat in people) s = Do(s, new PlaceBet(T0.AddMinutes(7), seat, 1, 1, Blackjack.MinBet));
        for (var at = T0.AddMinutes(7); s.Blackjack!.Stage != BlackjackStage.Settled; at = at.AddSeconds(2)) // the bot takes its time
        {
            Assert.True(at < T0.AddMinutes(15), "The hand never ended.");
            s = Do(s, new ParlorTick(at));
            foreach (var seat in people)
                if (ParlorProjector.Player(s, seat, at).Turn is { Moves.Count: > 0 } turn) s = Do(s, new PlayHand(at, seat, 1, 1, turn.Step, BlackjackMove.Stand));
        }
        s = Do(s, new NextHand(T0.AddMinutes(20), null, 1, 1));
        var note = Note(s);
        Assert.Equal(people, note.Played);
        Assert.Equal((T0.AddMinutes(5), T0.AddMinutes(20)), (note.BeganAt, note.EndedAt));
    }

    [Fact]
    public void Each_favorite_page_is_kept_with_what_it_was_about()
    {
        var s = RelayPlayed();
        var seats = s.Relay!.Seats;
        Assert.Equal(3, s.Keepsakes.Count);

        // The first pad's favorite was the guess on page 2, by whoever sits next.
        Assert.Equal((seats[1].Name, $"It started as “{s.Relay.Pads[0].Phrase}”", "A guess", null, null),
            (s.Keepsakes[0].By, s.Keepsakes[0].Title, s.Keepsakes[0].Text, s.Keepsakes[0].Drawing, s.Keepsakes[0].Foot));
        // The second's was the drawing on page 3, two seats on.
        Assert.Equal((seats[0].Name, 300 + 0, null, "By then it was “A guess”"), (s.Keepsakes[1].By, s.Keepsakes[1].Drawing!.Strokes[0].Points[0], s.Keepsakes[1].Text, s.Keepsakes[1].Foot));
        // The next seat made the third pad's favorite too, so they won.
        Assert.Equal([seats[1]], Note(s).Winners);
        Assert.Empty(Note(s).Moments);
    }

    [Fact]
    public void A_page_the_host_hid_is_not_kept() =>
        Assert.Equal(2, RelayPlayed(beforeTheEnd: s => s.Relay!.Pads[2].Pages[2].Hidden = true).Keepsakes.Count);

    [Fact]
    public void A_favorite_says_nothing_of_a_page_the_host_hid()
    {
        var kept = RelayPlayed(beforeTheEnd: s => s.Relay!.Pads[2].Pages[1].Hidden = true).Keepsakes;
        Assert.Equal((3, null), (kept.Count, kept[2].Foot));
        Assert.NotNull(kept[1].Foot);
    }

    [Fact]
    public void Each_round_has_its_own_winner_and_is_written_down_once()
    {
        var s = ParlorEngine.NewEvening(42, ContentRating.Mature);
        for (var i = 0; i < 3; i++) s = Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), Names[i], IsHost: false, IsLocal: false));
        // Ada is far ahead already, but it's Ben who wins this one.
        s = Do(With(s, x => x.Players[0].Score = 50), new StartRound(T0, ParlorGames.Blackjack.Id, Pace.NoClock));
        s = With(s, x =>
        {
            (x.Blackjack!.Hand, x.Blackjack.Stage) = (Blackjack.UsualHands, BlackjackStage.Settled);
            foreach (var p in x.Blackjack.Players) p.Chips = p.SeatId == x.Players[1].SeatId ? 777 : 20;
        });
        s = Do(s, new NextHand(T0, null, s.Round, s.Blackjack!.Hand));
        Assert.Equal("Ben", Assert.Single(Note(s).Winners).Name);
        Assert.Equal("Ben finished with the most chips.", Told(s));

        // What comes after it is over doesn't tell it again.
        s = Do(s, new UseSeason(T0, Guid.NewGuid()));
        Assert.Single(Do(s, new EndEvening(T0)).Notes);
    }

    [Fact]
    public void A_phrase_that_comes_through_whole_is_worth_telling() =>
        Assert.Equal(3, Note(RelayPlayed(guess: p => p.Phrase.ToUpperInvariant())).Moments.Count(m => m.Text.EndsWith("came through the whole relay in one piece.")));

    // ------------------------------------------------------------------ the other games

    [Fact]
    public void The_odd_answers_are_kept_unless_the_host_hid_them()
    {
        var s = Started(ParlorGames.FlockTogether, 4);
        for (var q = 0; q < 6; q++)
        {
            foreach (var (i, seat) in s.Flock!.Seats.ToList().Index()) s = Do(s, new HandInAnswer(T0, seat.SeatId, s.Round, q, i == 3 ? $"odd {q}" : "the same"));
            s = Do(s, new CountFlocks(T0, q));
            if (q == 5) s = Do(s, new HideFlock(T0, q, s.Flock!.Answers[3].Flock, true)); // after the count, just before moving on
            s = Do(s, new NextQuestion(T0, q));
        }
        Assert.Equal(["odd 2", "odd 3", "odd 4"], s.Keepsakes.Select(k => k.Text));
        Assert.All(s.Keepsakes, k => Assert.Equal((s.Flock!.Seats[3].Name, "Nobody else said that."), (k.By, k.Foot)));
        Assert.Contains(s.Flock!.Questions[2], s.Keepsakes[0].Title);
        Assert.Contains("flew with the flock 6 times out of 6.", Told(s));
        Assert.Contains($"{s.Flock.Seats[3].Name} went home with the Odd Duck.", Told(s));
        Assert.Equal(3, Note(s).Winners.Count);
    }

    [Theory]
    [InlineData(BlendOutcome.GotAway, "got away with it")]
    [InlineData(BlendOutcome.Caught, "was caught.")]
    [InlineData(BlendOutcome.NamedIt, "still named the word: “")]
    public void What_the_impostor_said_without_knowing_the_word_is_kept(BlendOutcome outcome, string told)
    {
        var s = Started(ParlorGames.BlendIn, 4);
        foreach (var clue in new[] { "one", "two", "three", "four", "five", "six", "seven", "eight" })
            if (s.Blend!.Stage == BlendStage.Clues) s = Do(s, new GiveClue(T0, s.Blend.Speaker!.Value, s.Round, s.Blend.Turn, clue));
        var impostor = s.Blend!.Impostor;
        var innocent = s.Blend.Seats.First(x => x.SeatId != impostor).SeatId;
        foreach (var (seat, _) in s.Blend.Seats.ToList())
            s = Do(s, new CastVote(T0, seat, s.Round, outcome == BlendOutcome.GotAway ? (seat == innocent ? impostor : innocent) : seat == impostor ? innocent : impostor));
        if (outcome != BlendOutcome.GotAway)
            s = Do(s, new GuessWord(T0, impostor, s.Round, outcome == BlendOutcome.NamedIt ? s.Blend!.Secret : s.Blend!.Words.First(w => w != s.Blend.Secret)));

        Assert.Equal(outcome, s.Blend!.Outcome);
        Assert.Contains(told, Told(s));
        var kept = Assert.Single(s.Keepsakes);
        Assert.Equal((s.Blend.Seats.First(x => x.SeatId == impostor).Name, s.Blend.Clues.Last(c => c.SeatId == impostor).Text), (kept.By, kept.Text));
        Assert.Contains($"“{s.Blend.Secret}”", kept.Title);
    }

    [Fact]
    public void A_clue_the_host_hid_is_not_kept()
    {
        var s = Started(ParlorGames.BlendIn, 4);
        foreach (var clue in new[] { "one", "two", "three", "four", "five", "six", "seven", "eight" })
            if (s.Blend!.Stage == BlendStage.Clues) s = Do(s, new GiveClue(T0, s.Blend.Speaker!.Value, s.Round, s.Blend.Turn, clue));
        var impostor = s.Blend!.Impostor;
        var theirs = s.Blend.Clues.Index().Where(c => c.Item.SeatId == impostor).ToList();
        foreach (var (turn, _) in theirs) s = Do(s, new HideClue(T0, s.Round, turn, true));
        var innocent = s.Blend!.Seats.First(x => x.SeatId != impostor).SeatId;
        foreach (var (seat, _) in s.Blend.Seats.ToList()) s = Do(s, new CastVote(T0, seat, s.Round, seat == innocent ? impostor : innocent));
        Assert.Equal(BlendOutcome.GotAway, s.Blend!.Outcome);
        Assert.Empty(s.Keepsakes);
        Assert.Single(s.Notes);
    }

    [Fact]
    public void A_round_that_was_called_off_leaves_nothing_to_tell()
    {
        var s = Started(ParlorGames.BlendIn, 4);
        s = Do(s, new GiveClue(T0, s.Blend!.Speaker!.Value, s.Round, s.Blend.Turn, "one"));
        s = Do(s, new RemoveParlorPlayer(T0, s.Blend!.Impostor));
        Assert.Equal(BlendOutcome.CalledOff, s.Blend!.Outcome);
        Assert.Empty(s.Notes);
        Assert.Empty(s.Keepsakes);
        Assert.False(ParlorProjector.Stage(s, T0).HasRecap);
    }

    [Theory]
    [InlineData(4, 12, 9, "The Foxes beat the Owls, 12 to 9.")]
    [InlineData(4, 9, 12, "The Owls beat the Foxes, 12 to 9.")]
    [InlineData(4, 9, 9, "The Foxes and the Owls tied at 9.")]
    [InlineData(3, 5, 2, " came out on top with 5.")]
    public void Slip_up_tells_who_won_and_by_how_much(int players, int first, int second, string told)
    {
        var s = With(Started(ParlorGames.SlipUp, players), x =>
        {
            (x.Slip!.Sides[0].Points, x.Slip.Sides[1].Points, x.Slip.Turn) = (first, second, x.Slip.Turns.Count - 1);
        });
        var describer = s.Slip!.Now!.Describer;
        s = Do(s, new BeginTurn(T0, describer, s.Round, s.Slip.Turn));
        s = Do(s, new CallTime(T0));
        s = Do(s, new ParlorTick(T0.AddMinutes(1)));
        Assert.EndsWith(told, Told(s));
        Assert.Empty(s.Keepsakes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Mind_the_butler_keeps_the_best_clue_unless_the_host_hid_it(bool hidden)
    {
        var s = Started(ParlorGames.MindTheButler, 4);
        foreach (var side in s.Butler!.Sides.ToList()) s = Do(s, new TakeFloorPlan(T0, side.ClueGiver, s.Round));
        var up = s.Butler!.Up;
        // Three doors left for the team that starts: one clue finds them all.
        s = With(s, x => { foreach (var d in x.Butler!.Doors.Where(d => d.Side == up && d.Kind == DoorKind.Find).Skip(3)) d.Open = true; });
        s = Do(s, new GiveDoorClue(T0, s.Butler!.Sides[up].ClueGiver, s.Round, 0, "zigzag", 3));
        if (hidden) s = Do(s, new HideDoorClue(T0, s.Round, 0, true));
        var opener = s.Butler!.Sides[up].Seats.Single(x => x != s.Butler.Sides[up].ClueGiver);
        for (var i = 0; i < 3; i++)
        {
            var door = s.Butler!.Doors.FindIndex(d => d is { Kind: DoorKind.Find, Open: false } && d.Side == up);
            s = Do(s, new PointAtDoor(T0, opener, s.Round, 0, i, door));
            s = Do(s, new OpenDoor(T0, opener, s.Round, 0, i, door));
        }
        Assert.Equal($"The {s.Butler!.Sides[up].Name} found all their doors.", Told(s));
        if (hidden)
        {
            Assert.Empty(s.Keepsakes);
            return;
        }
        Assert.Equal(("One clue, 3 doors", "zigzag", s.Butler.Seats.Single(x => x.SeatId == s.Butler.Sides[up].ClueGiver).Name), (s.Keepsakes.Single().Title, s.Keepsakes.Single().Text, s.Keepsakes.Single().By));
        Assert.Equal(2, Note(s).Winners.Count);
    }

    [Fact]
    public void The_card_games_tell_who_had_the_most_chips_and_not_how_many()
    {
        var s = With(Started(ParlorGames.Blackjack, 2), x =>
        {
            (x.Blackjack!.Hand, x.Blackjack.Stage, x.Blackjack.Players[0].Chips, x.Blackjack.Players[1].Chips) = (Blackjack.UsualHands, BlackjackStage.Settled, 777, 20);
        });
        s = Do(s, new NextHand(T0, null, s.Round, s.Blackjack!.Hand));
        Assert.Equal($"{s.Blackjack!.Seats[0].Name} finished with the most chips.", Told(s));
        Assert.DoesNotContain("777", Json(s, forHost: true));
    }

    // ------------------------------------------------------------------ who sees it

    [Fact]
    public void What_children_drew_and_wrote_waits_for_the_host()
    {
        var s = Do(RelayPlayed(ContentRating.Family), new EndEvening(T0));
        Assert.Empty(ParlorProjector.Recap(s).Keepsakes);
        Assert.Equal([false, false, false], ParlorProjector.Recap(s, forHost: true).Keepsakes.Select(k => k.Shown));

        // One at a time, and after the evening too.
        s = Do(s, new KeepOnRecap(T0, 2, true));
        Assert.Equal([2], ParlorProjector.Recap(s).Keepsakes.Select(k => k.Id));
        Assert.Same(s, Do(s, new KeepOnRecap(T0, 2, true)));
        Assert.Empty(ParlorProjector.Recap(Do(s, new KeepOnRecap(T0, 2, false))).Keepsakes);
        Assert.Contains("isn't kept", Assert.Throws<GameRuleException>(() => Do(s, new KeepOnRecap(T0, 9, true))).Message);
    }

    [Fact]
    public void At_an_adults_party_everything_is_on_it_until_the_host_takes_it_off() =>
        Assert.Equal([1, 2, 3], ParlorProjector.Recap(RelayPlayed()).Keepsakes.Select(k => k.Id));

    [Fact]
    public void The_page_does_not_depend_on_what_was_left_off_it()
    {
        var s = Do(Do(RelayPlayed(), new EndEvening(T0)), new KeepOnRecap(T0, 1, false));
        var other = With(s, x =>
        {
            var k = x.Keepsakes.Single(k => k.Id == 1);
            (k.By, k.Title, k.Text, k.Foot, k.Drawing) = ("Somebody else", "Another phrase", "Another guess", "Another end", Doodle(7));
        });
        Assert.NotEqual(Json(s, forHost: true), Json(other, forHost: true)); // the change is real
        Assert.Equal(Json(s), Json(other));
        Assert.Equal(Json(s), Json(Do(s, new ForgetKeepsakes(T0, All: false)))); // and deleting it changes nothing either
    }

    [Fact]
    public void The_page_leads_back_to_nobodys_seat()
    {
        var s = RelayPlayed();
        foreach (var p in s.Players) Assert.DoesNotContain(p.SeatId.ToString(), Json(s, forHost: true));
    }

    [Theory]
    [InlineData(ContentRating.Family, false)]
    [InlineData(ContentRating.Mature, true)]
    public void A_family_partys_page_has_no_photos(ContentRating rating, bool photo)
    {
        var s = RelayPlayed(rating);
        s = Do(s, new SetParlorPlayerPhoto(T0, s.Players[0].SeatId, "/media/me.jpg"));
        Assert.Equal(photo, Json(s, forHost: true).Contains("/media/me.jpg"));
    }

    [Fact]
    public void The_tv_and_the_phones_never_get_the_keepsakes()
    {
        // They're on the TV while they're played, and then only on the recap. Here another round has begun.
        var s = Do(RelayPlayed(), new StartRound(T0, ParlorGames.SlipUp.Id, Pace.NoClock));
        var other = With(s, x => { x.Keepsakes.Clear(); x.Notes[0].Moments.Add(new("🎯", "Something else")); });
        Assert.Equal(GameJson.Serialize(ParlorProjector.Stage(s, T0)), GameJson.Serialize(ParlorProjector.Stage(other, T0)));
        foreach (var p in s.Players) Assert.Equal(GameJson.Serialize(ParlorProjector.Player(s, p.SeatId, T0)), GameJson.Serialize(ParlorProjector.Player(other, p.SeatId, T0)));
    }

    [Fact]
    public void Places_are_shared_and_wins_are_counted()
    {
        var s = With(RelayPlayed(), x => (x.Players[0].Score, x.Players[1].Score, x.Players[2].Score) = (4, 7, 4));
        var winner = Note(s).Winners.Single().Name;
        Assert.Equal([("Ben", 7, 1), ("Ada", 4, 2), ("Cleo", 4, 2)], ParlorProjector.Recap(s).Players.Select(p => (p.Name, p.Score, p.Place)));
        Assert.All(ParlorProjector.Recap(s).Players, p => Assert.Equal(p.Name == winner ? 1 : 0, p.RoundsWon));
    }

    [Fact]
    public void The_oldest_keepsakes_make_room()
    {
        var s = With(Started(ParlorGames.DoodleRelay, 3), x => { for (var i = 1; i <= 23; i++) x.Keepsakes.Add(new Keepsake { Id = i, Shown = true }); x.KeepsakesMade = 23; });
        var full = s;
        // The last page of the round, and then its three favorites.
        s = With(RelayPlayed(), x => { x.Keepsakes = full.Keepsakes; x.KeepsakesMade = 23; x.Relay!.Stage = RelayStage.Reveal; (x.Relay.OpenPad, x.Relay.Shown) = (2, 3); });
        s = Do(s, new TurnPage(T0, null, 2, 3));
        Assert.Equal(Enumerable.Range(3, 24), s.Keepsakes.Select(k => k.Id));
    }

    // ------------------------------------------------------------------ the season

    [Fact]
    public void Tonights_scores_join_the_standings_by_name()
    {
        var s = With(RelayPlayed(), x => (x.Players[0].Score, x.Players[1].Score, x.Players[2].Score) = (4, 7, 1));
        var season = new SeasonSoFar(Guid.NewGuid(), "Friday crew", 2, [new("  ada ", 10), new("Zoe", 14), new("Cleo", 6)], []);
        var view = ParlorProjector.Stage(s, T0, season).Season!;
        Assert.Equal(("Friday crew", 2), (view.Title, view.Number));
        Assert.Equal([("Ada", 14, 4), ("Zoe", 14, null), ("Ben", 7, 7), ("Cleo", 7, 1)], view.Players.Select(p => (p.Name, p.Points, p.Tonight)));

        // Not in the middle of a round: it changes nothing then, and everyone's busy.
        Assert.Null(ParlorProjector.Stage(Do(s, new StartRound(T0, ParlorGames.SlipUp.Id, Pace.NoClock)), T0, season).Season);
        Assert.NotNull(ParlorProjector.Player(Do(s, new EndEvening(T0)), s.Players[0].SeatId, T0, season).Stage.Season);
    }

    [Fact]
    public void Two_people_cannot_share_a_name()
    {
        var s = Do(ParlorEngine.NewEvening(1, ContentRating.Family), new AddParlorPlayer(T0, Guid.NewGuid(), "Ada Lee", false, false));
        Assert.Contains("already", Assert.Throws<GameRuleException>(() => Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), " ada  LEE", false, false))).Message);
        Assert.Equal(2, Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), "Ada L", false, false)).Players.Count);
    }

    [Fact]
    public void A_season_can_be_picked_when_the_evening_is_over()
    {
        var id = Guid.NewGuid();
        var s = Do(Do(RelayPlayed(), new EndEvening(T0)), new UseSeason(T0, id));
        Assert.Equal(id, s.SeasonId);
        Assert.Same(s, Do(s, new UseSeason(T0, id)));
        Assert.Null(Do(s, new UseSeason(T0, null)).SeasonId);
    }
}
