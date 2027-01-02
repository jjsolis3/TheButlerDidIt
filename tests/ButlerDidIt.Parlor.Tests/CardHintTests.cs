using System.Globalization;
using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>Hints for Blackjack and Poker (#175): right, possible, and made from nothing the player can't see.</summary>
public class CardHintTests
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));
    private static readonly BlackjackMove[] Every = [BlackjackMove.Hit, BlackjackMove.Stand, BlackjackMove.Double, BlackjackMove.Split];

    private static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);

    private static ParlorState Started(ParlorGame game, int players, long seed = 7, CardTable? table = null)
    {
        var s = ParlorEngine.NewEvening(seed, ContentRating.Mature);
        for (var i = 1; i <= players; i++) s = Do(s, new AddParlorPlayer(T0, new Guid(i, 0, 0, new byte[8]), $"Player {i}", IsHost: i == 1, IsLocal: false));
        return Do(s, new StartRound(T0, game.Id, Pace.NoClock, table));
    }

    // ------------------------------------------------------------------ Blackjack

    /// <summary>
    /// The chart for 4 to 8 decks where the house stands on every 17 and you can double after splitting, as it's printed
    /// everywhere. One letter for each card the house can show: 2 to 9, ten, ace.
    /// </summary>
    [Theory]
    [InlineData("3S 2H", "HHHHHHHHHH")]
    [InlineData("5S 3H", "HHHHHHHHHH")]
    [InlineData("5S 4H", "HDDDDHHHHH")]
    [InlineData("6S 4H", "DDDDDDDDHH")]
    [InlineData("7S 4H", "DDDDDDDDDH")]
    [InlineData("TS 2H", "HHSSSHHHHH")]
    [InlineData("TS 3H", "SSSSSHHHHH")]
    [InlineData("TS 4H", "SSSSSHHHHH")]
    [InlineData("TS 5H", "SSSSSHHHHH")]
    [InlineData("TS 6H", "SSSSSHHHHH")]
    [InlineData("TS 7H", "SSSSSSSSSS")]
    [InlineData("TS 9H", "SSSSSSSSSS")]
    [InlineData("AS 2H", "HHHDDHHHHH")]
    [InlineData("AS 3H", "HHHDDHHHHH")]
    [InlineData("AS 4H", "HHDDDHHHHH")]
    [InlineData("AS 5H", "HHDDDHHHHH")]
    [InlineData("AS 6H", "HDDDDHHHHH")]
    [InlineData("AS 7H", "SDDDDSSHHH")]
    [InlineData("AS 8H", "SSSSSSSSSS")]
    [InlineData("AS 9H", "SSSSSSSSSS")]
    [InlineData("2S 2H", "PPPPPPHHHH")]
    [InlineData("3S 3H", "PPPPPPHHHH")]
    [InlineData("4S 4H", "HHHPPHHHHH")]
    [InlineData("5S 5H", "DDDDDDDDHH")]
    [InlineData("6S 6H", "PPPPPHHHHH")]
    [InlineData("7S 7H", "PPPPPPHHHH")]
    [InlineData("8S 8H", "PPPPPPPPPP")]
    [InlineData("9S 9H", "PPPPPSPPSS")]
    [InlineData("TS KH", "SSSSSSSSSS")]
    [InlineData("AS AH", "PPPPPPPPPP")]
    public void Blackjack_hints_are_what_the_chart_says(string cards, string chart)
    {
        var hand = cards.Split(' ');
        var can = Blackjack.Count([hand[0]]).Total == Blackjack.Count([hand[1]]).Total ? Every : Every[..3];
        foreach (var decks in Blackjack.DecksToChoose)
            Assert.Equal(chart, string.Concat("23456789TA".Select(c => BlackjackHints.For(hand, $"{c}D", can, decks).Hint.Title switch { "Split" => 'P', var t => t[0] })));
    }

    [Fact]
    public void A_blackjack_hint_is_always_something_they_can_do()
    {
        BlackjackMove[] two = [BlackjackMove.Hit, BlackjackMove.Stand];
        Assert.Equal("Hit", BlackjackHints.For(["6S", "5H"], "6D", two, 6).Hint.Title); // would double, without the chips to
        Assert.Equal("Stand", BlackjackHints.For(["AS", "7H"], "4D", two, 6).Hint.Title); // would double as well, and then it's the other way
        Assert.Equal("Hit", BlackjackHints.For(["8S", "8H"], "TD", two, 6).Hint.Title);
        Assert.Contains("over 21 about 42 times in 100", BlackjackHints.For(["TS", "4H"], "6D", two, 6).Hint.Why);
        Assert.All(Cards.Pack, house => Assert.InRange(BlackjackHints.For(["TS", "4H"], house, two, 6).Hint.WinsIn100!.Value, 10, 60));
    }

    [Fact]
    public void Playing_blackjack_by_the_hints_loses_hardly_anything()
    {
        // With perfect play the house still keeps about half a chip of every 100 bet. By chance alone it's within 4 here.
        var (bet, change) = (0L, 0L);
        for (var seed = 1; seed <= 12; seed++)
        {
            var s = Started(ParlorGames.Blackjack, 12, seed, new CardTable(50));
            while (!s.BetweenRounds)
            {
                var r = s.Blackjack!;
                if (r.Stage == BlackjackStage.Settled)
                {
                    bet += r.Players.Count * 100L;
                    change += r.Players.Sum(p => p.Change ?? 0);
                    s = Do(s, new NextHand(T0, null, s.Round, r.Hand));
                    foreach (var p in s.Blackjack!.Players) p.Chips = 10_000; // never short of chips to double or split
                    continue;
                }
                foreach (var p in r.Players) if (p.Bet is null) s = Do(s, new PlaceBet(T0, p.SeatId, s.Round, r.Hand, r.Hand == 1 ? Blackjack.MinBet : 100));
                foreach (var seat in s.Blackjack!.Players.Select(p => p.SeatId).ToList())
                    while (CardHints.For(s, seat) is { } hint) s = Do(s, new PlayHand(T0, seat, s.Round, r.Hand, Blackjack.Find(s.Blackjack!, seat)!.Step, Enum.Parse<BlackjackMove>(hint.Title)));
            }
        }
        Assert.InRange(100.0 * change / bet, -4.5, 3.5);
    }

    // ------------------------------------------------------------------ Poker

    private static PokerSeen Seen(string cards, string board = "", int others = 1, int chips = 1_000, int bet = 0, int pot = 60, int toCall = 0, int? ifAllCall = null, bool someoneBet = false) =>
        new(cards.Split(' '), board.Length == 0 ? [] : board.Split(' '), others, chips, bet, pot, toCall, (Math.Min(toCall * 2 + 20, chips), chips), ifAllCall ?? pot + toCall, someoneBet);

    /// <summary>Against published numbers (Deuces Cracked, 180,000 hands each). Suits don't matter, so it's the average over all of them.</summary>
    [Theory]
    [InlineData("AA", 1, 85.3), InlineData("AKs", 1, 67.2), InlineData("JJ", 1, 77.4), InlineData("72o", 1, 34.5)]
    [InlineData("AA", 5, 49.1), InlineData("AKs", 5, 31.1), InlineData("JJ", 5, 33.3), InlineData("72o", 5, 8.5)]
    [InlineData("AA", 8, 34.5), InlineData("AKs", 8, 22.7), InlineData("JJ", 8, 21.5), InlineData("72o", 8, 5.3)]
    public void The_chance_to_win_is_the_one_in_the_books(string hand, int others, double percent)
    {
        var suits = from a in "SHDC" from b in "SHDC" where hand.EndsWith('s') ? a == b : a != b select (string[])[$"{hand[0]}{a}", $"{hand[1]}{b}"];
        var chances = suits.Select(cards => 100 * PokerHints.WinChance(cards, [], others)).ToList();
        Assert.All(chances, c => Assert.InRange(c, percent - 5, percent + 5)); // each of them alone, which is what a player gets
        Assert.InRange(chances.Average(), percent - 1.2, percent + 1.2);
    }

    [Fact]
    public void Once_every_card_is_known_so_is_the_answer()
    {
        Assert.Equal(1, PokerHints.WinChance(["AS", "KS"], ["QS", "JS", "TS", "2H", "2D"], 3)); // nothing beats it
        Assert.Equal(0.25, PokerHints.WinChance(["2C", "3C"], ["AS", "KS", "QS", "JS", "TS"], 3), 9); // it's on the table, for all four
        Assert.Equal(0, PokerHints.WinChance(["2C", "3D"], ["2S", "4H", "6D", "8C", "TS"], 11), 1); // one of eleven nearly always has better
    }

    [Theory]
    [InlineData("Fold", "7S 2H", "", 3, 20, 60)] // rubbish, and it costs something
    [InlineData("Call", "9S 8S", "", 3, 20, 110)] // cheap to see
    [InlineData("Raise to 150", "AS AH", "", 3, 20, 110)] // as much as is in the pot
    [InlineData("Check", "7S 2H", "KD QC 9H", 2, 0, 60)] // never fold for free
    [InlineData("Bet 60", "KS KH", "KD 7C 2H", 1, 0, 60)]
    [InlineData("Bet 30", "AS 9H", "9D 7C 2H", 3, 0, 60)]
    public void Poker_hints_weigh_the_chance_against_the_price(string title, string cards, string board, int others, int toCall, int pot)
    {
        var hint = PokerHints.For(Seen(cards, board, others, pot: pot, toCall: toCall, ifAllCall: toCall == 0 ? pot : pot + toCall + 20)).Hint;
        Assert.True(hint.Title == title, $"{hint.Title}: {hint.Why}");
    }

    [Fact]
    public void Somebody_who_bets_gets_more_respect_and_a_draw_is_pointed_out()
    {
        // Ace high against a big bet.
        Assert.Equal("Fold", PokerHints.For(Seen("AS 6H", "KD 9C 4H", toCall: 200, pot: 260, someoneBet: true)).Hint.Title);
        var draw = PokerHints.For(Seen("AS 6S", "KS 9S 4H", toCall: 20, pot: 100, someoneBet: true)).Hint;
        Assert.Equal("Call", draw.Title);
        Assert.Contains("9 of the 47 cards you haven't seen would make it a flush.", draw.Why);
        Assert.Contains("for a share in up to 120, so it has to win more than 17 times in 100", draw.Why);
        // The price is everything they have left.
        Assert.Equal("Call, all in", PokerHints.For(Seen("AS AH", "", chips: 50, toCall: 50, pot: 80, someoneBet: true) with { Raise = null }).Hint.Title);
    }

    private static (PokerMove Move, int To) Parse(string title) => title switch
    {
        "Fold" => (PokerMove.Fold, 0), "Check" => (PokerMove.Check, 0), "Call" or "Call, all in" => (PokerMove.Call, 0), "All in" => (PokerMove.Raise, -1),
        _ => (PokerMove.Raise, int.Parse(title.Split(' ')[^1], NumberStyles.AllowThousands, CultureInfo.InvariantCulture)),
    };

    private static ParlorState PlayHint(ParlorState s, Guid up)
    {
        var (move, to) = Parse(CardHints.For(s, up)!.Title);
        if (to < 0) to = Poker.CanRaiseTo(s.Poker!, Poker.Find(s.Poker!, up)!)!.Value.Most;
        var next = Do(s, new MakePokerMove(T0, up, s.Round, s.Poker!.Turn, move, to));
        Assert.NotSame(s, next);
        return next;
    }

    [Fact]
    public void Whole_games_of_poker_can_be_played_by_the_hints_and_it_pays_to()
    {
        // One follows the hints, and the others call everything, which is what people do when they start out.
        var (games, mine) = (0, 0);
        Parallel.For(1, 13, seed =>
        {
            var s = Started(ParlorGames.Poker, 3, seed);
            var me = new Guid(1, 0, 0, new byte[8]);
            while (!s.BetweenRounds)
            {
                var r = s.Poker!;
                if (r.Stage == PokerStage.HandOver) { s = Do(s, new NextHand(T0, null, s.Round, r.Hand)); continue; }
                var up = r.Up!.Value;
                Assert.All(r.Players.Where(p => p.SeatId != up), p => Assert.Null(CardHints.For(s, p.SeatId)));
                s = up == me ? PlayHint(s, up) : Do(s, new MakePokerMove(T0, up, s.Round, r.Turn, Poker.ToCall(r, Poker.Find(r, up)!) > 0 ? PokerMove.Call : PokerMove.Check, 0));
            }
            Interlocked.Increment(ref games);
            Interlocked.Add(ref mine, Poker.Find(s.Poker!, me)!.Chips);
        });
        Assert.Equal(12, games);
        Assert.True(mine / games > Poker.StartWith * 1.2, $"on average {mine / games} chips out of {Poker.StartWith}");

        // And everyone at once: nobody is ever told to do something they can't.
        var all = Started(ParlorGames.Poker, 6, 3, new CardTable(6));
        while (!all.BetweenRounds)
            all = all.Poker!.Stage == PokerStage.HandOver ? Do(all, new NextHand(T0, null, all.Round, all.Poker.Hand)) : PlayHint(all, all.Poker.Up!.Value);
    }

    // ------------------------------------------------------------------ what a hint may know, and when there is one

    [Fact]
    public void Nothing_a_player_cannot_see_changes_their_hint()
    {
        var s = Started(ParlorGames.Blackjack, 3);
        foreach (var p in s.Players) s = Do(s, new PlaceBet(T0, p.SeatId, 1, 1, 50));
        foreach (var seat in s.Blackjack!.Players.Where(p => Blackjack.Active(s.Blackjack, p) is not null).Select(p => p.SeatId))
        {
            var hint = CardHints.For(s, seat);
            Assert.NotNull(hint);
            foreach (var card in Cards.Pack.Where((_, i) => i % 5 == 0))
            {
                var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
                other.Blackjack!.House[1] = card;
                other.Blackjack.Shoe.Reverse();
                other.Seed++;
                Assert.Equal(hint, CardHints.For(other, seat));
            }
        }

        s = Started(ParlorGames.Poker, 4);
        for (var i = 0; i < 20 && s.Poker!.Stage == PokerStage.Betting; i++)
        {
            var up = s.Poker.Up!.Value;
            var hint = CardHints.For(s, up);
            // Everybody else's cards, and the ones still to come, all go round one place.
            var other = GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
            other.Seed++;
            var r = other.Poker!;
            var hidden = r.Players.Where(p => p.SeatId != up).SelectMany(p => p.Cards).Concat(r.Board.Skip(r.Shown)).ToList();
            var turned = new Queue<string>([.. hidden.Skip(1), hidden[0]]);
            foreach (var p in r.Players.Where(p => p.SeatId != up)) p.Cards = [turned.Dequeue(), turned.Dequeue()];
            r.Board = [.. r.Board.Take(r.Shown), .. turned];
            Assert.Equal(hint, CardHints.For(other, up));
            s = Do(s, new MakePokerMove(T0, up, 1, s.Poker.Turn, Poker.ToCall(s.Poker, Poker.Find(s.Poker, up)!) > 0 ? PokerMove.Call : PokerMove.Check, 0));
        }
        Assert.Equal(PokerStage.HandOver, s.Poker!.Stage); // so that was on every street
    }

    [Fact]
    public void There_is_a_hint_only_on_their_turn_and_only_if_the_host_lets_them()
    {
        var s = Started(ParlorGames.Blackjack, 2);
        var seat = s.Players[0].SeatId;
        Assert.Null(CardHints.For(s, seat)); // still betting
        Assert.Null(CardHints.For(s, Guid.NewGuid()));
        Assert.True(ParlorProjector.Stage(s, T0).Blackjack!.Hints);
        Assert.Null(CardHints.For(Started(ParlorGames.DoodleRelay, 3), seat));

        foreach (var game in new[] { ParlorGames.Blackjack, ParlorGames.Poker })
        {
            s = Started(game, 2, table: new CardTable(null, Hints: false));
            Assert.Contains("turned hints off", Assert.Throws<GameRuleException>(() => CardHints.For(s, seat)).Message);
            var stage = ParlorProjector.Stage(s, T0);
            Assert.False(stage.Blackjack?.Hints ?? stage.Poker!.Hints);
        }
    }
}
