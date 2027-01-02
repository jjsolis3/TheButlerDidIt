using ButlerDidIt.Game.Engine;
using ButlerDidIt.Parlor.Engine;
using static ButlerDidIt.Parlor.Tests.CardTableTests;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Cheat (#181): who takes the pile, when somebody is out, and that nobody learns what was put down unless they ask.</summary>
public class CheatTests
{
    private static ParlorState Put(ParlorState s, string cards) => Do(s, new PutDown(T0, s.Cheat!.Up!.Value, s.Round, s.Cheat.Turn, Cards(cards)));
    private static ParlorState Say(ParlorState s, int player, bool cheat) => Do(s, new DoubtIt(T0, Player(s, player).SeatId, s.Round, s.Cheat!.Turn, cheat));
    private static CardHolder Player(ParlorState s, int n) => s.Cheat!.Players[n];
    private static int Up(ParlorState s) => s.Cheat!.Players.FindIndex(p => p.SeatId == s.Cheat.Up);

    /// <summary>The first puts down aces. The pile has the rest of the pack, except for what somebody has.</summary>
    private static ParlorState Rigged(params string[] hands)
    {
        var s = Started(ParlorGames.Cheat, hands.Length);
        var r = s.Cheat!;
        foreach (var (p, hand) in r.Players.Zip(hands)) p.Cards = Cards(hand);
        r.Pile = Engine.Cards.Pack.Except(r.Players.SelectMany(p => p.Cards)).Select(c => new CheatCard(r.Players[^1].SeatId, c)).ToList();
        return s;
    }

    /// <summary>Everybody who can lets it go.</summary>
    private static ParlorState Believe(ParlorState s)
    {
        foreach (var p in s.Cheat!.Players.Where(p => p.SeatId != s.Cheat.Claim!.SeatId)) s = Do(s, new DoubtIt(T0, p.SeatId, s.Round, s.Cheat.Turn, false));
        return s;
    }

    [Theory]
    [InlineData(3, 18, 17, 1), InlineData(4, 13, 13, 1), InlineData(5, 11, 10, 1), InlineData(6, 18, 17, 2), InlineData(12, 9, 8, 2)]
    public void All_the_cards_are_dealt_and_aces_come_first(int players, int most, int fewest, int packs)
    {
        var s = Started(ParlorGames.Cheat, players);
        Assert.Equal((most, fewest), (Player(s, 0).Cards.Count, Player(s, players - 1).Cards.Count));
        Assert.Equal((packs, 14, 0, CheatStage.Playing), (s.Cheat!.Packs, s.Cheat.Rank, Up(s), s.Cheat.Stage));
        AllThere(s);
    }

    [Fact]
    public void Ranks_go_round_from_aces_to_kings_and_everyone_knows_their_next()
    {
        Assert.Equal([2, 3, 13, 14, 2], new[] { 14, 2, 12, 13, 14 }.Select(r => Cheat.After(r)));
        var s = Started(ParlorGames.Cheat, 3, pace: Pace.NoClock);
        Assert.Equal(["A", "2", "3"], s.Cheat!.Players.Select(p => Phone(s, p.SeatId).Cheat!.Rank));
        s = Put(s, Player(s, 0).Cards[0]);
        Assert.Equal(["4", "2", "3"], s.Cheat!.Players.Select(p => Phone(s, p.SeatId).Cheat!.Rank));
        s = Believe(s);
        Assert.Equal((1, 2), (Up(s), s.Cheat!.Rank));
    }

    [Fact]
    public void What_is_put_down_has_to_be_theirs_and_no_more_than_there_are()
    {
        var s = Rigged("AS AH 2S 3S 4S", "5S", "6S");
        string Refused(string cards) => Assert.Throws<GameRuleException>(() => Put(s, cards)).Message;
        Assert.Contains("at least one", Refused(""));
        Assert.Contains("There are only 4 aces", Refused("AS AH 2S 3S 4S"));
        Assert.Contains("don't have those", Refused("5S"));
        Assert.Contains("don't have those", Refused("AS AS"));
        Assert.Same(s, Do(s, new PutDown(T0, Player(s, 1).SeatId, 1, s.Cheat!.Turn, ["5S"])));
    }

    [Theory]
    [InlineData("AS AH", true)] // the truth: whoever doubted it is wrong
    [InlineData("AS 2S", false)] // half a lie is a lie
    [InlineData("3S", false)]
    public void Whoever_was_wrong_takes_the_pile(string cards, bool isTrue)
    {
        var s = Put(Rigged("AS AH 2S 3S 4S", "5S 6H", "6S 7S"), cards);
        var pile = s.Cheat!.Pile.Count + cards.Split(' ').Length;
        var had = s.Cheat.Players.Select(p => p.Cards.Count).ToList();
        s = Say(s, 2, true);
        var claim = ParlorProjector.Stage(s, T0).Cheat!.Claim!;
        Assert.Equal((isTrue, $"{NameOf(s, 2)}", NameOf(s, isTrue ? 2 : 0), pile), (claim.True, claim.By, claim.Took, claim.TookCards));
        Assert.Equal(Cards(cards).Order(), claim.Cards!.Order());
        had[isTrue ? 2 : 0] += pile;
        Assert.Equal(had, s.Cheat!.Players.Select(p => p.Cards.Count));
        Assert.Empty(s.Cheat.Pile);
        AllThere(s);
        Assert.Same(s, Say(s, 1, true)); // too late
        s = TimeUp(s);
        Assert.Equal((CheatStage.Playing, 1, 2), (s.Cheat!.Stage, Up(s), s.Cheat.Rank));
        Assert.Equal(isTrue ? 0 : 1, s.Cheat.Caught.Values.Sum());

        static string NameOf(ParlorState s, int n) => s.Players.Single(p => p.SeatId == s.Cheat!.Players[n].SeatId).Name;
    }

    [Fact]
    public void It_goes_on_when_everybody_lets_it_go_or_after_a_while()
    {
        var s = Put(Rigged("AS AH 2S 3S 4S", "5S 6H", "6S 7S"), "2S 3S");
        Assert.Same(s, Say(s, 0, true)); // it's their own
        s = Say(s, 1, false);
        Assert.Equal(CheatStage.Doubting, s.Cheat!.Stage);
        Assert.Equal([true, true, false], ParlorProjector.Stage(s, T0).Cheat!.Players.Select(p => p.Done));
        Assert.Same(s, Say(s, 1, true)); // said is said
        var silent = TimeUp(s);
        s = Say(s, 2, false);
        foreach (var on in new[] { s, silent })
        {
            Assert.Equal((CheatStage.Playing, 1, 3), (on.Cheat!.Stage, Up(on), Player(on, 0).Cards.Count));
            Assert.Null(ParlorProjector.Stage(on, T0).Cheat!.Claim);
            AllThere(on);
        }
    }

    [Theory]
    [InlineData("AS", false, true), InlineData("AS", true, true)] // the truth can be doubted, and they're out
    [InlineData("2S", false, true)] // so they are when nobody notices
    [InlineData("2S", true, false)]
    public void The_last_card_has_to_survive_too(string last, bool doubted, bool outOfCards)
    {
        var s = Put(Rigged(last, "5S 6H", "6S 7S"), last);
        Assert.Equal(CheatStage.Doubting, s.Cheat!.Stage); // not yet
        s = doubted ? TimeUp(Say(s, 1, true)) : Believe(s);
        Assert.Equal(outOfCards ? CheatStage.HandOver : CheatStage.Playing, s.Cheat!.Stage);
        if (!outOfCards) return;
        Assert.Equal(Player(s, 0).SeatId, s.Cheat.WentOut);
        Assert.Equal(s.Cheat.Players.Select(p => p.Cards.Count), s.Cheat.Players.Select(p => p.Against));
        s = Do(s, new NextHand(T0, null, 1, 1));
        // Whoever doubted it took the pile. Otherwise the two others have as many left, and nobody gets anything for being last.
        Assert.Equal(doubted ? [3, 0, 2] : [3, 0, 0], s.Cheat!.Players.Select(p => s.FindPlayer(p.SeatId)!.Score));
        Assert.Contains("had the fewest cards left: 0.", s.Notes.Single().Moments[0].Text);
    }

    [Fact]
    public void A_hand_does_not_go_on_forever()
    {
        var s = Started(ParlorGames.Cheat, 3);
        var turns = 0;
        while (s.Cheat!.Stage != CheatStage.HandOver)
        {
            // Everybody lies, and is caught at it: the pile never gets anywhere.
            s = Put(s, Player(s, Up(s)).Cards.First(c => Engine.Cards.Rank(c) != s.Cheat.Rank));
            s = TimeUp(Say(s, (Up(s) + 1) % 3, true));
            turns++;
        }
        Assert.Equal((78, null), (turns, s.Cheat.WentOut));
        AllThere(s);
    }

    [Fact]
    public void Time_running_out_puts_something_down_for_them()
    {
        var s = Rigged("2S AH 3S", "5S 6H", "6S 7S");
        Assert.Equal(T0.AddSeconds(30), s.Cheat!.Deadline);
        s = TimeUp(s);
        Assert.Equal(("AH", true), (s.Cheat!.Claim!.Cards.Single(), Player(s, 0).Away)); // the truth, if there is any
        s = Put(Believe(s), "5S");
        // Nobody waits for the one who's away. They still have as long as anybody to doubt it.
        Assert.Equal([2], Cheat.StillToSay(s.Cheat!).Select(p => s.Cheat!.Players.IndexOf(p)));
        Assert.True(Phone(s, Player(s, 0).SeatId).Cheat!.CanDoubt);
        Assert.False(Player(Say(s, 0, false), 0).Away);
        Assert.Equal(CheatStage.Playing, Say(s, 2, false).Cheat!.Stage);
    }

    [Fact]
    public void Without_a_clock_anybody_can_go_on_from_the_turned_cards()
    {
        var s = Started(ParlorGames.Cheat, 3, pace: Pace.NoClock);
        s = Say(Put(s, Player(s, 0).Cards[0]), 1, true);
        Assert.Null(s.Cheat!.Deadline);
        Assert.True(Phone(s, Player(s, 2).SeatId).Cheat!.CanGoOn);
        s = Do(s, new GoOn(T0, Player(s, 2).SeatId, 1, s.Cheat.Turn));
        Assert.Equal((CheatStage.Playing, 1), (s.Cheat!.Stage, Up(s)));

        var timed = Say(Put(Rigged("AS 2S", "5S 6H", "6S 7S"), "AS"), 1, true);
        Assert.False(Phone(timed, Player(timed, 2).SeatId).Cheat!.CanGoOn);
        Assert.Throws<GameRuleException>(() => Do(timed, new GoOn(T0, Player(timed, 2).SeatId, 1, timed.Cheat!.Turn)));
    }

    [Theory]
    [InlineData(CheatStage.Playing, 0), InlineData(CheatStage.Playing, 2)]
    [InlineData(CheatStage.Doubting, 0), InlineData(CheatStage.Doubting, 2)]
    [InlineData(CheatStage.Turned, 0), InlineData(CheatStage.Turned, 1), InlineData(CheatStage.Turned, 2)]
    public void Somebody_leaving_never_stops_the_game(CheatStage stage, int who)
    {
        var s = Rigged("AS AH 2S 3S", "5S 6H", "6S 7S", "9S TS");
        if (stage != CheatStage.Playing) s = Say(Put(s, "2S"), 3, false);
        if (stage == CheatStage.Turned) s = Say(s, 1, true);
        Assert.Equal(stage, s.Cheat!.Stage);
        var gone = Player(s, who).SeatId;
        s = Do(s, new RemoveParlorPlayer(T0, gone));
        AllThere(s);
        Assert.Equal(3, s.Cheat!.Players.Count);
        Assert.NotEqual(gone, s.Cheat.Up);
        _ = (ParlorProjector.Stage(s, T0), s.Players.Select(p => Phone(s, p.SeatId)).ToList());
        for (var i = 0; i < 4; i++) s = TimeUp(s);
        AllThere(s);
        s = Do(Do(s, new RemoveParlorPlayer(T0, s.Players[0].SeatId)), new RemoveParlorPlayer(T0, s.Players[1].SeatId));
        Assert.True(s.BetweenRounds);
    }

    // ------------------------------------------------------------------ whose business it is

    [Fact]
    public void Nobody_learns_what_is_in_the_pile_or_in_anybody_elses_hand()
    {
        var s = Started(ParlorGames.Cheat, 4, seed: 5);
        var turned = 0;
        for (var i = 0; i < 200 && s.Cheat!.Stage != CheatStage.HandOver; i++, s = PlayOn(s))
        {
            if (s.Cheat.Stage == CheatStage.Turned) turned++;
            foreach (var me in s.Cheat.Players.Select(p => p.SeatId))
            {
                // Everything this player can't know goes round one place: the others' cards, what they put in the pile, and what's just been put down.
                var other = Copy(s);
                var r = other.Cheat!;
                var claim = r.Claim is { By: null } c && c.SeatId != me ? c : null;
                var hidden = new Queue<string>(r.Players.Where(p => p.SeatId != me).SelectMany(p => p.Cards).Concat(r.Pile.Where(x => x.SeatId != me).Select(x => x.Card)).Concat(claim?.Cards ?? []));
                hidden.Enqueue(hidden.Dequeue());
                foreach (var p in r.Players.Where(p => p.SeatId != me)) p.Cards = [.. p.Cards.Select(_ => hidden.Dequeue())];
                r.Pile = [.. r.Pile.Select(x => x.SeatId == me ? x : x with { Card = hidden.Dequeue() })];
                if (claim is not null) claim.Cards = [.. claim.Cards.Select(_ => hidden.Dequeue())];
                Assert.Equal(Json(Phone(s, me)), Json(Phone(other, me)));
                Assert.Equal(CardHints.For(s, me), CardHints.For(other, me));
            }
            if (s.Cheat.Stage == CheatStage.Doubting) Assert.Equal((null, null), (ParlorProjector.Stage(s, T0).Cheat!.Claim!.Cards, ParlorProjector.Stage(s, T0).Cheat!.Claim!.True));
        }
        Assert.Equal(CheatStage.HandOver, s.Cheat!.Stage);
        Assert.True(turned > 0);
    }

    // ------------------------------------------------------------------ hints

    [Fact]
    public void A_hint_tells_the_truth_when_there_is_one_and_lies_with_what_is_no_use_for_longest()
    {
        var truth = CheatHints.PutDown(new(Cards("KS KH 2D"), [], 13, 1, 4, 5));
        Assert.Equal(["KS", "KH"], truth.Cards);
        Assert.Equal("Your two kings", truth.Hint.Title);
        // Four players, and it's fives: theirs are nines next, then kings, fours, eights…
        var lie = CheatHints.PutDown(new(Cards("9S KH 4D"), [], 5, 1, 4, 5));
        Assert.Equal(["4D"], lie.Cards);
        Assert.Equal("The four of diamonds, and say it's a five", lie.Hint.Title);
        Assert.Contains("You have no fives, so you have to bluff.", lie.Hint.Why);
        Assert.Contains("say it's an ace", CheatHints.PutDown(new(Cards("9S"), [], 14, 1, 4, 0)).Hint.Title);
    }

    [Fact]
    public void A_hint_to_call_it_is_a_matter_of_odds()
    {
        // All four are accounted for: two in hand and two put in the pile.
        var sure = CheatHints.Doubt(new(Cards("KS KH 2D"), Cards("KD KC"), 13, 1, 4, 9, Claimed: 1, Had: 8));
        Assert.Equal((true, 1.0, 100), (sure.Cheat, sure.Lie, sure.Hint.WinsIn100));
        Assert.Contains("You have every one of the kings, or put them in the pile yourself", sure.Hint.Why);
        Assert.Contains("only two kings you can't account for", CheatHints.Doubt(new(Cards("KS KH 2D"), [], 13, 1, 4, 9, Claimed: 3, Had: 8)).Hint.Why);
        // Plenty of cards, and plenty of kings left: nothing odd about it.
        var fine = CheatHints.Doubt(new(Cards("2S 3S 4S 5S 6S 7S 9S TS"), [], 13, 1, 4, 12, Claimed: 1, Had: 14));
        Assert.False(fine.Cheat);
        Assert.InRange(fine.Lie, 0.15, 0.4);
        Assert.Contains("If you're wrong you take 12 cards, so wait for a better chance.", fine.Hint.Why);
        // Hardly anybody makes up four, and a last card is usually one they've saved.
        Assert.InRange(CheatHints.Doubt(new(Cards("2S 3S"), [], 13, 1, 4, 30, Claimed: 4, Had: 20)).Lie, 0, 0.1);
        var last = CheatHints.Doubt(new(Cards("2S 3S KS KH"), [], 13, 1, 4, 30, Claimed: 1, Had: 1));
        Assert.False(last.Cheat);
        Assert.Contains("most people save one that fits", last.Hint.Why);
        // With next to nothing on the table, even odds will do.
        var few = new CheatSeen(Cards("KS KH 2D"), [], 13, 1, 4, 3, Claimed: 1, Had: 4);
        Assert.Equal((true, false), (CheatHints.Doubt(few).Cheat, CheatHints.Doubt(few with { Pile = 20 }).Cheat));
    }

    [Fact]
    public void The_odds_it_gives_are_about_right_and_it_pays_to_follow_it()
    {
        // Counted over every claim that isn't certain, and apart for the unlikely and the likelier ones.
        var (calls, right, won) = (0, 0, 0);
        var low = (Said: 0.0, Lies: 0, Times: 0);
        var high = low;
        const int Games = 120;
        var gate = new Lock();
        Parallel.For(0, Games, seed =>
        {
            var s = Started(ParlorGames.Cheat, 1, bots: 3, seed: seed);
            for (; !s.BetweenRounds; s = PlayOn(s))
            {
                if (s.Cheat is not { Stage: CheatStage.Doubting, Claim: { } claim } r || !Cheat.CanDoubt(r, Seat(1))) continue;
                var advice = CheatHints.Doubt(CardHints.Seen(r, Cheat.Find(r, Seat(1))!));
                lock (gate)
                {
                    if (advice.Cheat) (calls, right) = (calls + 1, right + (claim.IsTrue ? 0 : 1));
                    if (advice.Lie < 1)
                    {
                        ref var group = ref advice.Lie < 0.3 ? ref low : ref high;
                        group = (group.Said + advice.Lie, group.Lies + (claim.IsTrue ? 0 : 1), group.Times + 1);
                    }
                }
            }
            if (s.Players[0].Score == 3) Interlocked.Increment(ref won);
        });
        Assert.InRange(100.0 * right / calls, 60, 100); // "Call it" is right more often than not
        foreach (var (claimed, liars, times) in new[] { low, high })
        {
            Assert.True(times > 500);
            Assert.InRange(100 * (claimed - liars) / times, -8, 8); // "about 30 times in 100" is about that
        }
        Assert.True(100 * (high.Lies / (double)high.Times - low.Lies / (double)low.Times) > 10); // and it tells one from the other
        Assert.InRange(won, Games / 4, Games * 2 / 3); // a fair share would be a quarter
    }
}
