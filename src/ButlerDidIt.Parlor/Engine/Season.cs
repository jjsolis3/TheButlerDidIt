namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// The standings of a group that meets again (#167), without tonight: the evenings before this one, read from the
/// database whenever the party is loaded. The engine gets them handed in, and adds tonight's scores for the screens.
/// </summary>
/// <param name="Id">So the host's menu on the TV knows which one is picked: two groups can have the same name.</param>
/// <param name="Title">What the host calls the group: "Friday crew".</param>
/// <param name="Number">Which of its seasons this is, from 1.</param>
/// <param name="People">Everybody's bests (#196), from all of the group's seasons.</param>
public sealed record SeasonSoFar(Guid Id, string Title, int Number, IReadOnlyList<SeasonPlayer> Players, IReadOnlyList<PersonSoFar> People);

public sealed record SeasonPlayer(string Name, int Points);

public static class Season
{
    /// <summary>
    /// What makes two names the same person. Guests have no account, so a name is all there is to know someone by from
    /// one evening to the next. Capitals and stray spaces don't count; anything more is for the host to put right.
    /// </summary>
    public static string Key(string name) => string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    /// <summary>The standings with tonight's scores added. Best first; equal points in alphabetical order.</summary>
    public static SeasonView With(SeasonSoFar season, ParlorState s)
    {
        var tonight = s.Players.ToDictionary(p => Key(p.Name));
        var before = season.Players.Select(p => tonight.Remove(Key(p.Name), out var here)
            ? new SeasonPlayerView(here.Name, p.Points + here.Score, here.Score)
            : new SeasonPlayerView(p.Name, p.Points, null));
        // ToList first: what's left in "tonight" is known only once everyone from before has been through.
        var known = before.ToList();
        return new(season.Id, season.Title, season.Number, known.Concat(tonight.Values.Select(p => new SeasonPlayerView(p.Name, p.Score, p.Score)))
            .OrderByDescending(p => p.Points).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList());
    }
}
