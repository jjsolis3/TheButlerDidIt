using System.Security.Cryptography;
using System.Text;
using ButlerDidIt.Game;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// Players for the empty chairs in the card games (#181), so that two people can play Cheat, and one can practice alone.
///
/// A bot is a seat in the round and nothing else: it isn't at the party, it has no phone, and the points it wins are
/// nobody's. It does what a hint (#175) would tell it, and like a hint it gets to see only what somebody in that chair
/// would: <see cref="CardHints"/> makes the table as they see it, and the thinking is done from there.
/// </summary>
public static class Bots
{
    /// <summary>The most there can be: with one person, as many as there are chairs.</summary>
    public const int Most = ParlorGames.MaxPlayers - 1;

    /// <summary>
    /// How long a bot takes, with or without a clock: long enough to see what the one before did. The clock is looked at
    /// every two seconds, so this is one look later.
    /// </summary>
    public static readonly TimeSpan Thinks = TimeSpan.FromSeconds(1.5);

    /// <summary>The staff. It's that kind of house.</summary>
    private static readonly string[] Staff =
        ["The Cook", "The Gardener", "The Footman", "The Governess", "The Chauffeur", "The Housekeeper", "The Gamekeeper", "The Valet", "The Piano Tuner", "The Night Porter", "The Parlormaid", "The Coachman"];

    /// <summary>Everyone at the table: the people at the party, and as many of the staff as were asked for and fit in.</summary>
    internal static List<RoundSeat> Table(ParlorState s, CardTable? choice)
    {
        var seats = s.Players.Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
        var wanted = Math.Min(choice?.Bots ?? 0, ParlorGames.MaxPlayers - seats.Count);
        if (wanted <= 0) return seats;
        // Always the same staff for the same round, so a reloaded game doesn't change its guests.
        var rng = new SeededRandom(s.Seed + 7919L * s.Round + 15_485_863L);
        var taken = s.Players.Select(p => Season.Key(p.Name)).ToHashSet();
        foreach (var name in rng.Pick(Staff.Where(n => !taken.Contains(Season.Key(n))).ToList(), wanted))
            seats.Add(new(Id(s, name), name) { IsBot = true });
        return seats;
    }

    /// <summary>
    /// Every screen gets these ids, so they aren't made of the generator's own bytes: it's built to be repeatable, not to keep
    /// a secret, and the seed behind it deals everyone's cards. A hash only goes one way.
    /// </summary>
    private static Guid Id(ParlorState s, string name) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"{s.Seed} {s.Round} {name}")).AsSpan(0, 16));

    public static bool IsBot(IParlorRound r, Guid? seatId) => r.Seats.Any(x => x.SeatId == seatId && x.IsBot);

    /// <summary>A bet in Blackjack: about a tenth of what it has, in tens.</summary>
    internal static int Bet(int chips) => Math.Clamp(chips / 100 * 10, Blackjack.MinBet, chips);
}
