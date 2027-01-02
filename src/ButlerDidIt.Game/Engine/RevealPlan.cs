using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Game.Engine;

/// <summary>What a step of the reveal shows (#184).</summary>
public enum RevealStage
{
    /// <summary>One guest's accusation is read out. A step for each guest who made one.</summary>
    Accusation,

    /// <summary>The suspects are crossed off one by one, until two are left.</summary>
    Suspects,

    /// <summary>The killer, the motive and the method.</summary>
    Killer,

    /// <summary>How it was done, a paragraph at a time.</summary>
    Explanation,

    /// <summary>"How close were we?": whom everybody suspected in each act, and what really happened when.</summary>
    HowClose,
}

/// <summary>
/// The order of the reveal. It depends on the evening (how many guests accused somebody), so every screen gets told which
/// stage it's at instead of counting the steps itself.
/// </summary>
public static class RevealPlan
{
    public static IReadOnlyList<RevealStage> Steps(GameState s, Scenario scenario) =>
    [
        .. Enumerable.Repeat(RevealStage.Accusation, Accusers(s).Count),
        RevealStage.Suspects,
        RevealStage.Killer,
        .. Enumerable.Repeat(RevealStage.Explanation, scenario.Solution.Explanation.Count),
        RevealStage.HowClose,
    ];

    /// <summary>Guests who accused somebody, in the order they joined. The order says nothing about who was right.</summary>
    public static IReadOnlyList<PlayerState> Accusers(GameState s) => s.Players.Where(p => s.Accusations.ContainsKey(p.SeatId)).ToList();

    /// <summary>
    /// The innocent, in the order they're crossed off: the least accused first. One is kept back to stand beside the killer
    /// to the last: whoever fooled the most guests. Nothing here tells the two that are left apart.
    /// </summary>
    public static IReadOnlyList<string> CrossedOff(GameState s, Scenario scenario)
    {
        var innocent = GameEngine.CharactersInPlay(s, scenario).Where(c => c.Id != scenario.Solution.MurdererId)
            .OrderBy(c => s.Accusations.Values.Count(a => a.SuspectId == c.Id))
            .ThenBy(c => scenario.Clues.Count(clue => clue.PointsTo.Contains(c.Id)))
            .Select(c => c.Id).ToList();
        return innocent.Take(Math.Max(0, innocent.Count - 1)).ToList();
    }
}
