using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using ButlerDidIt.Tests.Shared;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>An evening of Doodle Relay (#156): how the pads travel, what each screen may know, and the reveal.</summary>
public class DoodleRelayTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));
    private static readonly string[] Names = ["Ada", "Ben", "Cleo", "Dev", "Eve", "Finn", "Gus", "Hal", "Ivy", "Jo", "Kit", "Lou"];

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Evening(int players, ContentRating rating = ContentRating.Family)
    {
        var s = ParlorEngine.NewEvening(42, rating);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Guid.NewGuid(), Names[i], IsHost: i == 0, IsLocal: false));
        return s;
    }

    private static ParlorState Started(int players, Pace pace = Pace.Normal) => Do(Evening(players), new StartRound(T0, ParlorGames.DoodleRelay.Id, pace));

    /// <summary>A drawing nobody else makes, so a test can tell whose it is: its first point is unique.</summary>
    private static Drawing Doodle(int mark) => new() { Strokes = [new Stroke(1, 1, [mark, mark, 900, 901])] };

    private static RelayTaskView? TaskOf(ParlorState s, Guid seat, DateTimeOffset? now = null) => ParlorProjector.Player(s, seat, now ?? T0).Task;

    /// <summary>One seat hands in its page: a drawing marked with its number, or a guess with its name and step.</summary>
    private static ParlorState HandIn(ParlorState s, int seat, DateTimeOffset? now = null)
    {
        var at = s.Relay!.Seats[seat];
        var task = TaskOf(s, at.SeatId)!;
        return Do(s, task.Kind == RelayTask.Draw
            ? new HandInPage(now ?? T0, at.SeatId, task.Round, task.Step, Doodle(100 * task.Step + seat), null)
            : new HandInPage(now ?? T0, at.SeatId, task.Round, task.Step, null, $"{at.Name}'s guess in step {task.Step}"));
    }

    private static ParlorState PlayToReveal(ParlorState s)
    {
        while (s.Relay!.Stage == RelayStage.Passing)
            foreach (var i in Enumerable.Range(0, s.Relay.Seats.Count).ToList()) s = HandIn(s, i);
        return s;
    }

    private static ParlorState PlayToEnd(ParlorState s)
    {
        s = PlayToReveal(s);
        while (s.Relay!.Stage == RelayStage.Reveal) s = Do(s, new TurnPage(T0, null, s.Relay.OpenPad, s.Relay.Shown));
        return s;
    }

    private static ParlorState TurnAll(ParlorState s)
    {
        var pad = s.Relay!.OpenPad;
        while (s.Relay!.Shown < s.Relay.Pads[pad].Pages.Count) s = Do(s, new TurnPage(T0, null, pad, s.Relay.Shown));
        return s;
    }

    // ------------------------------------------------------------------ passing

    [Theory]
    [InlineData(3, 3)]
    [InlineData(4, 4)]
    [InlineData(8, 8)]
    [InlineData(12, 8)] // a full circle would take all night
    public void Every_pad_travels_round_the_table_and_nobody_gets_the_same_one_twice(int players, int steps)
    {
        var s = PlayToReveal(Started(players));
        Assert.Equal(players, s.Relay!.Pads.Count);
        for (var i = 0; i < players; i++)
        {
            var pad = s.Relay.Pads[i];
            Assert.Equal(steps, pad.Pages.Count);
            Assert.Equal(s.Relay.Seats[i].SeatId, pad.Pages[0].SeatId); // it starts with its own player
            Assert.Equal(steps, pad.Pages.Select(p => p.SeatId).Distinct().Count());
            Assert.All(pad.Pages.Index(), p => Assert.Equal(p.Index % 2 == 0 ? PageKind.Drawing : PageKind.Guess, p.Item.Kind));
        }
    }

    [Fact]
    public void Each_player_works_from_exactly_the_page_before_theirs()
    {
        var s = Started(4);
        var (ada, next) = (s.Relay!.Seats[0], s.Relay.Seats[1]);
        var first = TaskOf(s, ada.SeatId)!;
        Assert.Equal((RelayTask.Draw, s.Relay.Pads[0].Phrase, true), (first.Kind, first.Phrase, first.First));

        for (var i = 0; i < 4; i++) s = HandIn(s, i);
        var guess = TaskOf(s, next.SeatId)!;
        Assert.Equal(RelayTask.Guess, guess.Kind);
        Assert.Null(guess.Phrase); // never the words behind the drawing
        Assert.Equal(100, guess.Drawing!.Strokes[0].Points[0]);

        for (var i = 0; i < 4; i++) s = HandIn(s, i);
        var redraw = TaskOf(s, s.Relay!.Seats[2].SeatId)!;
        Assert.Equal((RelayTask.Draw, $"{next.Name}'s guess in step 2", false), (redraw.Kind, redraw.Phrase, redraw.First));
    }

    [Fact]
    public void Until_the_reveal_no_screen_shows_anyone_elses_page_or_phrase()
    {
        // Played one page at a time, checking every screen after each. What a player works from is theirs to see; nothing else is.
        var s = Started(5);
        while (s.Relay!.Stage == RelayStage.Passing)
        {
            for (var i = 0; i < 5 && s.Relay!.Stage == RelayStage.Passing; i++)
            {
                s = HandIn(s, i);
                if (s.Relay!.Stage != RelayStage.Passing) break;
                var tv = GameJson.Serialize(ParlorProjector.Stage(s, T0));
                Assert.DoesNotContain("strokes", tv);
                Assert.Null(s.Relay is { } r ? ParlorProjector.Stage(s, T0).Relay!.Pad : null);
                Assert.All(s.Relay!.Pads, p => Assert.DoesNotContain(p.Phrase, ViewText.Decoded(tv)));
                Assert.DoesNotContain("guess in step", ViewText.Decoded(tv));
                foreach (var seat in s.Relay.Seats)
                {
                    var screen = ParlorProjector.Player(s, seat.SeatId, T0);
                    var text = ViewText.Decoded(GameJson.Serialize(screen));
                    var allowed = screen.Task?.Phrase;
                    Assert.All(s.Relay.Pads.Select(p => p.Phrase).Concat(s.Relay.Pads.SelectMany(p => p.Pages).Select(p => p.Text).OfType<string>()).Where(t => t != allowed),
                        secret => Assert.DoesNotContain($"\n{secret}\n", text));
                    Assert.Equal(screen.Task?.Drawing is null ? 0 : 1, GameJson.Serialize(screen).Split("\"strokes\"").Length - 1);
                }
            }
        }
    }

    [Fact]
    public void The_tv_says_who_is_done_and_the_step_moves_on_when_everyone_is()
    {
        var s = HandIn(Started(3), 1);
        var seats = ParlorProjector.Stage(s, T0).Relay!.Seats;
        Assert.Equal(s.Relay!.Seats[1].Name, Assert.Single(seats, x => x.Done).Name);
        // Listed as they joined, whatever the passing order: that would say whose drawing everyone is guessing.
        var eight = Started(8);
        Assert.NotEqual(Names.Take(8), eight.Relay!.Seats.Select(x => x.Name));
        Assert.Equal(Names.Take(8), ParlorProjector.Stage(eight, T0).Relay!.Seats.Select(x => x.Name));
        s = HandIn(HandIn(s, 0), 2);
        Assert.Equal(2, s.Relay!.Step);
        Assert.Equal(T0 + DoodleRelay.TimeFor(RelayTask.Guess, Pace.Normal), s.Relay.Deadline); // guessing takes less time than drawing
        Assert.All(ParlorProjector.Stage(s, T0).Relay!.Seats, x => Assert.False(x.Done));
    }

    // ------------------------------------------------------------------ the clock, and people who don't hand anything in

    [Fact]
    public void Time_running_out_leaves_a_blank_page_and_the_next_player_works_from_the_one_before()
    {
        var s = Started(4);
        for (var i = 1; i < 4; i++) s = HandIn(s, i);
        var phrase = s.Relay!.Pads[0].Phrase;
        var due = ParlorEngine.NextDueAt(s)!.Value;
        Assert.Equal(s.Relay.Deadline + ParlorEngine.Grace, due);
        Assert.Same(s, Do(s, new ParlorTick(due.AddSeconds(-1)))); // phones get a moment to hand in what they have

        s = Do(s, new ParlorTick(due));
        Assert.Equal(PageKind.Blank, s.Relay!.Pads[0].Pages[0].Kind);
        // Nothing was drawn, so the next player draws the phrase instead of guessing.
        var task = TaskOf(s, s.Relay.Seats[1].SeatId)!;
        Assert.Equal((RelayTask.Draw, phrase), (task.Kind, task.Phrase));
        // With drawing and guessing in one step, everyone gets the time a drawing takes.
        Assert.Equal(due + DoodleRelay.TimeFor(RelayTask.Draw, Pace.Normal), s.Relay.Deadline);
    }

    [Fact]
    public void A_page_sent_as_the_time_runs_out_counts_and_one_for_a_step_that_is_over_is_dropped()
    {
        var s = Started(3);
        var (ada, round, step) = (s.Relay!.Seats[0].SeatId, s.Round, s.Relay.Step);
        var deadline = s.Relay.Deadline!.Value;
        s = Do(s, new HandInPage(deadline.AddSeconds(2), ada, round, step, Doodle(5), null));
        Assert.Equal(PageKind.Drawing, s.Relay!.Pads[0].Pages[0].Kind);

        s = Do(s, new ParlorTick(deadline + ParlorEngine.Grace));
        Assert.Equal(2, s.Relay!.Step);
        var ben = s.Relay.Seats[1].SeatId;
        Assert.Same(s, Do(s, new HandInPage(deadline.AddSeconds(5), ben, round, step, Doodle(6), null)));
        // And a second tap on "hand it in" is nothing either.
        s = HandIn(s, 1);
        Assert.Same(s, Do(s, new HandInPage(T0, ben, round, 2, null, "Again")));
    }

    [Fact]
    public void An_empty_page_is_a_slip_before_the_time_is_up_and_a_blank_page_after()
    {
        var s = Started(3);
        var seat = s.Relay!.Seats[0].SeatId;
        Assert.Contains("Draw something", Assert.Throws<GameRuleException>(() => Do(s, new HandInPage(T0, seat, 1, 1, new Drawing(), null))).Message);
        s = Do(s, new HandInPage(s.Relay.Deadline!.Value, seat, 1, 1, new Drawing(), null));
        Assert.Equal(PageKind.Blank, s.Relay!.Pads[0].Pages[0].Kind);
    }

    [Fact]
    public void Without_a_clock_the_host_calls_time()
    {
        var s = Started(3, Pace.NoClock);
        Assert.Null(s.Relay!.Deadline);
        Assert.Null(ParlorEngine.NextDueAt(s));
        s = Do(s, new CallTime(T0.AddMinutes(4)));
        Assert.Equal(T0.AddMinutes(4) + ParlorEngine.Grace, ParlorEngine.NextDueAt(s)); // the phones hand in what they have first
        Assert.Same(s, Do(s, new CallTime(T0.AddMinutes(4).AddSeconds(1))));
        s = Do(s, new ParlorTick(T0.AddMinutes(5)));
        Assert.Equal(2, s.Relay!.Step);
        Assert.Null(s.Relay.Deadline);
    }

    [Fact]
    public void Someone_leaving_never_holds_up_the_round()
    {
        var s = Started(4);
        var gone = s.Relay!.Seats[2];
        for (var i = 0; i < 4; i++) if (i != 2) s = HandIn(s, i);
        s = Do(s, new RemoveParlorPlayer(T0, gone.SeatId));
        Assert.Equal(2, s.Relay!.Step); // they were the last one everyone waited for
        while (s.Relay!.Stage == RelayStage.Passing)
            foreach (var i in new[] { 0, 1, 3 }) s = HandIn(s, i);
        Assert.Equal(4, s.Relay.Pads.SelectMany(p => p.Pages).Count(p => p.Kind == PageKind.Blank));
        // Their pad is still shown, with their name on it. The TV can turn past it without a favorite.
        while (s.Relay!.Stage == RelayStage.Reveal)
        {
            s = TurnAll(s);
            if (s.Relay!.OpenPad == 2) Assert.Equal(gone.Name, ParlorProjector.Stage(s, T0).Relay!.Pad!.OwnerName);
            s = Do(s, new TurnPage(T0, null, s.Relay.OpenPad, s.Relay.Shown));
        }
        Assert.Equal(RelayStage.Scores, s.Relay.Stage);
    }

    [Fact]
    public void A_latecomer_watches_this_round_and_plays_the_next()
    {
        var s = Started(3);
        var late = Guid.NewGuid();
        s = Do(s, new AddParlorPlayer(T0, late, "Zed", false, false));
        Assert.Null(TaskOf(s, late));
        Assert.False(ParlorProjector.Stage(s, T0).Players.Single(p => p.Name == "Zed").InRound);
        Assert.Contains("next round", Assert.Throws<GameRuleException>(() => Do(s, new HandInPage(T0, late, 1, 1, Doodle(1), null))).Message);
        s = PlayToEnd(s);
        s = Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick));
        Assert.Equal(4, s.Relay!.Seats.Count);
        Assert.NotNull(TaskOf(s, late));
    }

    // ------------------------------------------------------------------ the reveal

    [Fact]
    public void Pads_open_one_page_at_a_time_and_two_taps_at_once_turn_one_page()
    {
        var s = PlayToReveal(Started(3));
        var pad = ParlorProjector.Stage(s, T0).Relay!.Pad!;
        Assert.Equal((s.Relay!.Pads[0].Phrase, 0, 3), (pad.Phrase, pad.Pages.Count, pad.PageCount));

        var (owner, other) = (s.Relay.Seats[0].SeatId, s.Relay.Seats[1]);
        Assert.Contains("pad to show", Assert.Throws<GameRuleException>(() => Do(s, new TurnPage(T0, other.SeatId, 0, 0))).Message);
        s = Do(s, new TurnPage(T0, owner, 0, 0));
        Assert.Same(s, Do(s, new TurnPage(T0, null, 0, 0))); // the TV tapped at the same moment
        var shown = Assert.Single(ParlorProjector.Stage(s, T0).Relay!.Pad!.Pages);
        Assert.Equal(PageKind.Drawing, shown.Kind);
        // What's still to come stays on the server, and so do the other pads.
        Assert.DoesNotContain("guess in step", ViewText.Decoded(GameJson.Serialize(ParlorProjector.Player(s, other.SeatId, T0))));
        Assert.DoesNotContain(s.Relay!.Pads[1].Phrase, ViewText.Decoded(GameJson.Serialize(ParlorProjector.Stage(s, T0))));
    }

    [Fact]
    public void The_pads_owner_picks_a_favorite_page_and_its_author_scores()
    {
        var s = PlayToReveal(Started(3));
        var (owner, ben) = (s.Relay!.Seats[0].SeatId, s.Relay.Seats[1].SeatId);
        Assert.Contains("every page", Assert.Throws<GameRuleException>(() => Do(s, new PickFavorite(T0, owner, 0, 1))).Message);
        s = TurnAll(s);
        Assert.Equal([1, 2], ParlorProjector.Stage(s, T0).Relay!.Pad!.CanPick); // not their own drawing
        Assert.Contains("someone else", Assert.Throws<GameRuleException>(() => Do(s, new PickFavorite(T0, owner, 0, 0))).Message);
        Assert.Contains("their pad", Assert.Throws<GameRuleException>(() => Do(s, new PickFavorite(T0, ben, 0, 2))).Message);
        Assert.Contains("favorite page first", Assert.Throws<GameRuleException>(() => Do(s, new TurnPage(T0, owner, 0, 3))).Message);

        s = Do(s, new PickFavorite(T0, owner, 0, 1));
        Assert.Equal(1, s.FindPlayer(ben)!.Score);
        Assert.Same(s, Do(s, new PickFavorite(T0, owner, 0, 2))); // one favorite a pad
        s = Do(s, new TurnPage(T0, owner, 0, 3));
        Assert.Equal((1, 0), (s.Relay!.OpenPad, s.Relay.Shown));
    }

    [Fact]
    public void The_host_can_hide_a_page_and_then_it_is_on_no_screen()
    {
        var s = PlayToReveal(Started(3));
        s = TurnAll(s);
        s = Do(s, new HidePage(T0, 0, 1, true));
        var view = ParlorProjector.Stage(s, T0).Relay!.Pad!;
        Assert.Equal((true, (string?)null), (view.Pages[1].Hidden, view.Pages[1].Text));
        Assert.Equal([2], view.CanPick);
        Assert.DoesNotContain("guess in step 2", ViewText.Decoded(GameJson.Serialize(ParlorProjector.Player(s, s.Players[0].SeatId, T0))));
        s = Do(s, new HidePage(T0, 0, 1, false));
        Assert.NotNull(ParlorProjector.Stage(s, T0).Relay!.Pad!.Pages[1].Text);
        Assert.Throws<GameRuleException>(() => Do(s, new HidePage(T0, 0, 9, true)));
        Assert.Throws<GameRuleException>(() => Do(Started(3), new HidePage(T0, 0, 0, true))); // nothing's on a screen yet
    }

    // ------------------------------------------------------------------ the evening

    [Fact]
    public void Scores_add_up_over_rounds_and_no_phrase_comes_up_twice()
    {
        var s = Evening(4);
        var seen = new HashSet<string>();
        for (var round = 1; round <= 5; round++)
        {
            s = Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick));
            Assert.Contains("Finish this round", Assert.Throws<GameRuleException>(() => Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick))).Message);
            Assert.All(s.Relay!.Pads, p => Assert.True(seen.Add(p.Phrase), $"“{p.Phrase}” came up twice"));
            s = PlayToReveal(s);
            while (s.Relay!.Stage == RelayStage.Reveal)
            {
                s = TurnAll(s);
                s = Do(s, new PickFavorite(T0, s.Relay!.Seats[s.Relay.OpenPad].SeatId, s.Relay.OpenPad, 2));
                s = Do(s, new TurnPage(T0, null, s.Relay!.OpenPad, s.Relay.Shown));
            }
            Assert.Equal(round * 4, s.Players.Sum(p => p.Score));
        }
        s = Do(s, new EndEvening(T0));
        Assert.Equal((ParlorPhase.Finished, 20), (s.Phase, ParlorProjector.Stage(s, T0).Players.Sum(p => p.Score)));
        Assert.Throws<GameRuleException>(() => Do(s, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick)));
    }

    [Fact]
    public void A_deck_that_runs_out_is_shuffled_and_starts_again()
    {
        var small = Decks with { DoodleRelay = new PromptDeck { Family = ["One", "Two", "Three", "Four"] } };
        var s = Evening(3);
        for (var i = 0; i < 3; i++)
        {
            s = ParlorEngine.Apply(s, small, new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.Quick));
            Assert.Equal(3, s.Relay!.Pads.Select(p => p.Phrase).Distinct().Count());
            s = PlayToEnd(s);
        }
    }

    [Fact]
    public void An_evening_needs_three_players_their_own_phones_and_room_at_the_table()
    {
        Assert.Contains("at least 3", Assert.Throws<GameRuleException>(() => Started(2)).Message);
        Assert.Contains("at most 12", Assert.Throws<GameRuleException>(() => Do(Evening(12), new AddParlorPlayer(T0, Guid.NewGuid(), "Zed", false, false))).Message);
        Assert.Contains("own phone", Assert.Throws<GameRuleException>(() => Do(Evening(1), new AddParlorPlayer(T0, Guid.NewGuid(), "Zed", false, IsLocal: true))).Message);
        Assert.Contains("Pick a game", Assert.Throws<GameRuleException>(() => Do(Evening(3), new StartRound(T0, "chess", Pace.Normal))).Message);
    }

    [Fact]
    public void A_command_never_touches_the_state_it_was_given()
    {
        var s = Started(3);
        var before = GameJson.Serialize(s);
        HandIn(s, 0);
        Assert.Equal(before, GameJson.Serialize(s));
    }

    // ------------------------------------------------------------------ what phones send, and the decks

    [Theory]
    [InlineData(8, 0, new[] { 1, 2 })]       // a color the screens don't have
    [InlineData(0, 3, new[] { 1, 2 })]       // a width they don't have
    [InlineData(0, 0, new[] { 1, 2, 3 })]    // half a point
    [InlineData(0, 0, new[] { 1, 1001 })]    // off the page
    [InlineData(0, 0, new int[0])]
    public void A_drawing_the_screens_could_not_draw_is_refused(int color, int width, int[] points) =>
        Assert.NotNull(Drawing.Problem(new Drawing { Strokes = [new Stroke(color, width, points)] }));

    [Fact]
    public void A_drawing_has_a_limit()
    {
        Assert.Null(Drawing.Problem(new Drawing { Strokes = [new Stroke(0, 0, Enumerable.Repeat(5, Drawing.MaxPoints * 2).ToList())] }));
        Assert.Contains("too many", Drawing.Problem(new Drawing { Strokes = [new Stroke(0, 0, Enumerable.Repeat(5, Drawing.MaxPoints * 2 + 2).ToList())] }));
        Assert.Contains("too many", Drawing.Problem(new Drawing { Strokes = Enumerable.Repeat(new Stroke(0, 0, [1, 1]), Drawing.MaxStrokes + 1).ToList() }));
    }

    [Fact]
    public void The_decks_we_ship_have_no_problems() => Assert.Empty(Decks.Problems());

    [Fact]
    public void A_deck_with_a_mistake_says_what_it_is()
    {
        var problems = new PromptDeck { Family = ["A dog", "a dog", " spaces ", "A wine-tasting cat"], Mature = [] }.Problems();
        Assert.Contains(problems, p => p.Contains("twice"));
        Assert.Contains(problems, p => p.Contains("no spaces"));
        Assert.Contains(problems, p => p.Contains("Family party"));
        Assert.Contains(problems, p => p.Contains("needs at least"));
    }
}
