using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>Who decides what's played next (#196). The host still starts it, and can always pick something else.</summary>
public enum NextBy
{
    Host,

    /// <summary>Everybody votes, after every round.</summary>
    Vote,

    /// <summary>It was settled at the beginning: a line-up for the time there is.</summary>
    Programme,
}

/// <summary>A vote for the next game. Nobody sees what anybody else likes before it's counted.</summary>
public sealed class GameVote
{
    /// <summary>The evening's how-manieth, so a late tap can't count for the next one.</summary>
    public int Number { get; set; }

    /// <summary>Who has voted, and for which games.</summary>
    public Dictionary<Guid, List<string>> Hearts { get; set; } = [];

    /// <summary>Once it's counted: hearts for every game that got any.</summary>
    public Dictionary<string, int>? Count { get; set; }
    public string? Winner { get; set; }
}

/// <summary>What the evening is going to look like, and how far it has got.</summary>
public sealed class EveningPlan
{
    /// <summary>How long they said they have.</summary>
    public int Minutes { get; set; }

    /// <summary>In order: what has been played, and then what's still to come.</summary>
    public List<PlannedGame> Games { get; set; } = [];
    public int Made { get; set; }

    public PlannedGame? Next => Games.Find(g => g.Round is null);
}

public sealed class PlannedGame
{
    /// <summary>Counts up, so the host's taps say which one they're about.</summary>
    public int Id { get; set; }
    public string GameId { get; set; } = "";

    /// <summary>About how long it takes with these people.</summary>
    public int Minutes { get; set; }

    /// <summary>The round it was played in. Null while it's still to come.</summary>
    public int? Round { get; set; }
}

/// <summary>The room picks the next game (#196), or a programme does.</summary>
public static class WhatsNext
{
    /// <summary>Hearts to give away in a vote. With one each, a room of six ends up with six games.</summary>
    public const int Hearts = 3;

    /// <summary>How long an evening can be planned for.</summary>
    public static readonly IReadOnlyList<int> MinutesToChoose = [30, 60, 90, 120, 180];

    /// <summary>What these people can play at this party. For a card table with empty chairs there are bots.</summary>
    public static IReadOnlyList<ParlorGame> Ballot(ParlorState s) =>
        ParlorGames.All.Where(g => (s.Rating != ContentRating.Family || !g.AdultsOnly) && (g.HasBots || s.Players.Count >= g.MinPlayers)).ToList();

    // ------------------------------------------------------------------ the vote

    internal static void Set(ParlorState s, NextBy by)
    {
        s.NextBy = by;
        if (by != NextBy.Vote) s.Vote = null;
        else OpenVote(s);
    }

    /// <summary>A new one, when the room votes and there's something to vote about.</summary>
    internal static void OpenVote(ParlorState s)
    {
        if (s.NextBy == NextBy.Vote && s.BetweenRounds) s.Vote = new() { Number = ++s.VotesHeld };
    }

    internal static void Give(ParlorState s, GiveHearts c)
    {
        var games = c.Games.Distinct().ToList();
        if (games.Count > Hearts) throw new GameRuleException($"You have {Hearts} hearts to give.");
        var ballot = Ballot(s);
        if (games.Any(g => ballot.All(x => x.Id != g))) throw new GameRuleException("That one can't be played now. Pick another.");
        s.Vote!.Hearts[c.SeatId] = games;
        CountIfAllIn(s);
    }

    /// <summary>In the lobby the host decides when: whoever votes first would otherwise decide for everyone who's still at the door.</summary>
    internal static void CountIfAllIn(ParlorState s)
    {
        if (s is { Vote: { Count: null } vote, Phase: ParlorPhase.Playing } && s.Players.Count > 0 && s.Players.All(p => vote.Hearts.ContainsKey(p.SeatId))) Count(s);
    }

    /// <summary>
    /// The most hearts. When it's close, what hasn't been played for the longest; then it's luck. The same goes for a room
    /// that doesn't mind.
    /// </summary>
    internal static void Count(ParlorState s)
    {
        var vote = s.Vote!;
        var ballot = Ballot(s);
        var hearts = vote.Hearts.Where(x => s.FindPlayer(x.Key) is not null).SelectMany(x => x.Value).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        vote.Count = ballot.Where(g => hearts.ContainsKey(g.Id)).ToDictionary(g => g.Id, g => hearts[g.Id]);
        vote.Winner = new SeededRandom(s.Seed + 49_979_687L * vote.Number).Pick(ballot, ballot.Count)
            .OrderByDescending(g => vote.Count.GetValueOrDefault(g.Id)).ThenBy(g => LastPlayed(s, g)).FirstOrDefault()?.Id;
    }

    private static int LastPlayed(ParlorState s, ParlorGame game) => s.Notes.FindLast(n => n.GameId == game.Id)?.Round ?? 0;

    // ------------------------------------------------------------------ the programme

    /// <summary>A round was dealt: it's the one that was planned, or the host wanted something else first.</summary>
    internal static void Played(ParlorState s, ParlorGame game)
    {
        s.Vote = null;
        if (s.Plan is not { } plan) return;
        var at = plan.Games.FindIndex(g => g.Round is null);
        if (at >= 0 && plan.Games[at].GameId == game.Id) plan.Games[at].Round = s.Round;
        else plan.Games.Insert(at < 0 ? plan.Games.Count : at, new() { Id = ++plan.Made, GameId = game.Id, Minutes = MinutesFor(game, s.Players.Count, s.Pace), Round = s.Round });
    }

    /// <summary>A line-up for the time there is. What has been played tonight stays, and what was still to come is planned again.</summary>
    internal static void Plan(ParlorState s, PlanEvening c)
    {
        if (!MinutesToChoose.Contains(c.Minutes)) throw new GameRuleException("Pick how long you have.");
        if (s.Players.Count < 2) throw new GameRuleException("Wait for your guests: what you can play depends on how many you are.");
        var plan = s.Plan ?? new();
        plan.Games.RemoveAll(g => g.Round is null);
        plan.Minutes = c.Minutes;
        s.Plan = plan;
        var left = c.Minutes;
        while (Pick(s, plan, plan.Games.LastOrDefault()?.GameId, null, c.Pace, left) is { } next)
        {
            plan.Games.Add(next);
            left -= next.Minutes;
        }
        s.NextBy = NextBy.Programme;
        s.Vote = null;
    }

    /// <summary>The host would rather have something else there.</summary>
    internal static void Swap(ParlorState s, SwapPlanned c)
    {
        var plan = s.Plan!;
        var at = plan.Games.FindIndex(g => g.Id == c.Id);
        var old = plan.Games[at];
        if (Pick(s, plan, at > 0 ? plan.Games[at - 1].GameId : null, at + 1 < plan.Games.Count ? plan.Games[at + 1].GameId : null, c.Pace, int.MaxValue, old.GameId) is { } next) plan.Games[at] = next;
    }

    /// <summary>
    /// The next one in a line-up: one that hasn't been on it, or not as often as the others; something else than what comes
    /// before and after it, after drawing no drawing; and for the first of the evening something that anybody can do at
    /// once. Then it's luck. Null when there's no time for anything more.
    /// </summary>
    private static PlannedGame? Pick(ParlorState s, EveningPlan plan, string? before, string? after, Pace pace, int left, string? not = null)
    {
        var (people, id) = (s.Players.Count, ++plan.Made);
        var moods = new[] { before, after }.OfType<string>().Select(g => ParlorGames.Find(g)!.Mood).ToList();
        var luck = new SeededRandom(s.Seed + 67_867_967L * id);
        // Nearly enough time is enough: nobody gets up from the table on the minute.
        var fits = Ballot(s).Where(g => g.Id != not && people >= g.MinPlayers && MinutesFor(g, people, pace) <= left + 4L && left >= 5).ToList();
        return luck.Pick(fits, fits.Count)
            .OrderBy(g => plan.Games.Count(x => x.GameId == g.Id)).ThenBy(g => moods.Contains(g.Mood)).ThenBy(g => before is null && !g.BreaksTheIce)
            .Select(g => new PlannedGame { Id = id, GameId = g.Id, Minutes = MinutesFor(g, people, pace) }).FirstOrDefault();
    }

    /// <summary>About how long a round takes, with explaining it, the scores, and somebody fetching a drink. From playing them, not from adding up the clocks.</summary>
    public static int MinutesFor(ParlorGame game, int people, Pace pace)
    {
        var n = Math.Max(people, game.MinPlayers);
        var minutes = game.Id switch
        {
            "doodle-relay" => 4 + 1.5 * n,
            "flock-together" => 8,
            "blend-in" => 4 + 0.6 * n,
            "slip-up" => 3 + 1.6 * n,
            "mind-the-butler" => 14,
            "ring-for-service" => 7,
            "best-served-witty" => 4 + 0.9 * n,
            "nobody-leaves-this-house" => 16,
            "a-pinch-of-truth" => 11,
            "somewhere-between" => 4 + 1.1 * n,
            "crazy-eights" => 13,
            "cheat" => 16,
            "blackjack" => 11,
            _ => 24, // poker
        };
        return (int)Math.Round(minutes * pace switch { Pace.Quick => 0.8, Pace.Relaxed => 1.3, Pace.NoClock => 1.3, _ => 1 });
    }
}
