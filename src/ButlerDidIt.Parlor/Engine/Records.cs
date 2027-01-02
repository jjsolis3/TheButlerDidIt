namespace ButlerDidIt.Parlor.Engine;

/// <summary>What somebody did on an earlier evening of the same group: one row of its standings.</summary>
public sealed record PastEvening(string Name, DateTimeOffset On, IReadOnlyDictionary<string, int> Feats);

/// <summary>Somebody's best at one thing, and when that was.</summary>
public sealed record Best(int Value, DateTimeOffset On);

/// <summary>Everybody who has played with a group, and the best they've done at everything that's counted.</summary>
public sealed record PersonSoFar(string Name, IReadOnlyDictionary<string, Best> Bests);

/// <param name="Who">More than one when they're equal.</param>
/// <param name="Before">What it was, and whose. Null for a record that stands.</param>
public sealed record GroupRecord(Feat Feat, int Value, IReadOnlyList<string> Who, DateTimeOffset? On, (int Value, IReadOnlyList<string> Who)? Before = null);

/// <summary>
/// A group's records and everybody's own bests (#196). They belong to a group that meets again, like the standings, and go by
/// the same names. They're for all of its evenings: a new season starts the points again, and not these.
/// </summary>
public static class Records
{
    public static IReadOnlyList<PersonSoFar> SoFar(IEnumerable<PastEvening> evenings) =>
        evenings.GroupBy(x => Season.Key(x.Name)).Select(mine =>
        {
            var byDate = mine.OrderBy(x => x.On).ToList();
            var bests = new Dictionary<string, Best>();
            foreach (var evening in byDate)
                foreach (var (id, n) in evening.Feats)
                {
                    if (Feats.Find(id) is not { Record: not null } feat) continue;
                    if (!bests.TryGetValue(id, out var best)) bests[id] = new(n, evening.On);
                    else if (feat.Ever) bests[id] = new(best.Value + n, evening.On);
                    else if (feat.Compare(n, best.Value) > 0) bests[id] = new(n, evening.On);
                }
            return new PersonSoFar(byDate[^1].Name, bests);
        }).ToList();

    /// <summary>The records as they stand, without tonight.</summary>
    public static IReadOnlyList<GroupRecord> Of(IReadOnlyList<PersonSoFar> people) =>
        Feats.All.Where(f => f.Record is not null).Select(f => Of(people, f)).OfType<GroupRecord>().ToList();

    private static GroupRecord? Of(IReadOnlyList<PersonSoFar> people, Feat feat)
    {
        var has = people.Where(p => p.Bests.ContainsKey(feat.Id)).Select(p => (p.Name, Best: p.Bests[feat.Id])).ToList();
        if (has.Count == 0) return null;
        var value = has.Select(x => x.Best.Value).Aggregate((a, b) => feat.Compare(a, b) >= 0 ? a : b);
        var who = has.Where(x => x.Best.Value == value).OrderBy(x => x.Best.On).ToList();
        return new(feat, value, who.Select(x => x.Name).ToList(), who[0].Best.On);
    }

    /// <summary>The records tonight has broken. Only what was a record before: on a group's first evening everything would be one.</summary>
    /// <param name="tonight">What everybody has done tonight.</param>
    public static IReadOnlyList<GroupRecord> Broken(IReadOnlyList<PersonSoFar> people, Tally tonight, IReadOnlyList<ParlorPlayer> players)
    {
        var broken = new List<GroupRecord>();
        foreach (var feat in Feats.All.Where(f => f.Record is not null))
        {
            if (Of(people, feat) is not { } record) continue;
            var now = players.Where(p => Did(tonight, p, feat) is not null).Select(p => (p.Name, Value: Together(people, tonight, p, feat))).ToList();
            if (now.Count == 0) continue;
            var best = now.Select(x => x.Value).Aggregate((a, b) => feat.Compare(a, b) >= 0 ? a : b);
            if (feat.Compare(best, record.Value) > 0) broken.Add(new(feat, best, now.Where(x => x.Value == best).Select(x => x.Name).ToList(), null, (record.Value, record.Who)));
        }
        return broken;
    }

    /// <summary>Broken by the last round, and not by one before it: that's news.</summary>
    public static IReadOnlyList<GroupRecord> BrokenJustNow(IReadOnlyList<PersonSoFar> people, ParlorState s)
    {
        if (s.Notes.Count == 0 || s.Notes[^1].Round != s.Round) return [];
        var before = Broken(people, Awards.Evening(s.Notes, s.Notes.Count - 1), s.Players).Select(x => x.Feat).ToHashSet();
        return Broken(people, Awards.Evening(s.Notes), s.Players).Where(x => !before.Contains(x.Feat)).ToList();
    }

    /// <summary>What somebody did better tonight than ever before, with what their best was. Nothing for their first evening.</summary>
    public static IReadOnlyList<GroupRecord> OwnBests(IReadOnlyList<PersonSoFar> people, Tally tonight, ParlorPlayer player)
    {
        if (people.FirstOrDefault(p => Season.Key(p.Name) == Season.Key(player.Name)) is not { } before) return [];
        // What adds up over the evenings is better every time.
        return Feats.All.Where(f => f is { Record: not null, Ever: false } && before.Bests.ContainsKey(f.Id) && Did(tonight, player, f) is { } n && f.Compare(n, before.Bests[f.Id].Value) > 0)
            .Select(f => new GroupRecord(f, Did(tonight, player, f)!.Value, [player.Name], null, (before.Bests[f.Id].Value, [before.Name]))).ToList();
    }

    private static int? Did(Tally tonight, ParlorPlayer p, Feat feat) => tonight.Counts.TryGetValue(p.SeatId, out var did) && did.TryGetValue(feat.Id, out var n) ? n : null;

    private static int Together(IReadOnlyList<PersonSoFar> people, Tally tonight, ParlorPlayer p, Feat feat)
    {
        var n = Did(tonight, p, feat)!.Value;
        return feat.Ever && people.FirstOrDefault(x => Season.Key(x.Name) == Season.Key(p.Name))?.Bests.GetValueOrDefault(feat.Id) is { } before ? before.Value + n : n;
    }
}
