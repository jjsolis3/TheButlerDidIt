using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Nobody Leaves This House (#178): what the night brings, how the day ends, and that no screen gives anybody away.</summary>
public class NobodyLeavesTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    private static Guid Seat(int i) => Guid.Parse($"00000000-0000-0000-0000-{i + 1:D12}");

    /// <summary>On the first night, with the briefing done.</summary>
    private static ParlorState Started(int players, Pace pace = Pace.Normal, long seed = 7, PersonalDeck? deck = null, bool host = false)
    {
        var s = Briefed(players, pace, seed, deck, host);
        return Do(s, new GoOn(T0, null, s.Round, 0));
    }

    private static ParlorState Briefed(int players, Pace pace = Pace.Normal, long seed = 7, PersonalDeck? deck = null, bool host = false)
    {
        var s = ParlorEngine.NewEvening(seed, ContentRating.Family, deck);
        for (var i = 0; i < players; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i + 1}", IsHost: i == 0, IsLocal: false));
        if (host) s = Do(s, new UseAiHost(T0, On: true, Voice: false));
        return Do(s, new StartRound(T0, ParlorGames.NobodyLeaves.Id, pace));
    }

    private static HouseView View(ParlorState s) => ParlorProjector.Stage(s, T0).House!;
    private static HousePartView? Part(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0).House;
    private static Guid The(ParlorState s, HousePart part) => s.House!.Parts.First(p => p.Value == part).Key;
    private static List<Guid> Guests(ParlorState s) => s.House!.Upstairs.Where(x => s.House.Parts[x] == HousePart.Guest).ToList();
    private static string NameOf(ParlorState s, Guid seat) => s.House!.Seats.First(x => x.SeatId == seat).Name;

    private static ParlorState Tap(ParlorState s, Guid seat, Guid target) => Do(s, new TapName(T0, seat, s.Round, s.House!.Night, target));
    private static ParlorState Vote(ParlorState s, Guid seat, Guid? target) => Do(s, new VoteToCellar(T0, seat, s.Round, s.House!.Night, target));
    private static ParlorState Knock(ParlorState s, Guid seat, Guid target) => Do(s, new KnockFor(T0, seat, s.Round, s.House!.Night, target));
    private static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    private static ParlorState Next(ParlorState s) => Do(s, new GoOn(T0, null, s.Round, s.House!.Night));

    /// <summary>The whole night: what's given for a part, and for everybody else somebody who doesn't matter.</summary>
    private static ParlorState Night(ParlorState s, Guid? culprit = null, Guid? inspector = null, Guid? housekeeper = null, Guid? guests = null)
    {
        var r = s.House!;
        foreach (var seat in r.Upstairs.ToList())
        {
            var wish = r.Parts[seat] switch { HousePart.Culprit => culprit, HousePart.Inspector => inspector, HousePart.Housekeeper => housekeeper, _ => guests };
            s = Tap(s, seat, wish is { } w && w != seat ? w : r.Upstairs.First(x => x != seat && x != NobodyLeaves.NotTonight(r, seat) && r.Parts[x] != HousePart.Culprit));
        }
        return s;
    }

    /// <summary>Everybody votes for one person, and they vote for nobody.</summary>
    private static ParlorState Day(ParlorState s, Guid? against)
    {
        foreach (var seat in s.House!.Upstairs.ToList()) s = Vote(s, seat, seat == against ? null : against);
        return s;
    }

    // ------------------------------------------------------------------ the briefing (#187)

    [Fact]
    public void The_first_night_waits_until_everyone_has_read_their_card()
    {
        var s = Briefed(5);
        Assert.Equal((HouseStage.Briefing, T0.AddSeconds(90), 0), (View(s).Stage, View(s).Deadline!.Value, View(s).Loot.Count));
        // There's a card to read, and nothing to tap yet.
        Assert.All(s.Players, p => Assert.Equal((true, false, false), (Part(s, p.SeatId)!.CanReady, Part(s, p.SeatId)!.CanTap, Part(s, p.SeatId)!.CanGoOn)));
        Assert.Same(s, Tap(s, Seat(0), Seat(1)));
        for (var i = 0; i < 4; i++) s = Do(s, new HaveReadCard(T0, Seat(i), 1));
        Assert.Equal([true, true, true, true, false], View(s).Seats.Select(x => x.Ready));
        Assert.Same(s, Do(s, new HaveReadCard(T0, Seat(0), 1)));
        var night = Do(s, new HaveReadCard(T0, Seat(4), 1));
        Assert.Equal((HouseStage.Night, 1, T0.AddSeconds(60)), (View(night).Stage, View(night).Night, View(night).Deadline!.Value));
        Assert.Same(night, Do(night, new GoOn(T0, null, 1, 0))); // the host's tap, a moment too late

        // Somebody who never gets to it doesn't hold up the others: the clock, the host, or their leaving.
        Assert.Equal(HouseStage.Night, View(TimeUp(s)).Stage);
        Assert.Equal(HouseStage.Night, View(Do(s, new GoOn(T0, null, 1, 0))).Stage);
        var guest = Guests(s)[0];
        var others = Briefed(5);
        foreach (var p in others.Players.Where(p => p.SeatId != guest).ToList()) others = Do(others, new HaveReadCard(T0, p.SeatId, 1));
        Assert.Equal(HouseStage.Night, View(Do(others, new RemoveParlorPlayer(T0, guest))).Stage);
        // A player can't cut the others' reading short.
        var free = Briefed(5, Pace.NoClock);
        Assert.Null(ParlorEngine.NextDueAt(free));
        Assert.Throws<GameRuleException>(() => Do(free, new GoOn(T0, Seat(0), 1, 0)));
    }

    // ------------------------------------------------------------------ who's who

    [Theory]
    [InlineData(4, 1, 2)]
    [InlineData(6, 1, 3)]
    [InlineData(7, 2, 3)]
    [InlineData(8, 2, 3)]
    [InlineData(12, 2, 5)]
    public void Everyone_gets_a_part(int players, int culprits, int nights)
    {
        for (var seed = 1; seed <= 10; seed++)
        {
            var r = Started(players, seed: seed).House!;
            Assert.Equal((players, nights, nights), (r.Parts.Count, r.Nights, r.Loot.Distinct().Count()));
            Assert.Equal([culprits, 1, 1, players - culprits - 2], new[] { HousePart.Culprit, HousePart.Inspector, HousePart.Housekeeper, HousePart.Guest }.Select(p => r.Parts.Values.Count(x => x == p)));
        }
        Assert.Throws<GameRuleException>(() => Started(3));
    }

    [Fact]
    public void Two_culprits_know_each_other()
    {
        var s = Started(8);
        var culprits = s.House!.Culprits.ToList();
        Assert.Equal(NameOf(s, culprits[1]), Assert.Single(Part(s, culprits[0])!.Partners));
        Assert.Equal(NameOf(s, culprits[0]), Assert.Single(Part(s, culprits[1])!.Partners));
        Assert.Equal(2, View(s).Culprits);
        Assert.Throws<GameRuleException>(() => Tap(s, culprits[0], culprits[1]));
    }

    // ------------------------------------------------------------------ the night

    [Fact]
    public void On_the_first_night_only_the_silver_goes()
    {
        var s = Started(4);
        Assert.Equal((HouseStage.Night, 1, 2, T0.AddSeconds(60), 0), (View(s).Stage, View(s).Night, View(s).Nights, View(s).Deadline, View(s).Loot.Count));
        var (culprit, inspector, guest) = (The(s, HousePart.Culprit), The(s, HousePart.Inspector), The(s, HousePart.Guest));
        Assert.True(Part(s, culprit)!.Practice);
        Assert.False(Part(s, inspector)!.Practice);

        s = Tap(s, guest, culprit);
        Assert.Equal((1, 4, culprit, false), (View(s).Tapped, View(s).Upstairs, Part(s, guest)!.Tapped, Part(s, guest)!.CanTap));
        Assert.Same(s, Tap(s, guest, inspector)); // a tap is final
        Assert.Throws<GameRuleException>(() => Tap(s, culprit, culprit));
        Assert.Throws<GameRuleException>(() => Tap(s, culprit, Seat(9)));
        s = Tap(Tap(Tap(s, culprit, guest), inspector, culprit), The(s, HousePart.Housekeeper), guest);

        Assert.Equal((HouseStage.Day, 1, T0.AddSeconds(150)), (View(s).Stage, View(s).Night, View(s).Deadline));
        Assert.Equal(s.House!.Loot[0], Assert.Single(View(s).Loot));
        Assert.Null(View(s).News!.Taken);
        Assert.Equal(NameOf(s, culprit), Assert.Single(View(s).News!.Suspects));
        Assert.All(View(s).Seats, x => Assert.False(x.InCellar));
        Assert.Empty(Part(s, The(s, HousePart.Housekeeper))!.Saved); // there was nothing to save them from
        Assert.Equal(new HouseFindingView(1, NameOf(s, culprit), true), Assert.Single(Part(s, inspector)!.Findings));
    }

    [Fact]
    public void After_that_somebody_is_found_in_the_cellar_unless_the_housekeeper_sat_with_them()
    {
        var s = Next(Day(Night(Started(8)), null));
        Assert.Equal((HouseStage.Night, 2, T0.AddSeconds(30)), (View(s).Stage, View(s).Night, View(s).Deadline));
        Assert.Null(View(s).News);
        var (guest, keeper) = (Guests(s)[0], The(s, HousePart.Housekeeper));
        var wanted = s.House!.Culprits.First();

        var taken = Night(s, culprit: guest, housekeeper: wanted);
        Assert.Equal((NameOf(s, guest), HousePart.Guest), (View(taken).News!.Taken, View(taken).News!.Part));
        Assert.Contains(NameOf(s, guest), View(taken).News!.Line);
        Assert.Equal((true, HousePart.Guest), (View(taken).Seats.First(x => x.SeatId == guest).InCellar, View(taken).Seats.First(x => x.SeatId == guest).Part));
        Assert.Equal(2, View(taken).Loot.Count);

        var kept = Night(s, culprit: guest, housekeeper: guest);
        Assert.Null(View(kept).News!.Taken);
        Assert.Equal(NameOf(s, guest), Assert.Single(Part(kept, keeper)!.Saved));
        // The TV doesn't say that somebody was saved, or who: only that nobody is missing.
        Assert.Contains(View(kept).News!.Line, Decks.NobodyLeaves.Quiet);

        // Not the same one two nights in a row.
        var again = Next(Day(kept, null));
        Assert.Equal(guest, Part(again, keeper)!.NotTonight);
        Assert.Null(Part(again, guest)!.NotTonight);
        Assert.Throws<GameRuleException>(() => Tap(again, keeper, guest));
    }

    [Fact]
    public void The_inspector_learns_one_thing_a_night_and_nothing_from_the_cellar()
    {
        // At a table of six, they start on the second night.
        var s = Started(6);
        var (inspector, culprit) = (The(s, HousePart.Inspector), The(s, HousePart.Culprit));
        Assert.True(Part(s, inspector)!.Practice);
        s = Night(s, inspector: culprit);
        Assert.Empty(Part(s, inspector)!.Findings);

        s = Next(Day(s, null));
        Assert.False(Part(s, inspector)!.Practice);
        var guest = Guests(s)[0];
        var learned = Night(s, culprit: guest, inspector: culprit);
        Assert.Equal(new HouseFindingView(2, NameOf(s, culprit), true), Assert.Single(Part(learned, inspector)!.Findings));
        // Looking into the room of somebody who's gone by the morning still says what they are.
        Assert.Equal(new HouseFindingView(2, NameOf(s, guest), false), Assert.Single(Part(Night(s, culprit: guest, inspector: guest), inspector)!.Findings));
        Assert.Empty(Part(Night(s, culprit: inspector, inspector: culprit), inspector)!.Findings);
    }

    [Fact]
    public void A_night_ends_with_whoever_has_tapped()
    {
        var s = Next(Day(Night(Started(5, Pace.Quick)), null));
        Assert.Equal(T0.AddSeconds(20) + ParlorEngine.Grace, ParlorEngine.NextDueAt(s));
        // The culprit has fallen asleep, and so has everybody else.
        s = TimeUp(s);
        Assert.Equal((HouseStage.Day, null, 0), (View(s).Stage, View(s).News!.Taken, View(s).News!.Suspects.Count));
        // And nobody votes either.
        s = TimeUp(s);
        Assert.Equal((HouseStage.Verdict, null), (View(s).Stage, View(s).Sent));
        Assert.Equal(3, View(TimeUp(s)).Night);
    }

    [Fact]
    public void A_room_that_suspects_everybody_suspects_nobody()
    {
        var s = Started(8);
        var guests = Guests(s);
        Assert.Equal(4, guests.Count);
        var others = s.House!.Seats.Select(x => x.SeatId).Except(guests).ToList();
        // Each of the four has another suspect, which is four names with one tap each.
        for (var i = 0; i < 4; i++) s = Tap(s, guests[i], others[i]);
        foreach (var seat in others) s = Tap(s, seat, guests[0]);
        Assert.Empty(View(s).News!.Suspects);

        // Two and two is worth saying. What the others tapped isn't a suspicion, so it doesn't count.
        s = Started(8);
        for (var i = 0; i < 4; i++) s = Tap(s, guests[i], others[i / 2]);
        foreach (var seat in others) s = Tap(s, seat, guests[0]);
        Assert.Equal(others.Take(2).Select(x => NameOf(s, x)).Order(), View(s).News!.Suspects.Order());
    }

    // ------------------------------------------------------------------ the day

    [Fact]
    public void Whoever_has_the_most_votes_goes_to_the_cellar_and_everyone_hears_what_they_were()
    {
        var s = Night(Started(6));
        var (keeper, others) = (The(s, HousePart.Housekeeper), s.House!.Upstairs.Where(x => x != The(s, HousePart.Housekeeper)).ToList());
        s = Vote(s, others[0], keeper);
        Assert.Same(s, Vote(s, others[0], others[1])); // a vote is final
        Assert.Throws<GameRuleException>(() => Vote(s, others[1], others[1]));
        Assert.True(View(s).Seats.First(x => x.SeatId == others[0]).Voted);
        Assert.All(View(s).Seats, x => Assert.Null(x.Vote)); // for whom is told at the end
        s = Vote(Vote(Vote(Vote(s, others[1], keeper), others[2], null), others[3], keeper), others[4], others[0]);
        Assert.Equal(HouseStage.Day, View(s).Stage);
        s = Vote(s, keeper, null);
        Assert.Equal((HouseStage.Verdict, T0.AddSeconds(12)), (View(s).Stage, View(s).Deadline));
        Assert.Equal(new HouseSentView(NameOf(s, keeper), HousePart.Housekeeper), View(s).Sent);
        Assert.Equal(["nobody", "nobody"], View(s).Seats.Where(x => x.Vote == "nobody").Select(x => x.Vote!));
        Assert.Equal(3, View(s).Seats.Count(x => x.Vote == NameOf(s, keeper)));
    }

    [Fact]
    public void Nobody_goes_when_the_room_cannot_agree()
    {
        var day = Night(Started(6));
        var up = day.House!.Upstairs.ToList();
        // A tie between two of them, and then one between somebody and nobody.
        foreach (var votes in new Guid?[][] { [up[1], up[0], up[0], up[1], null, null], [null, up[0], up[0], up[0], null, null], [null, up[0], up[0], null, null, up[1]] })
        {
            var s = day;
            for (var i = 0; i < 6; i++) s = Vote(s, up[i], votes[i]);
            Assert.Equal((HouseStage.Verdict, null), (View(s).Stage, View(s).Sent));
            Assert.Equal(6, View(s).Upstairs);
        }
    }

    [Fact]
    public void The_cellar_still_plays()
    {
        var s = Night(Started(6));
        var gone = Guests(s)[0];
        s = Night(Next(Day(s, gone)));
        Assert.True(Part(s, gone)!.CanKnock);
        Assert.False(Part(s, gone)!.CanVote);
        Assert.Same(s, Vote(s, gone, The(s, HousePart.Culprit)));
        var up = s.House!.Upstairs.ToList();
        Assert.Same(s, Knock(s, up[0], up[1])); // only from down there
        Assert.Throws<GameRuleException>(() => Knock(s, gone, gone));
        s = Knock(Knock(s, gone, up[0]), gone, up[1]); // they can change their mind
        Assert.Equal((up[1], NameOf(s, up[1])), (Part(s, gone)!.Knock, View(s).Seats.First(x => x.SeatId == gone).Knock));
        // At night there's nothing to hear, and the next day starts anew.
        s = Next(Day(s, null));
        if (!s.BetweenRounds)
        {
            Assert.Same(s, Tap(s, gone, up[0]));
            Assert.All(View(s).Seats, x => Assert.Null(x.Knock));
        }
    }

    // ------------------------------------------------------------------ how it ends

    [Fact]
    public void The_guests_win_once_every_culprit_is_in_the_cellar()
    {
        var s = Night(Started(8));
        var culprits = s.House!.Culprits.ToList();
        s = Next(Day(s, culprits[0]));
        Assert.False(s.BetweenRounds); // there's another one
        var (guest, doubter) = (Guests(s)[0], The(s, HousePart.Inspector));
        s = Night(s, culprit: guest, housekeeper: doubter);
        s = Knock(s, guest, culprits[1]);
        foreach (var seat in s.House!.Upstairs.ToList()) s = Vote(s, seat, seat == culprits[1] || seat == doubter ? null : culprits[1]);
        Assert.Equal(HousePart.Culprit, View(s).Sent!.Part);
        s = Next(s);
        Assert.Equal((HouseStage.Scores, HouseOutcome.Caught, true), (View(s).Stage, View(s).Outcome!.Value, s.BetweenRounds));
        // Two for having won, and one more for having said so: with a vote or a knock.
        int Points(Guid seat) => s.FindPlayer(seat)!.Score;
        Assert.Equal((0, 0, 2, 3, 3), (Points(culprits[0]), Points(culprits[1]), Points(doubter), Points(guest), Points(The(s, HousePart.Housekeeper))));
        Assert.Equal(s.Players.Select(p => p.Score), View(s).Seats.Select(x => x.Points!.Value));
        Assert.All(View(s).Seats, x => Assert.NotNull(x.Part));
        Assert.Contains("in the cellar by day 2", s.Notes.Single().Moments[0].Text);
    }

    [Fact]
    public void The_culprits_win_when_they_are_as_many_as_the_others()
    {
        var s = Night(Started(4));
        var (culprit, inspector, guest) = (The(s, HousePart.Culprit), The(s, HousePart.Inspector), The(s, HousePart.Guest));
        s = Next(Day(s, inspector)); // three left, and the next night decides it
        s = Night(s, culprit: guest, housekeeper: culprit);
        Assert.Equal((HouseStage.Scores, HouseOutcome.GotAway), (View(s).Stage, View(s).Outcome!.Value));
        Assert.Equal(3, s.FindPlayer(culprit)!.Score);
        Assert.Equal(3, s.Players.Sum(p => p.Score));
        Assert.Contains($"{NameOf(s, culprit)} did it", s.Notes.Single().Moments[0].Text);
        Assert.Contains(s.House!.Loot[1], s.Notes.Single().Moments[0].Text);
    }

    [Fact]
    public void Or_when_the_storm_is_over()
    {
        // Nobody is ever voted for, and the housekeeper always guesses right.
        var s = Started(4);
        for (var night = 1; night <= 2; night++)
        {
            Assert.Equal(night, View(s).Night);
            var target = Guests(s)[0];
            s = Night(s, culprit: target, housekeeper: night == 1 ? The(s, HousePart.Inspector) : target);
            s = Next(Day(s, null));
        }
        Assert.Equal((HouseStage.Scores, HouseOutcome.GotAway, 4), (View(s).Stage, View(s).Outcome!.Value, View(s).Upstairs));
        Assert.Contains(s.Notes.Single().Moments, m => m.Icon == "🛏️" && m.Text.Contains("out of the cellar"));
    }

    /// <summary>
    /// A rough room plays a few hundred games at every size: the culprits and the guests tap anybody, the room is a bit
    /// better at voting than chance, and mostly believes an inspector who has found something. Neither side should win
    /// nearly always. It's why the inspector starts late at some tables (<see cref="NobodyLeaves.InspectorStartsLate"/>).
    /// </summary>
    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void Both_sides_have_a_chance_at_every_size(int players)
    {
        const int games = 150;
        var caught = 0;
        for (var seed = 1; seed <= games; seed++)
        {
            var (s, rng) = (Started(players, Pace.NoClock, seed), new SeededRandom(seed * 31 + players));
            while (!s.BetweenRounds)
            {
                var r = s.House!;
                var up = r.Upstairs.ToList();
                if (r.Stage == HouseStage.Verdict) { s = Next(s); continue; }
                if (r.Stage == HouseStage.Night)
                {
                    foreach (var seat in up)
                    {
                        var options = up.Where(x => x != seat && x != NobodyLeaves.NotTonight(r, seat) && !(r.Parts[seat] == HousePart.Culprit && r.Parts[x] == HousePart.Culprit)
                            && !(r.Parts[seat] == HousePart.Inspector && r.Findings.Any(f => f.SeatId == x))).ToList();
                        s = Tap(s, seat, options.Count > 0 ? options[rng.Next(options.Count)] : up.First(x => x != seat));
                    }
                    continue;
                }
                var found = r.Findings.Where(f => f.Culprit && up.Contains(f.SeatId)).Select(f => (Guid?)f.SeatId).FirstOrDefault();
                var hunch = up.SelectMany(x => Enumerable.Repeat(x, r.Parts[x] == HousePart.Culprit ? 13 : r.Findings.Any(f => f.SeatId == x) ? 1 : 10)).ToList();
                s = Day(s, found is { } known && rng.Next(10) < 7 ? known : rng.Next(7) == 0 ? null : hunch[rng.Next(hunch.Count)]);
            }
            if (s.House!.Outcome == HouseOutcome.Caught) caught++;
        }
        Assert.InRange(caught * 100 / games, 30, 78);
    }

    // ------------------------------------------------------------------ the clock, and people leaving

    [Fact]
    public void Without_a_clock_anyone_can_go_on_from_the_verdict()
    {
        var s = Night(Started(5, Pace.NoClock));
        Assert.Null(ParlorEngine.NextDueAt(s));
        Assert.False(Part(s, Seat(0))!.CanGoOn);
        s = Day(s, Guests(s)[0]);
        Assert.True(Part(s, Seat(0))!.CanGoOn);
        s = Do(s, new AddParlorPlayer(T0, Seat(9), "Late", false, false));
        Assert.Null(Part(s, Seat(9)));
        Assert.Throws<GameRuleException>(() => Do(s, new GoOn(T0, Seat(9), 1, 1)));
        var next = Do(s, new GoOn(T0, Seat(0), 1, 1));
        Assert.Equal(2, View(next).Night);
        Assert.Same(next, Do(next, new GoOn(T0, Seat(1), 1, 1)));
        Assert.Same(next, Do(next, new TapName(T0, Seat(1), 1, 1, Seat(2)))); // a tap from last night
    }

    [Fact]
    public void Somebody_who_leaves_the_party_has_left_the_house()
    {
        // The last one we were waiting for, at night and by day.
        var s = Started(8);
        var guest = Guests(s)[0];
        foreach (var seat in s.House!.Upstairs.Where(x => x != guest).ToList()) s = Tap(s, seat, s.House.Upstairs.First(x => x != seat && x != guest && s.House.Parts[x] != HousePart.Culprit));
        s = Do(s, new RemoveParlorPlayer(T0, guest));
        Assert.Equal((HouseStage.Day, 7), (View(s).Stage, View(s).Upstairs));
        Assert.True(View(s).Seats.First(x => x.SeatId == guest).InCellar);

        // What was for them is taken back: those who meant them pick somebody else.
        var (target, voter) = (Guests(s)[0], The(s, HousePart.Inspector));
        s = Do(Vote(s, voter, target), new RemoveParlorPlayer(T0, target));
        Assert.True(Part(s, voter)!.CanVote);

        // When it would decide the game, it's called off: nobody wins because somebody had to go home.
        s = Started(4);
        var culprit = The(s, HousePart.Culprit);
        var off = Do(s, new RemoveParlorPlayer(T0, culprit));
        Assert.Equal((HouseOutcome.CalledOff, 0, 0), (View(off).Outcome!.Value, off.Players.Sum(p => p.Score), off.Notes.Count));
        var two = Do(Do(s, new RemoveParlorPlayer(T0, Guests(s)[0])), new RemoveParlorPlayer(T0, The(s, HousePart.Inspector)));
        Assert.Equal(HouseOutcome.CalledOff, View(two).Outcome);

        // But what the vote has decided stands.
        var caught = Do(Day(Night(s), culprit), new RemoveParlorPlayer(T0, The(s, HousePart.Inspector)));
        Assert.Equal(HouseOutcome.Caught, View(caught).Outcome);
        var fled = Do(Day(Night(s), The(s, HousePart.Inspector)), new RemoveParlorPlayer(T0, culprit));
        Assert.Equal(HouseOutcome.CalledOff, View(fled).Outcome);
    }

    // ------------------------------------------------------------------ secrets

    private static ParlorState Copy(ParlorState s, Action<HouseRound> change)
    {
        var copy = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
        change(copy.House!);
        return copy;
    }

    private static string Tv(ParlorState s) => GameJson.Serialize(ParlorProjector.Stage(s, T0));
    private static string Phone(ParlorState s, Guid seat) => GameJson.Serialize(ParlorProjector.Player(s, seat, T0));

    /// <summary>A game with somebody in the cellar, at every moment that a part is still a secret.</summary>
    private static IEnumerable<ParlorState> Moments(int players, int seed)
    {
        var s = Started(players, seed: seed);
        yield return s;
        foreach (var seat in s.House!.Upstairs.Take(2).ToList()) s = Tap(s, seat, s.House.Upstairs.First(x => x != seat && s.House.Parts[x] != HousePart.Culprit));
        yield return s;
        s = TimeUp(s);
        yield return s;
        s = Day(s, Guests(s)[0]);
        yield return s;
        s = Next(s);
        if (s.BetweenRounds) yield break;
        yield return s;
        s = Night(s);
        if (s.BetweenRounds) yield break;
        s = Vote(s, s.House!.Upstairs.First(), null);
        s = Knock(s, s.House!.Cellar[0], s.House.Upstairs.First());
        yield return s;
    }

    [Theory]
    [InlineData(5)]
    [InlineData(8)]
    public void No_screen_but_their_own_says_what_anybody_is(int players)
    {
        for (var seed = 1; seed <= 15; seed++)
            foreach (var s in Moments(players, seed))
            {
                var up = s.House!.Upstairs.ToList();
                foreach (var a in up)
                    foreach (var b in up.Where(x => x.CompareTo(a) > 0 && s.House.Parts[x] != s.House.Parts[a]))
                    {
                        // Had these two been each other, would any screen be different but their own? (And another culprit's, who knows.)
                        var swapped = Copy(s, r => (r.Parts[a], r.Parts[b]) = (r.Parts[b], r.Parts[a]));
                        Assert.Equal(Tv(s), Tv(swapped));
                        foreach (var other in s.House.Seats.Select(x => x.SeatId).Where(x => x != a && x != b && s.House.Parts[x] != HousePart.Culprit)) Assert.Equal(Phone(s, other), Phone(swapped, other));
                    }
            }
    }

    [Fact]
    public void Nobody_sees_who_tapped_or_whom()
    {
        var s = Started(6);
        var up = s.House!.Upstairs.ToList();
        var culprit = The(s, HousePart.Culprit);
        foreach (var (seat, target) in new[] { (up[0], up[1]), (up[2], up[3]) })
        {
            if (seat == culprit || target == culprit) continue;
            var tapped = Tap(s, seat, target);
            // It's only the number that goes up, whoever it was.
            var other = Copy(tapped, r => { r.Taps.Clear(); r.Taps[up[4]] = up[5]; });
            Assert.Equal(Tv(tapped), Tv(other));
            Assert.Equal(Phone(tapped, up[1]), Phone(other, up[1]));
        }
        Assert.Equal(1, View(Tap(s, up[0], up.First(x => x != up[0] && x != culprit))).Tapped);
    }

    [Fact]
    public void What_the_inspector_and_the_housekeeper_found_out_is_theirs()
    {
        var s = Night(Next(Day(Night(Started(8)), null)), culprit: null);
        var (inspector, keeper, guest) = (The(s, HousePart.Inspector), The(s, HousePart.Housekeeper), Guests(s)[0]);
        var more = Copy(s, r => { r.Findings.Add(new(2, guest, true)); r.Saved.Add(guest); r.LastKept = guest; });
        Assert.NotEqual(Phone(s, inspector), Phone(more, inspector));
        Assert.NotEqual(Phone(s, keeper), Phone(more, keeper));
        Assert.Equal(Tv(s), Tv(more));
        foreach (var other in s.House!.Seats.Select(x => x.SeatId).Where(x => x != inspector && x != keeper)) Assert.Equal(Phone(s, other), Phone(more, other));
    }

    [Fact]
    public void What_goes_missing_later_is_not_told_yet()
    {
        var s = Started(8);
        for (var night = 0; night < 2; night++)
        {
            foreach (var later in s.House!.Loot.Skip(night)) Assert.DoesNotContain(later, Tv(s));
            s = Night(s);
            Assert.Contains(s.House!.Loot[night], Tv(s));
            s = Next(Day(s, null));
        }
    }

    [Fact]
    public void The_butler_sets_the_scene_and_does_not_know_who_did_it()
    {
        var s = Started(6, host: true);
        var told = string.Join("\n", s.Cues.Single().Facts);
        Assert.Contains(s.House!.House, told);
        Assert.Contains(s.House.Why, told);
        var (a, b) = (The(s, HousePart.Culprit), Guests(s)[0]);
        Assert.DoesNotContain("culprit is", told);
        Assert.Equal(GameJson.Serialize(s.Cues), GameJson.Serialize(Copy(s, r => (r.Parts[a], r.Parts[b]) = (r.Parts[b], r.Parts[a])).Cues));
        // Once the first morning has come, an opening has missed its moment.
        Assert.True(EveningHost.Fits(s, s.Cues[0]));
        Assert.False(EveningHost.Fits(Night(s), s.Cues[0]));
    }

    // ------------------------------------------------------------------ the deck

    [Fact]
    public void The_hosts_own_things_go_missing_first()
    {
        var own = new PersonalDeck { Title = "Ours", NobodyLeaves = ["Dad's car keys", "the last clean towel"] };
        var s = Started(8, deck: own);
        Assert.Superset(own.NobodyLeaves.ToHashSet(), s.House!.Loot.ToHashSet());
        Assert.Equal(3, s.House.Loot.Distinct().Count());
        Assert.Contains(Decks.NobodyLeaves.Houses, h => h.Name == s.House.House && h.Why == s.House.Why);
        Assert.Contains(new PersonalDeck { Title = "Long", NobodyLeaves = [new string('a', HouseDeck.MaxLoot + 1)] }.Problems(), p => p.Contains("1–40"));
        Assert.Contains(new HouseDeck { Found = ["Somebody is in the cellar"] }.Problems(), p => p.Contains("{name}"));
    }
}
