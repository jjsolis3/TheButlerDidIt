using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Blackjack (#165): get closer to 21 than the house, without going over.
///
/// - Everyone plays against the house and nobody against each other, so all bet at once and all play at once. Twelve
///   people taking turns would be twelve times as long a wait.
/// - A picture card is 10, and an ace 11, or 1 when 11 would be too many.
/// - Hit, stand, double (twice the bet, one more card) and split (two cards worth the same become two hands, once; split
///   aces get one card each).
/// - The house draws up to 17 and then stands. It looks at its second card first: with 21 it has won at once, except
///   from anyone with 21 themselves.
/// - 21 with the first two cards pays 3 for every 2. Otherwise a win pays the bet.
/// - Cards come from a shoe of 4, 6 or 8 packs, as in a casino. It's shuffled again between two hands, once less than a
///   quarter of it is left. So a card that has been played won't come again for a while, and counting them works.
/// - Whoever runs out gets a few chips on the house: they're only a score, and nobody should have to sit and watch.
/// - Bots (#181) bet when everybody else has, and play their hand as soon as they have it. Nobody ever waits for one.
/// - It can also go on all night (#196), with a few rules of its own: <see cref="BlackjackNight"/>.
/// </summary>
public static class Blackjack
{
    /// <summary>Hands in a game, and packs in the shoe, when the host hasn't picked.</summary>
    public const int UsualHands = 6;
    public const int UsualDecks = 6;

    /// <summary>
    /// No fewer than four: with twelve players splitting and drawing, one or two packs could run out in the middle of a hand.
    /// </summary>
    public static readonly IReadOnlyList<int> DecksToChoose = [4, 6, 8];

    public const int StartWith = 200;
    public const int MinBet = 10;

    /// <summary>What someone with too little left to bet gets to carry on with.</summary>
    public const int OnTheHouse = 20;

    public const int HouseStandsOn = 17;

    public static TimeSpan? TimeToBet(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(12),
        Pace.Relaxed => TimeSpan.FromSeconds(40),
        _ => TimeSpan.FromSeconds(20),
    };

    public static TimeSpan? TimeToPlay(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(25),
        Pace.Relaxed => TimeSpan.FromSeconds(75),
        _ => TimeSpan.FromSeconds(45),
    };

    /// <summary>How long a settled hand stays up before the next one.</summary>
    public static TimeSpan? TimeToLook(Pace pace) => pace switch
    {
        Pace.NoClock => null,
        Pace.Quick => TimeSpan.FromSeconds(8),
        Pace.Relaxed => TimeSpan.FromSeconds(20),
        _ => TimeSpan.FromSeconds(12),
    };

    internal static BlackjackRound Deal(ParlorState s, CardTable? choice, DateTimeOffset now)
    {
        var seats = Bots.Table(s, choice);
        return new()
        {
            Hands = choice is null ? UsualHands : choice.Night ? null : choice.Hands,
            Night = choice is { Night: true } ? new() : null,
            Decks = choice?.Decks ?? UsualDecks,
            Hints = choice?.Hints ?? true,
            Seats = seats,
            Players = seats.Select(x => new BlackjackPlayer { SeatId = x.SeatId, Chips = StartWith }).ToList(),
            Deadline = now + TimeToBet(s.Pace),
        };
    }

    // ------------------------------------------------------------------ counting

    /// <summary>What the cards come to, and whether an ace in them still counts as 11 ("soft": one more card can't break it).</summary>
    public static (int Total, bool Soft) Count(IReadOnlyList<string> cards)
    {
        var total = cards.Sum(Worth);
        var aces = cards.Count(c => Cards.Rank(c) == 14);
        for (; total > 21 && aces > 0; aces--) total -= 10;
        return (total, aces > 0);
    }

    private static int Worth(string card) => Cards.Rank(card) switch { 14 => 11, > 10 => 10, var n => n };

    private static bool IsNatural(IReadOnlyList<string> cards) => cards.Count == 2 && Count(cards).Total == 21;

    public static BlackjackPlayer? Find(BlackjackRound r, Guid seatId) => r.Players.FirstOrDefault(p => p.SeatId == seatId);

    /// <summary>The hand they're deciding about, or null when they're done (or sitting this one out).</summary>
    public static BlackjackHand? Active(BlackjackRound r, BlackjackPlayer p) => r.Stage == BlackjackStage.Playing ? p.Hands.FirstOrDefault(h => !h.Done) : null;

    /// <summary>What they can do with that hand.</summary>
    public static IReadOnlyList<BlackjackMove> Moves(BlackjackRound r, BlackjackPlayer p)
    {
        if (Active(r, p) is not { } hand) return [];
        List<BlackjackMove> moves = [BlackjackMove.Hit, BlackjackMove.Stand];
        // Both put the same bet down again.
        if (hand.Cards.Count == 2 && p.Chips >= hand.Bet)
        {
            moves.Add(BlackjackMove.Double);
            if (p.Hands.Count == 1 && Worth(hand.Cards[0]) == Worth(hand.Cards[1])) moves.Add(BlackjackMove.Split);
        }
        return moves;
    }

    // ------------------------------------------------------------------ playing

    internal static void Bet(BlackjackRound r, ParlorState s, PlaceBet c)
    {
        var p = Find(r, c.SeatId) ?? throw new GameRuleException("You're in from the next round.");
        if (c.Chips < MinBet) throw new GameRuleException($"Bet at least {MinBet} chips.");
        if (c.Chips > p.Chips) throw new GameRuleException($"You have {p.Chips} chips.");
        p.Bet = c.Chips;
        p.Chips -= c.Chips;
        p.Missed = 0;
        if (EveryoneHasBet(r)) CloseBets(r, s, c.Now);
    }

    private static bool EveryoneHasBet(BlackjackRound r) => r.Players.All(p => p.Bet is not null || p.Resting || Bots.IsBot(r, p.SeatId));

    /// <summary>The cards go out to everyone who bet.</summary>
    private static void CloseBets(BlackjackRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Night is not null)
            foreach (var p in r.Players.Where(p => p is { Bet: null, Resting: false } && !Bots.IsBot(r, p.SeatId))) p.Resting = ++p.Missed >= BlackjackNight.MissedBets;
        if (r.Players.All(p => p.Bet is null)) { Next(r, s, now); return; }
        foreach (var bot in r.Players.Where(p => Bots.IsBot(r, p.SeatId)))
        {
            bot.Bet = Bots.Bet(bot.Chips);
            bot.Chips -= bot.Bet.Value;
        }
        var playing = r.Players.Where(p => p.Bet is not null).ToList();
        if (r.Shoe.Count < r.Decks * Cards.Pack.Count / 4) Shuffle(r, s);
        foreach (var p in playing) p.Hands = [new BlackjackHand { Bet = p.Bet!.Value, Cards = [Draw(r, s), Draw(r, s)] }];
        r.House = [Draw(r, s), Draw(r, s)];
        r.Stage = BlackjackStage.Playing;
        r.Deadline = now + TimeToPlay(s.Pace);
        foreach (var hand in playing.Select(p => p.Hands[0])) hand.Done = IsNatural(hand.Cards) || IsNatural(r.House);
        foreach (var bot in playing.Where(p => Bots.IsBot(r, p.SeatId)))
            while (CardHints.Blackjack(r, bot) is { } advice) Do(r, s, bot, advice.Move);
        SettleIfDone(r, s, now);
    }

    internal static void Play(BlackjackRound r, ParlorState s, PlayHand c)
    {
        var p = Find(r, c.SeatId) ?? throw new GameRuleException("You're in from the next round.");
        if (!Moves(r, p).Contains(c.Move)) throw new GameRuleException(Active(r, p) is null ? "You're done with this hand." : "You can't do that with this hand.");
        Do(r, s, p, c.Move);
        SettleIfDone(r, s, c.Now);
    }

    private static void Do(BlackjackRound r, ParlorState s, BlackjackPlayer p, BlackjackMove move)
    {
        var hand = Active(r, p)!;
        p.Step++;
        switch (move)
        {
            case BlackjackMove.Hit:
                hand.Cards.Add(Draw(r, s));
                break;
            case BlackjackMove.Stand:
                hand.Done = true;
                break;
            case BlackjackMove.Double:
                p.Chips -= hand.Bet;
                hand.Bet *= 2;
                hand.Cards.Add(Draw(r, s));
                hand.Done = true;
                break;
            case BlackjackMove.Split:
                p.Chips -= hand.Bet;
                var second = new BlackjackHand { Bet = hand.Bet, Cards = [hand.Cards[1]] };
                hand.Cards.RemoveAt(1);
                p.Hands.Add(second);
                foreach (var h in p.Hands)
                {
                    var aces = Cards.Rank(h.Cards[0]) == 14;
                    h.Cards.Add(Draw(r, s));
                    h.Done = aces;
                }
                break;
        }
        foreach (var h in p.Hands) h.Done |= Count(h.Cards).Total >= 21; // nothing left to decide
    }

    internal static void TimeIsUp(BlackjackRound r, ParlorState s, DateTimeOffset now)
    {
        switch (r.Stage)
        {
            case BlackjackStage.Betting: CloseBets(r, s, now); break; // whoever hasn't bet sits this one out
            case BlackjackStage.Playing: Settle(r, s, now); break; // and whoever hasn't decided stands
            case BlackjackStage.Settled: Next(r, s, now); break;
        }
    }

    internal static void SomeoneLeft(BlackjackRound r, ParlorState s, Guid seatId, DateTimeOffset now)
    {
        r.Players.RemoveAll(p => p.SeatId == seatId);
        r.Seats.RemoveAll(x => x.SeatId == seatId);
        if (r.IsOver) return;
        if (r.Players.Count == 0) Finish(r, s);
        else if (r.Stage == BlackjackStage.Betting && EveryoneHasBet(r)) CloseBets(r, s, now);
        else if (r.Stage == BlackjackStage.Playing) SettleIfDone(r, s, now);
    }

    // ------------------------------------------------------------------ settling

    private static void SettleIfDone(BlackjackRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.Players.All(p => p.Hands.All(h => h.Done))) Settle(r, s, now);
    }

    /// <summary>The house turns its second card, draws if anyone's bet still depends on it, and everyone is paid.</summary>
    private static void Settle(BlackjackRound r, ParlorState s, DateTimeOffset now)
    {
        bool Natural(BlackjackPlayer p) => p.Hands.Count == 1 && IsNatural(p.Hands[0].Cards);
        var houseNatural = IsNatural(r.House);
        if (!houseNatural && r.Players.Any(p => !Natural(p) && p.Hands.Any(h => Count(h.Cards).Total <= 21)))
            while (Count(r.House).Total < HouseStandsOn) r.House.Add(Draw(r, s));
        var house = Count(r.House).Total;

        if (r.Night is not null) r.Night.Played++;
        foreach (var p in r.Players.Where(p => p.Hands.Count > 0))
        {
            var back = 0;
            foreach (var h in p.Hands)
            {
                var total = Count(h.Cards).Total;
                h.Done = true;
                h.Result = total > 21 ? BlackjackResult.Bust
                    : Natural(p) ? houseNatural ? BlackjackResult.Push : BlackjackResult.Blackjack
                    : houseNatural ? BlackjackResult.Lost
                    : house > 21 || total > house ? BlackjackResult.Won
                    : total == house ? BlackjackResult.Push
                    : BlackjackResult.Lost;
                back += h.Result switch
                {
                    BlackjackResult.Blackjack => h.Bet + (3 * h.Bet + 1) / 2, // half a chip is rounded up
                    BlackjackResult.Won => 2 * h.Bet,
                    BlackjackResult.Push => h.Bet,
                    _ => 0,
                };
            }
            p.Chips += back;
            var change = back - p.Hands.Sum(h => h.Bet);
            p.Change = change;
            p.SoFar += change;
            p.InARow = change > 0 ? p.InARow + 1 : change < 0 ? 0 : p.InARow;
            s.Tally.Add(Feats.Chips, p.SeatId, p.Chips);
            if (change > 0) s.Tally.Add(Feats.BestHandAtBlackjack, p.SeatId, change);
            if (p.InARow > 1) s.Tally.Add(Feats.HandsInARow, p.SeatId, p.InARow);
            if (p.Hands[0].Result == BlackjackResult.Blackjack) s.Tally.Add(Feats.Naturals, p.SeatId);
        }
        r.Stage = BlackjackStage.Settled;
        r.Deadline = now + TimeToLook(s.Pace);
        if (r.Night is { Played: BlackjackNight.HandsToScore })
        {
            Score(r, s);
            r.Deadline += BlackjackNight.MoreTimeToLook;
        }
    }

    /// <summary>A blackjack night: the last ten hands are worth something, and the next ten start from nothing.</summary>
    private static void Score(BlackjackRound r, ParlorState s)
    {
        var night = r.Night!;
        var worth = new Dictionary<Guid, int>();
        // No last place to leave out, as in an ordinary game: whoever has won nothing gets nothing anyway.
        foreach (var (place, points) in r.Players.Where(p => p.SoFar > 0).GroupBy(p => p.SoFar).OrderByDescending(g => g.Key).Zip(CardPlaces.Usual))
            foreach (var p in place)
            {
                worth[p.SeatId] = points;
                CardPlaces.Give(s, r.Points, p.SeatId, points);
                if (points == CardPlaces.Usual[0]) s.Tally.Add(Feats.TensWon, p.SeatId);
            }
        night.Last = r.Players.Where(p => p.SoFar != 0).OrderByDescending(p => p.SoFar)
            .Select(p => new BlackjackTen(p.SeatId, r.Seats.First(x => x.SeatId == p.SeatId).Name, p.SoFar, worth.GetValueOrDefault(p.SeatId))).ToList();
        foreach (var p in r.Players) p.SoFar = 0;
        (night.Played, night.Scored, night.JustScored) = (0, night.Scored + 1, true);
    }

    // ------------------------------------------------------------------ a blackjack night: people who come and go (#196)

    /// <summary>A bot gives up its chair when there's no other: it was only keeping it warm.</summary>
    public static bool CanSitDown(BlackjackRound r, Guid seatId) =>
        r is { Night: not null, IsOver: false, LastCalled: false } && Find(r, seatId) is null && (r.Players.Count < ParlorGames.MaxPlayers || r.Players.Any(p => Bots.IsBot(r, p.SeatId)));

    internal static void SitDown(BlackjackRound r, ParlorState s, SitDown c)
    {
        if (Find(r, c.SeatId) is { } back) (back.Resting, back.Missed) = (false, 0);
        else
        {
            if (!CanSitDown(r, c.SeatId)) throw new GameRuleException("It's too late to join this one. You're in from the next round.");
            if (r.Players.Count >= ParlorGames.MaxPlayers)
            {
                var bot = r.Players.Last(p => Bots.IsBot(r, p.SeatId)).SeatId;
                r.Players.RemoveAll(p => p.SeatId == bot);
                r.Seats.RemoveAll(x => x.SeatId == bot);
            }
            var player = s.FindPlayer(c.SeatId)!;
            player.SatOut = 0; // the host may have started without them
            r.Seats.Add(new(player.SeatId, player.Name));
            r.Players.Add(new() { SeatId = player.SeatId, Chips = StartWith });
        }
        if (r.Break is { Nobody: true }) ParlorEngine.EndBreak(r, s, c.Now);
    }

    /// <summary>They keep their chair and their chips. A bet that hasn't been played for comes back; a hand that has cards stands.</summary>
    internal static void StepAway(BlackjackRound r, ParlorState s, StepAway c)
    {
        var p = Find(r, c.SeatId)!;
        p.Resting = true;
        if (r.Stage == BlackjackStage.Betting)
        {
            p.Chips += p.Bet ?? 0;
            p.Bet = null;
            if (EveryoneHasBet(r)) CloseBets(r, s, c.Now);
        }
        else if (r.Stage == BlackjackStage.Playing)
        {
            foreach (var h in p.Hands) h.Done = true;
            SettleIfDone(r, s, c.Now);
        }
    }

    /// <summary>The next hand, or the scores after the last.</summary>
    internal static void Next(BlackjackRound r, ParlorState s, DateTimeOffset now)
    {
        if (r.IsLastHand) { Finish(r, s); return; }
        if (r.Night is not null)
        {
            // Everybody has stepped away. It can wait.
            if (r.Players.All(p => p.Resting || Bots.IsBot(r, p.SeatId)))
            {
                (r.Stage, r.Break, r.Deadline) = (BlackjackStage.Settled, new() { Since = now, Nobody = true }, null);
                return;
            }
            r.Night.JustScored = false;
        }
        r.Hand++;
        r.House = [];
        foreach (var p in r.Players)
        {
            (p.Bet, p.Hands, p.Step, p.Change) = (null, [], 0, null);
            p.OnTheHouse = p.Chips < MinBet;
            if (p.OnTheHouse) p.Chips = OnTheHouse;
        }
        r.Stage = BlackjackStage.Betting;
        r.Deadline = now + TimeToBet(s.Pace);
    }

    private static void Finish(BlackjackRound r, ParlorState s)
    {
        r.Stage = BlackjackStage.Scores;
        r.Deadline = null;
        if (r.Night is null) CardPlaces.Award(s, r.Points, r.Players.Select(p => (p.SeatId, p.Chips)));
        // The hands since the last score count when there are enough of them, or when they're all there has been.
        else if (r.Night.Played >= BlackjackNight.EnoughToScore || r.Night is { Scored: 0, Played: > 0 }) Score(r, s);
    }

    private static string Draw(BlackjackRound r, ParlorState s)
    {
        if (r.Shoe.Count == 0) Shuffle(r, s);
        var card = r.Shoe[^1];
        r.Shoe.RemoveAt(r.Shoe.Count - 1);
        return card;
    }

    /// <summary>Every pack back in the shoe and shuffled, except for the cards on the table: those are still being played with.</summary>
    private static void Shuffle(BlackjackRound r, ParlorState s)
    {
        var cards = Enumerable.Repeat(Cards.Pack, r.Decks).SelectMany(pack => pack).ToList();
        foreach (var card in r.House.Concat(r.Players.SelectMany(p => p.Hands).SelectMany(h => h.Cards))) cards.Remove(card);
        r.Shoe = new SeededRandom(s.Seed + 7919L * s.Round + 104_729L * ++r.Shuffles).Pick(cards, cards.Count);
    }
}
