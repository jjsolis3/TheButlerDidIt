using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;
using ButlerDidIt.Parlor.Engine;

namespace ButlerDidIt.Parlor.Tests;

/// <summary>What the tests of Crazy Eights, Cheat and the bots (#181) have in common: people, a table, and a second look at it.</summary>
internal static class CardTableTests
{
    public static readonly DateTimeOffset T0 = new(2027, 1, 1, 22, 0, 0, TimeSpan.Zero);
    public static readonly ParlorDecks Decks = ParlorDecks.Load(Path.Combine(AppContext.BaseDirectory, "content"));

    public static Guid Seat(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");
    public static ParlorState Do(ParlorState s, ParlorCommand c) => ParlorEngine.Apply(s, Decks, c);
    public static ParlorState Copy(ParlorState s) => GameJson.Deserialize<ParlorState>(GameJson.Serialize(s));
    public static ParlorState TimeUp(ParlorState s) => Do(s, new ParlorTick(ParlorEngine.NextDueAt(s)!.Value));
    public static string Json(object? view) => GameJson.Serialize(view);
    public static ParlorPlayerScreen Phone(ParlorState s, Guid seat) => ParlorProjector.Player(s, seat, T0);

    public static ParlorState Evening(int people, long seed = 7, ContentRating rating = ContentRating.Family)
    {
        var s = ParlorEngine.NewEvening(seed, rating);
        for (var i = 1; i <= people; i++) s = Do(s, new AddParlorPlayer(T0, Seat(i), $"Player {i}", IsHost: i == 1, IsLocal: false));
        return s;
    }

    public static ParlorState Started(ParlorGame game, int people, int bots = 0, int? hands = 1, Pace pace = Pace.Normal, long seed = 7) =>
        Do(Evening(people, seed, game.AdultsOnly ? ContentRating.Mature : ContentRating.Family), new StartRound(T0, game.Id, pace, new CardTable(hands, Bots: bots)));

    public static List<string> Cards(string cards) => cards.Length == 0 ? [] : [.. cards.Split(' ')];

    /// <summary>Every card is somewhere, and only there.</summary>
    public static void AllThere(ParlorState s)
    {
        var (packs, cards) = s.Eights is { } e
            ? (e.Packs, e.Players.SelectMany(p => p.Cards).Concat(e.Pile).Concat(e.Stock))
            : (s.Cheat!.Packs, s.Cheat.Players.SelectMany(p => p.Cards).Concat(s.Cheat.Pile.Select(x => x.Card)).Concat(s.Cheat.Claim is { By: null } c ? c.Cards : []));
        Assert.Equal(Enumerable.Repeat(Engine.Cards.Pack, packs).SelectMany(x => x).Order(), cards.Order());
    }

    /// <summary>A person's turn, or their say, by what the hint would be; the clock for the rest.</summary>
    public static ParlorState PlayOn(ParlorState s, Func<Guid, bool>? byHint = null)
    {
        foreach (var seat in s.Players.Select(p => p.SeatId).Where(byHint ?? (_ => true)))
        {
            switch (s.Current)
            {
                case BlackjackRound { Stage: BlackjackStage.Betting } r when Blackjack.Find(r, seat) is { Bet: null }:
                    return Do(s, new PlaceBet(T0, seat, s.Round, r.Hand, Blackjack.MinBet));
                case BlackjackRound r when CardHints.For(s, seat) is { } hint:
                    return Do(s, new PlayHand(T0, seat, s.Round, r.Hand, Blackjack.Find(r, seat)!.Step, Enum.Parse<BlackjackMove>(hint.Title)));
                case EightsRound r when r.Up == seat:
                    var advice = CardHints.Eights(r, CrazyEights.Find(r, seat)!);
                    return Do(s, advice.Card is { } card ? new LayCard(T0, seat, s.Round, r.Turn, card, advice.Suit) : new DrawOrPass(T0, seat, s.Round, r.Turn));
                case CheatRound { Stage: CheatStage.Playing } r when r.Up == seat:
                    return Do(s, new PutDown(T0, seat, s.Round, r.Turn, CheatHints.PutDown(CardHints.Seen(r, Cheat.Find(r, seat)!)).Cards));
                case CheatRound r when Cheat.CanDoubt(r, seat):
                    return Do(s, new DoubtIt(T0, seat, s.Round, r.Turn, CheatHints.Doubt(CardHints.Seen(r, Cheat.Find(r, seat)!)).Cheat));
            }
        }
        if (s.Current is ICardGame { HandIsOver: true } game) return Do(s, new NextHand(T0, null, s.Round, game.Hand));
        if (s.Cheat is { Stage: CheatStage.Turned } turned) return Do(s, new GoOn(T0, null, s.Round, turned.Turn));
        return TimeUp(s);
    }
}
