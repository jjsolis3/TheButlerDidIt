using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

using Did = System.Collections.Generic.Dictionary<(int Player, ButlerDidIt.Parlor.Engine.Feat Feat), int>;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>What's counted of what people do, the titles they go home with, and the records of a group that meets again (#196).</summary>
public class AwardsTests
{
    private static readonly string[] Names = ["Ada", "Ben", "Cleo", "Dev", "Eve", "Finn"];

    private static ParlorState Party(int people, ContentRating rating = ContentRating.Family)
    {
        var s = ParlorEngine.NewEvening(7, rating);
        for (var i = 1; i <= people; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), Names[i - 1], IsHost: i == 1, IsLocal: false));
        return s;
    }

    /// <summary>An evening of rounds that were played by everybody, with what each of them did (by number, from 1).</summary>
    private static ParlorState Played(int people, params Did[] rounds)
    {
        var s = Copy(Party(people));
        s.Phase = ParlorPhase.Playing;
        foreach (var did in rounds)
        {
            var tally = new Tally();
            foreach (var ((player, feat), n) in did) tally.Add(feat, Seat(player), n);
            s.Notes.Add(new() { Round = ++s.Round, GameId = ParlorGames.FlockTogether.Id, Played = [.. s.Players.Select(p => p.SeatId)], Feats = tally.Counts,
                Winners = [.. s.Players.Where(p => did.ContainsKey((int.Parse($"{p.SeatId}"[^2..]), Feats.RoundsWon))).Select(p => new RoundSeat(p.SeatId, p.Name))] });
        }
        return s;
    }

    private static Dictionary<string, string> Titles(ParlorState s) => Awards.Give(s).ToDictionary(t => t.Name, t => t.Title);

    // ------------------------------------------------------------------ counting

    private static Dictionary<string, int> Counted(IParlorRound round, int player)
    {
        var tally = new Tally();
        Feats.Read(round, tally);
        return tally.Counts.GetValueOrDefault(Seat(player)) ?? [];
    }

    private static List<RoundSeat> Seats(int n) => [.. Enumerable.Range(1, n).Select(i => new RoundSeat(Seat(i), Names[i - 1]))];

    [Fact]
    public void A_round_says_what_everybody_did_in_it()
    {
        var flock = new FlockRound { Seats = Seats(3), Feathers = new() { [Seat(1)] = 4, [Seat(2)] = 0 }, Odd = [new("?", "Ben", "x"), new("?", "Ben", "y"), new("?", "Somebody who left", "z")] };
        Assert.Equal(new() { ["feathers"] = 4 }, Counted(flock, 1));
        Assert.Equal(new() { ["odd"] = 2 }, Counted(flock, 2));

        var blend = new BlendRound { Seats = Seats(3), Impostor = Seat(1), Outcome = BlendOutcome.GotAway, Votes = new() { [Seat(1)] = Seat(2), [Seat(2)] = Seat(1), [Seat(3)] = Seat(2) } };
        Assert.Equal(new() { ["bluffed"] = 1 }, Counted(blend, 1));
        Assert.Equal(new() { ["spotted"] = 1 }, Counted(blend, 2));
        Assert.Empty(Counted(blend, 3));
        blend.Outcome = BlendOutcome.Caught;
        Assert.Empty(Counted(blend, 1));

        var butler = new ButlerRound { Seats = Seats(4), Sides = [new() { ClueGiver = Seat(1) }, new() { ClueGiver = Seat(3) }], Clues = [new() { Side = 0, Found = 2 }, new() { Side = 1, Found = 0 }, new() { Side = 0, Found = 3 }] };
        Assert.Equal(new() { ["doors"] = 5 }, Counted(butler, 1));
        Assert.Empty(Counted(butler, 3));

        Assert.Equal(new() { ["laughs"] = 6 }, Counted(new WitRound { Seats = Seats(3), Laughs = new() { [Seat(2)] = 6 } }, 2));

        var house = new HouseRound { Seats = Seats(4), Outcome = HouseOutcome.GotAway, Cellar = [Seat(2)], Parts = new() { [Seat(1)] = HousePart.Culprit, [Seat(2)] = HousePart.Culprit, [Seat(3)] = HousePart.Guest, [Seat(4)] = HousePart.Inspector } };
        Assert.Equal(new() { ["gotAway"] = 1 }, Counted(house, 1));
        Assert.Empty(Counted(house, 2)); // they were in the cellar
        house.Outcome = HouseOutcome.Caught;
        Assert.Empty(Counted(house, 1));

        var pinch = new PinchRound { Seats = Seats(3), Fooled = new() { [Seat(1)] = 3 }, Found = new() { [Seat(1)] = 1, [Seat(2)] = 4 } };
        Assert.Equal(new() { ["fooled"] = 3, ["truths"] = 1 }, Counted(pinch, 1));

        var between = new BetweenRound
        {
            Seats = Seats(3), Index = 1,
            Turns =
            [
                new() { SeatId = Seat(1), Point = 40, ForClue = 3, Markers = new() { [Seat(2)] = 40, [Seat(3)] = 90 } },
                new() { SeatId = Seat(2), Point = 10, ForClue = 0, Markers = new() { [Seat(1)] = 80, [Seat(3)] = 11 } },
                new() { SeatId = Seat(3), Point = 10, Markers = new() { [Seat(1)] = 10 } }, // it never came to this one
            ],
        };
        Assert.Equal(new() { ["clear"] = 3 }, Counted(between, 1));
        Assert.Equal(new() { ["spotOn"] = 1 }, Counted(between, 2));
        Assert.Equal(new() { ["spotOn"] = 1 }, Counted(between, 3));

        Assert.Equal(new() { ["caught"] = 2, ["catches"] = 1 }, Counted(new CheatRound { Seats = Seats(3), Caught = new() { [Seat(1)] = 2 }, Catches = new() { [Seat(1)] = 1 } }, 1));
    }

    [Fact]
    public void Right_answers_are_counted_and_the_fastest_is_kept()
    {
        var s = Do(Party(2), new StartRound(T0, ParlorGames.RingForService.Id, Pace.NoClock));
        for (var q = 0; q < 2; q++)
        {
            s = Do(s, new GoOn(T0, null, s.Round, s.Ring!.Index));
            var at = RingForService.OpensAt(s.Ring!).AddMilliseconds(1_100);
            var right = s.Ring!.Now!.Right;
            s = Do(s, new AnswerRing(at, Seat(1), s.Round, s.Ring.Index, right, 900 + 100 * q));
            s = Do(s, new AnswerRing(at, Seat(2), s.Round, s.Ring!.Index, (right + 1) % 4, 300));
        }
        Assert.Equal((2, 900), (s.Tally.Counts[Seat(1)][Feats.Knew.Id], s.Tally.Counts[Seat(1)][Feats.Fastest.Id]));
        Assert.DoesNotContain(Seat(2), s.Tally.Counts.Keys); // quick, and wrong
    }

    [Fact]
    public void Phrases_and_slips_are_counted_as_they_happen()
    {
        var s = Do(Party(4), new StartRound(T0, ParlorGames.SlipUp.Id, Pace.Normal));
        Guid Who(SlipRole role) => s.Slip!.Seats.Select(x => x.SeatId).First(x => SlipUp.RoleOf(s.Slip, x) == role);
        var (describer, buzzer) = (Who(SlipRole.Describer), Who(SlipRole.Buzzer));
        s = Do(s, new BeginTurn(T0, describer, s.Round, 0));
        s = Do(s, new PhraseDone(T0, describer, s.Round, 0, 1, Guessed: true));
        s = Do(s, new PhraseDone(T0, describer, s.Round, 0, 2, Guessed: false)); // skipped
        foreach (var (card, slip) in new[] { (3, false), (3, true) })
        {
            s = Do(s, new Buzz(T0, buzzer, s.Round, 0, card));
            s = Do(s, new SettleBuzz(T0, null, s.Round, 0, card, slip));
        }
        Assert.Equal((1, 1), (s.Tally.Counts[describer][Feats.Explained.Id], s.Tally.Counts[buzzer][Feats.Heard.Id]));
    }

    [Fact]
    public void Cards_are_counted_hand_by_hand()
    {
        // Two people play every card game to the end, by what the hints say.
        var seen = new HashSet<string>();
        foreach (var game in new[] { ParlorGames.CrazyEights, ParlorGames.Cheat, ParlorGames.Blackjack })
        {
            var s = Started(game, 2, bots: 1, hands: 8, pace: Pace.NoClock);
            for (var i = 0; i < 5_000 && !s.Current!.IsOver; i++) s = PlayOn(s);
            var note = Assert.Single(s.Notes);
            Assert.All(note.Feats.Keys, x => Assert.Contains(x, s.Players.Select(p => p.SeatId))); // what bots did is nobody's business
            seen.UnionWith(note.Feats.Values.SelectMany(x => x.Keys));
            Assert.Equal(s.Players.Sum(p => p.Score), note.Feats.Values.Sum(x => x.GetValueOrDefault(Feats.Points.Id)));
            Assert.Empty(Do(s, new StartRound(T0, ParlorGames.RingForService.Id, Pace.NoClock)).Tally.Counts); // and the next round starts from nothing
        }
        Assert.Subset(seen, new HashSet<string> { Feats.WentOut.Id, Feats.Chips.Id, Feats.BestHandAtBlackjack.Id, Feats.RoundsWon.Id, Feats.Points.Id });
    }

    [Fact]
    public void Winning_against_bots_alone_is_not_winning_a_round()
    {
        var s = Started(ParlorGames.CrazyEights, 1, bots: 2, hands: 1, pace: Pace.NoClock);
        while (!s.Current!.IsOver) s = PlayOn(s);
        Assert.DoesNotContain(s.Notes[0].Feats.Values, x => x.ContainsKey(Feats.RoundsWon.Id));
    }

    [Fact]
    public void Every_screen_keeps_the_count_to_itself_until_the_round_is_over()
    {
        var s = Copy(Do(Party(4), new StartRound(T0, ParlorGames.NobodyLeaves.Id, Pace.Normal)));
        var before = (Json(ParlorProjector.Stage(s, T0)), Json(Phone(s, Seat(1))));
        s.Tally.Add(Feats.Accused, Seat(2)); // it would say who the culprit is
        Assert.Equal(before, (Json(ParlorProjector.Stage(s, T0)), Json(Phone(s, Seat(1)))));
    }

    // ------------------------------------------------------------------ titles

    [Fact]
    public void Everybody_who_played_goes_home_with_one_title_and_no_title_goes_twice()
    {
        var s = Played(5,
            new() { [(1, Feats.Laughs)] = 9, [(2, Feats.Laughs)] = 4, [(1, Feats.Fooled)] = 5, [(2, Feats.Fooled)] = 4 },
            new() { [(3, Feats.Knew)] = 7, [(4, Feats.Knew)] = 1 });
        var titles = Awards.Give(s);
        Assert.Equal(5, titles.Count);
        Assert.Equal(5, titles.Select(t => t.SeatId).Distinct().Count());
        Assert.Equal(5, titles.Select(t => t.Title).Distinct().Count());
        // Nine laughs to four is further ahead than five to four.
        Assert.Equal((Feats.Laughs.Title, "got 9 laughs"), titles.Where(t => t.Name == "Ada").Select(t => (t.Title, t.Why)).Single());
        Assert.Equal(Feats.Knew.Title, titles.Single(t => t.Name == "Cleo").Title);
        Assert.Equal(titles.Select(t => t.Title), Awards.Give(s).Select(t => t.Title)); // the same every time
    }

    [Fact]
    public void Nobody_who_led_something_goes_without_because_of_somebody_who_led_more()
    {
        // Ada is furthest ahead in feathers, and as good as Ben at the only thing he leads.
        var s = Played(4, new Did { [(1, Feats.Feathers)] = 9, [(1, Feats.Truths)] = 3, [(2, Feats.Truths)] = 3, [(1, Feats.Laughs)] = 5, [(3, Feats.Laughs)] = 5 });
        var titles = Titles(s);
        Assert.Equal((Feats.Feathers.Title, Feats.Truths.Title, Feats.Laughs.Title), (titles["Ada"], titles["Ben"], titles["Cleo"]));
    }

    [Fact]
    public void A_little_of_something_or_what_everybody_did_earns_no_title()
    {
        var s = Played(3, new Did { [(1, Feats.Laughs)] = Feats.Laughs.AtLeast - 1, [(1, Feats.Feathers)] = 6, [(2, Feats.Feathers)] = 6, [(3, Feats.Fastest)] = 9_000 });
        Assert.DoesNotContain(Titles(s).Values, t => Feats.All.Any(f => f.Title == t));
        s = Played(3, new Did { [(3, Feats.Fastest)] = 1_400, [(1, Feats.Fastest)] = 2_000 });
        Assert.Equal(("Quick on the Bell", "had the right answer in 1.4 seconds"), Awards.Give(s).Where(t => t.Name == "Cleo").Select(t => (t.Title, t.Why)).Single()); // less is more
    }

    [Fact]
    public void Winning_rounds_in_a_row_counts_the_rounds_somebody_was_in()
    {
        Did Won(int player) => new() { [(player, Feats.RoundsWon)] = 1 };
        var s = Played(4, Won(1), Won(1), Won(2), Won(1), Won(3), Won(1));
        Assert.DoesNotContain(Titles(s).Values, t => t == Feats.InARow.Title && Titles(s)["Ada"] != t);
        Assert.Equal(2, Awards.Evening(s.Notes).Counts[Seat(1)][Feats.InARow.Id]);
        // Ada wasn't in the fifth round, so she hasn't lost it either.
        s.Notes[4].Played.Remove(Seat(1));
        s.Notes[2].Played.Remove(Seat(1));
        Assert.Equal(4, Awards.Evening(s.Notes).Counts[Seat(1)][Feats.InARow.Id]);
    }

    [Fact]
    public void Titles_are_for_those_who_played_and_come_with_the_end_of_the_evening()
    {
        var s = Played(3, new Did { [(1, Feats.Laughs)] = 9 });
        s.Notes[0].Played.Remove(Seat(3)); // came for the food
        (s.Players[0].Score, s.Players[1].Score) = (3, 5);
        Assert.Empty(ParlorProjector.Stage(s, T0).Titles);
        s = Do(s, new EndEvening(T0));
        Assert.Equal(["Ada", "Ben"], ParlorProjector.Stage(s, T0).Titles.Select(t => t.Name)); // the winner's comes last
        Assert.Equal(["Ada", "Ben"], ParlorProjector.Recap(s).Titles.Select(t => t.Name));
        Assert.DoesNotContain("seatId", Json(ParlorProjector.Recap(s)), StringComparison.OrdinalIgnoreCase);

        Assert.Empty(Do(Party(3), new EndEvening(T0)).Titles); // nothing was played
    }

    [Fact]
    public void The_butler_hears_about_the_titles_when_it_says_goodbye()
    {
        var s = Do(Do(Played(3, new Did { [(1, Feats.Laughs)] = 9 }), new UseAiHost(T0, On: true, Voice: false)), new EndEvening(T0));
        Assert.Contains(s.Cues[^1].Facts, f => f.Contains("Ada, “Funniest at the Table” (got 9 laughs)"));
    }

    [Fact]
    public void Titles_and_records_can_be_read_out_at_a_family_party()
    {
        foreach (var feat in Feats.All)
        {
            var texts = new[] { feat.Title, feat.Record, feat.Did(1), feat.Did(5), feat.Write(5) }.OfType<string>().ToList();
            Assert.Empty(DeckChecks.ForFamilies(texts));
            Assert.All(texts, t => Assert.InRange(t.Length, 1, 90));
        }
        Assert.Equal(Feats.All.Count, Feats.All.Select(f => f.Id).Distinct().Count());
        Assert.Equal(typeof(Feats).GetFields().Count(f => f.FieldType == typeof(Feat)), Feats.All.Count); // none forgotten
        Assert.Equal(Feats.All.Count(f => f.Title is not null), Feats.All.Select(f => f.Title).OfType<string>().Distinct().Count());
        // With twelve people who did nothing worth mentioning, there's still one for everybody.
        var s = Copy(Evening(12));
        s.Notes.Add(new() { Round = 1, GameId = ParlorGames.FlockTogether.Id, Played = [.. s.Players.Select(p => p.SeatId)] });
        var titles = Awards.Give(s);
        Assert.Equal(12, titles.Select(t => t.Title).Distinct().Count());
        Assert.Empty(DeckChecks.ForFamilies(titles.SelectMany(t => new[] { t.Title, t.Why })));
    }

    // ------------------------------------------------------------------ records

    private static PastEvening Before(string name, int daysAgo, params (Feat Feat, int N)[] did) => new(name, T0.AddDays(-daysAgo), did.ToDictionary(x => x.Feat.Id, x => x.N));
    private static SeasonSoFar Group(params PastEvening[] evenings) => new(Guid.NewGuid(), "Friday crew", 1, [], Records.SoFar(evenings));

    [Fact]
    public void A_group_keeps_the_best_of_every_evening_under_one_name()
    {
        var people = Records.SoFar(
        [
            Before("Ada", 14, (Feats.Laughs, 7), (Feats.Fastest, 1_500), (Feats.NightsWon, 1)),
            Before(" ada", 7, (Feats.Laughs, 5), (Feats.Fastest, 1_200), (Feats.NightsWon, 1)),
            Before("Ben", 7, (Feats.Laughs, 7), (Feats.NightsWon, 1)),
        ]);
        Assert.Equal(2, people.Count);
        var records = Records.Of(people).ToDictionary(r => r.Feat);
        Assert.Equal((7, T0.AddDays(-14)), (records[Feats.Laughs].Value, records[Feats.Laughs].On)); // since she first did it
        Assert.Equal([" ada", "Ben"], records[Feats.Laughs].Who);
        Assert.Equal(1_200, records[Feats.Fastest].Value); // less is more
        Assert.Equal(2, records[Feats.NightsWon].Value); // these add up
        Assert.DoesNotContain(records.Keys, f => f.Record is null);
        Assert.Equal("1.2 seconds", ParlorProjector.Record(records[Feats.Fastest]).Value);
    }

    [Fact]
    public void A_broken_record_is_news_once_and_again_at_the_end()
    {
        var season = Group(Before("Ben", 7, (Feats.Laughs, 7), (Feats.Knew, 3)), Before("Ada", 7, (Feats.Laughs, 2)));
        var s = Played(3, new Did { [(1, Feats.Laughs)] = 4, [(1, Feats.Knew)] = 3 });
        Assert.Empty(ParlorProjector.Stage(s, T0, season).Records); // three right is as many as Ben had: not broken

        var second = Played(3, new Did { [(1, Feats.Laughs)] = 4 }, new() { [(1, Feats.Laughs)] = 4 });
        var news = Assert.Single(ParlorProjector.Stage(second, T0, season).Records);
        Assert.Equal(("Most laughs in one evening", "8", "7"), (news.Title, news.Value, news.Was));
        Assert.Equal(("Ada", "Ben"), (Assert.Single(news.Who), Assert.Single(news.WasWho!)));

        var third = Played(3, new Did { [(1, Feats.Laughs)] = 4 }, new() { [(1, Feats.Laughs)] = 4 }, new() { [(1, Feats.Laughs)] = 1 });
        Assert.Empty(ParlorProjector.Stage(third, T0, season).Records); // they've heard
        Assert.Equal("9", Assert.Single(ParlorProjector.Stage(Do(third, new EndEvening(T0)), T0, season).Records).Value);

        // Nothing to break on a group's first evening, nor without a group.
        Assert.Empty(ParlorProjector.Stage(Do(third, new EndEvening(T0)), T0, Group()).Records);
        Assert.Empty(ParlorProjector.Stage(Do(third, new EndEvening(T0)), T0).Records);
    }

    [Fact]
    public void What_adds_up_over_the_evenings_is_broken_by_all_of_them_together()
    {
        var season = Group(Before("Ada", 7, (Feats.NightsWon, 2)), Before("Ben", 7, (Feats.NightsWon, 2)), Before("Cleo", 7, (Feats.NightsWon, 1)));
        Assert.Empty(ParlorProjector.Stage(Played(3, new Did { [(3, Feats.NightsWon)] = 1 }), T0, season).Records);
        var news = Assert.Single(ParlorProjector.Stage(Played(3, new Did { [(2, Feats.NightsWon)] = 1 }), T0, season).Records);
        Assert.Equal(("3", "Ben"), (news.Value, Assert.Single(news.Who)));
    }

    [Fact]
    public void Everybodys_own_phone_says_what_they_did_better_than_ever()
    {
        var season = Group(Before("Ada", 7, (Feats.Laughs, 3), (Feats.Knew, 8)), Before("Ben", 7, (Feats.Laughs, 30)));
        var s = Do(Played(3, new Did { [(1, Feats.Laughs)] = 6, [(1, Feats.Knew)] = 2, [(3, Feats.Laughs)] = 9 }), new EndEvening(T0));
        var best = Assert.Single(ParlorProjector.Player(s, Seat(1), T0, season).Bests);
        Assert.Equal(("Most laughs in one evening", "6", "3"), (best.Title, best.Value, best.Was));
        Assert.Empty(ParlorProjector.Player(s, Seat(3), T0, season).Bests); // her first evening
    }

    [Fact]
    public void What_an_older_version_counted_is_passed_over()
    {
        var people = Records.SoFar([new("Ada", T0, new Dictionary<string, int> { ["juggling"] = 12, [Feats.Laughs.Id] = 3 })]);
        Assert.Equal([Feats.Laughs.Id], people[0].Bests.Keys);
        var tally = new Tally();
        tally.Add(new Tally { Counts = new() { [Seat(1)] = new() { ["juggling"] = 3 } } });
        Assert.Empty(tally.Counts);
    }

    [Fact]
    public void An_evening_from_before_there_were_titles_ends_as_well()
    {
        var s = Do(Party(3), new StartRound(T0, ParlorGames.DoodleRelay.Id, Pace.NoClock));
        s.Notes.Add(new() { Round = 1, GameId = ParlorGames.DoodleRelay.Id });
        var json = Json(s).Replace(",\"feats\":{}", "").Replace(",\"tally\":{\"counts\":{}}", "").Replace(",\"titles\":[]", "").Replace(",\"votesHeld\":0", "").Replace(",\"nextBy\":\"host\"", "");
        Assert.DoesNotContain("tally", json);
        var old = Do(GameJson.Deserialize<ParlorState>(json), new EndEvening(T0));
        Assert.Empty(old.Titles); // it doesn't know who played
    }
}
