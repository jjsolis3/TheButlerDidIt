using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// A poker night (#196): one tournament, until somebody has every chip.
///
/// - The blinds go up with the clock, not with the hands: that's what ends it in about the time the host picked, however
///   fast people play. A level only changes between two hands.
/// - During the first levels the doors are open. Somebody who comes late gets the same chips as everybody began with, and
///   whoever is out can come back once. Nobody should have to watch for an hour over one unlucky hand.
/// - It's worth more to the evening than a few hands are, because it takes as long as a few games: 10, 6 and 3 points, and
///   one more for everybody you knock out.
/// - Somebody who steps away keeps their chips, and pays their blinds: their turns are folded for them, at once.
/// </summary>
public sealed class PokerNight
{
    public const int UsualMinutes = 60;

    /// <summary>About how long it can take: half an hour, an hour or two.</summary>
    public static readonly IReadOnlyList<int> MinutesToChoose = [30, 60, 120];

    /// <summary>A hundred big blinds: room to play before it gets serious.</summary>
    public const int StartWith = 2_000;

    /// <summary>The level the doors close after.</summary>
    public const int OpenUntil = 4;

    public static readonly IReadOnlyList<int> ByPlace = [10, 6, 3];
    public const int ForAKnockout = 1;

    /// <summary>With somebody left alone at the table, this long for the others to say that they're coming back.</summary>
    public static readonly TimeSpan TimeToComeBack = TimeSpan.FromSeconds(30);

    public static readonly TimeSpan TimeForTheOthers = TimeSpan.FromSeconds(8);

    /// <summary>The small blind of each level. The big blind is twice that.</summary>
    private static readonly int[] SmallBlinds = [10, 15, 25, 50, 75, 100, 150, 200, 300, 400, 600, 800, 1_000, 1_500, 2_000, 3_000, 4_000, 6_000, 8_000];

    public static int SmallBlind(int level) => SmallBlinds[Math.Min(level, SmallBlinds.Length) - 1];

    public int Minutes { get; set; } = UsualMinutes;
    public bool SecondChance { get; set; } = true;

    /// <summary>From 1.</summary>
    public int Level { get; set; } = 1;

    /// <summary>When the blinds go up: with the first hand after this.</summary>
    public DateTimeOffset LevelEnds { get; set; }

    /// <summary>Who sits down with the next hand: latecomers, and whoever takes their second chance.</summary>
    public List<Guid> Arriving { get; set; } = [];

    /// <summary>Who has had their second chance.</summary>
    public List<Guid> CameBack { get; set; } = [];

    /// <summary>It's usually decided in the tenth level or so.</summary>
    [JsonIgnore]
    public TimeSpan LevelTime => TimeSpan.FromMinutes(Minutes / 10.0);

    [JsonIgnore]
    public bool DoorsOpen => Level <= OpenUntil;
}
