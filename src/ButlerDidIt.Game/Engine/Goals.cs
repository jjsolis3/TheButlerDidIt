using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Game.Engine;

/// <summary>
/// How one goal turned out. <see cref="Done"/> is null while it's still open: nobody has voted on it yet.
/// <see cref="Why"/> is the game's reason when it decided by itself.
/// </summary>
public sealed record GoalResult(int Index, Objective Goal, bool? Done, bool ByTable, int Yes, int No, string? Why);

/// <summary>
/// The goals round (#184): after the truth is out, one guest at a time is on the big screen with the three goals they've
/// been chasing in secret. The game stamps the ones it can tell by itself; for the rest the guest makes their case and the
/// others vote. Every goal pulled off is a point.
/// </summary>
public static class Goals
{
    public const int Points = 1;

    /// <summary>The guests with goals to show, in the order they joined, the killer last.</summary>
    public static IReadOnlyList<PlayerState> Order(GameState s, Scenario scenario) => s.Players
        .Where(p => Of(scenario, p).Count > 0)
        .OrderBy(p => p.CharacterId == scenario.Solution.MurdererId) // false sorts before true, and OrderBy keeps the rest in order
        .ToList();

    /// <summary>Whose goals are on the big screen now, if anybody's.</summary>
    public static PlayerState? OnStage(GameState s, Scenario scenario) =>
        s.Phase == Phase.Goals ? Order(s, scenario).ElementAtOrDefault(s.GoalStep) : null;

    public static IReadOnlyList<Objective> Of(Scenario scenario, PlayerState player) =>
        player.CharacterId is { } id && scenario.FindCharacter(id) is { } c ? c.Private.Objectives : [];

    public static IReadOnlyList<GoalResult> Judge(GameState s, Scenario scenario, PlayerState player) =>
        Of(scenario, player).Select((goal, i) => Judge(s, scenario, player, goal, i)).ToList();

    public static int Count(GameState s, Scenario scenario, PlayerState player) =>
        Judge(s, scenario, player).Count(g => g.Done == true);

    private static GoalResult Judge(GameState s, Scenario scenario, PlayerState player, Objective goal, int index)
    {
        if (ByTheGame(s, scenario, player, goal) is { } decided)
            return new GoalResult(index, goal, decided.Done, ByTable: false, 0, 0, decided.Why);

        var votes = s.GoalVotes.Where(v => v.OwnerSeatId == player.SeatId && v.Goal == index).ToList();
        var yes = votes.Count(v => v.Done);
        var no = votes.Count - yes;
        // A tie goes to the guest: half the room was convinced.
        return new GoalResult(index, goal, votes.Count == 0 ? null : yes >= no, ByTable: true, yes, no, null);
    }

    /// <summary>What the game can tell without asking anybody, or null when it's for the table.</summary>
    private static (bool Done, string Why)? ByTheGame(GameState s, Scenario scenario, PlayerState player, Objective goal)
    {
        var others = s.Players.Where(p => p.SeatId != player.SeatId).ToList();
        string NameOf(string characterId) => characterId == player.CharacterId ? "them" : scenario.FindCharacter(characterId)?.Name ?? characterId;
        // Only people at the party can be accused. A goal about somebody who never came is for the table.
        List<string> Present() => goal.About.Where(id => GameEngine.CharactersInPlay(s, scenario).Any(c => c.Id == id)).ToList();
        List<(string Who, string Suspect)> Accusers(List<string> suspects) => others
            .Where(p => s.Accusations.TryGetValue(p.SeatId, out var a) && suspects.Contains(a.SuspectId))
            .Select(p => (p.Name, NameOf(s.Accusations[p.SeatId].SuspectId))).ToList();

        switch (goal.Check)
        {
            case GoalCheck.NamesKiller:
                if (!s.Accusations.TryGetValue(player.SeatId, out var mine)) return (false, "Named nobody.");
                return (mine.SuspectId == scenario.Solution.MurdererId, $"Named {(mine.SuspectId == player.CharacterId ? "themselves" : NameOf(mine.SuspectId))}.");

            case GoalCheck.NotCaught:
                var named = Accusers([scenario.Solution.MurdererId]).Count;
                return (named * 2 < others.Count, $"Named by {named} of the other {others.Count}.");

            case GoalCheck.KeepsSecret:
                return s.RevealedSecrets.Any(r => goal.About.Contains(r.SecretId)) ? (false, "Told everybody.") : null;

            case GoalCheck.Accused or GoalCheck.NotAccused when Present() is { Count: > 0 } about:
                var accusers = Accusers(about);
                var why = accusers.Count switch
                {
                    0 => $"Nobody accused {string.Join(" or ", about.Select(NameOf))}.",
                    1 => $"{accusers[0].Who} accused {accusers[0].Suspect}.",
                    _ => $"{accusers.Count} guests accused {string.Join(" or ", accusers.Select(a => a.Suspect).Distinct())}.",
                };
                return ((goal.Check == GoalCheck.Accused) == (accusers.Count > 0), why);

            default:
                return null;
        }
    }

    /// <summary>How this goal will be decided, in a few words for whoever has to pull it off.</summary>
    public static string Rule(Scenario scenario, Character owner, Objective goal)
    {
        string Names() => string.Join(" or ", goal.About.Select(id => id == owner.Id ? "you" : scenario.FindCharacter(id)?.Name ?? id));
        return goal.Check switch
        {
            GoalCheck.NamesKiller => "You do it by naming the killer.",
            GoalCheck.NotCaught => "You do it if fewer than half of the other guests name you.",
            GoalCheck.KeepsSecret => "Reveal that secret and it's lost. If you don't, the table says whether it stayed hidden.",
            GoalCheck.Accused => $"You do it if another guest accuses {Names()}.",
            GoalCheck.NotAccused => $"You do it if no other guest accuses {Names()}.",
            _ => "The table votes on this one at the end.",
        };
    }

    /// <summary>How many of the other guests have voted on everything there is to vote on for this one.</summary>
    public static int Voted(GameState s, Scenario scenario, PlayerState owner)
    {
        var open = Judge(s, scenario, owner).Count(g => g.ByTable);
        return open == 0 ? 0 : Voters(s, owner).Count(p => s.GoalVotes.Count(v => v.OwnerSeatId == owner.SeatId && v.VoterSeatId == p.SeatId) >= open);
    }

    public static IEnumerable<PlayerState> Voters(GameState s, PlayerState owner) => s.Players.Where(p => p.SeatId != owner.SeatId);
}
