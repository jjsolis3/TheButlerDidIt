using ButlerDidIt.Game;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>A title somebody went home with.</summary>
/// <param name="Name">Kept, like the names in the round notes, so that the recap doesn't need the players.</param>
/// <param name="Why">"fooled people 5 times"</param>
public sealed record EveningTitle(Guid SeatId, string Name, string Icon, string Title, string Why);

/// <summary>
/// The prize giving (#196): one title for everybody who played, and no title twice. Whoever won the evening can be seen on
/// the scoreboard. This is about everything else people were good at, and about going home with something.
/// </summary>
public static class Awards
{
    /// <summary>For those who weren't the best at anything that's counted. They don't claim anything that could be wrong.</summary>
    private static readonly (string Icon, string Title, string Why)[] ForEverybody =
    [
        ("🤝", "Good Sport", "played along with everything"),
        ("🐎", "The Dark Horse", "next time, watch out for this one"),
        ("🛋️", "Best Company", "it wouldn't have been the same evening without them"),
        ("🎩", "Guest of Honor", "the best seat in the house is always theirs"),
        ("🥨", "Keeper of the Snacks", "somebody had to guard them"),
        ("🍀", "The Lucky Charm", "everybody near them did well"),
        ("👑", "Royalty in Disguise", "far too polite to win"),
        ("🧘", "The Philosopher", "it was never about the points"),
        ("🎭", "The Most Mysterious Guest", "nobody knows what they were up to"),
        ("📣", "Cheerleader-in-Chief", "every game needs one"),
        ("🌙", "Life of the Party", "ask anybody who was there"),
        ("🕰️", "One More Round", "would happily have gone on all night"),
    ];

    /// <summary>What everybody has done in the evening's first rounds, or in all of them.</summary>
    public static Tally Evening(IReadOnlyList<RoundNote> notes, int? rounds = null)
    {
        var all = new Tally();
        var streaks = new Dictionary<Guid, int>();
        foreach (var note in notes.Take(rounds ?? notes.Count))
        {
            all.Add(new Tally { Counts = note.Feats });
            // A round somebody wasn't in doesn't end their streak. One that they were in and didn't win does.
            foreach (var seat in note.Played)
            {
                streaks[seat] = note.Feats.TryGetValue(seat, out var did) && did.ContainsKey(Feats.RoundsWon.Id) ? streaks.GetValueOrDefault(seat) + 1 : 0;
                if (streaks[seat] > 1) all.Add(Feats.InARow, seat, streaks[seat]);
            }
        }
        return all;
    }

    /// <summary>Whoever came last hears theirs first.</summary>
    public static List<EveningTitle> Give(ParlorState s)
    {
        var evening = Evening(s.Notes);
        var people = s.Players.Where(p => s.Notes.Any(n => n.Played.Contains(p.SeatId))).ToList();
        var choices = people.ToDictionary(p => p.SeatId, _ => new List<(Feat Feat, int Value, double Ahead)>());
        foreach (var feat in Feats.All.Where(f => f.Title is not null))
        {
            var ranked = people.Select(p => p.SeatId).Where(x => evening.Counts.TryGetValue(x, out var did) && did.TryGetValue(feat.Id, out var n) && feat.Compare(n, feat.AtLeast) >= 0)
                .Select(x => (Seat: x, Value: evening.Counts[x][feat.Id])).GroupBy(x => x.Value).OrderByDescending(g => g.Key, Comparer<int>.Create(feat.Compare)).ToList();
            if (ranked.Count == 0) continue;
            // What half of the room did as well as anybody isn't anyone's talent.
            var best = ranked[0].ToList();
            if (best.Count > 1 && best.Count * 2 > people.Count) continue;
            // How far ahead of the next, from 0 to 1, so that feathers and milliseconds can be compared. Nobody next: all the way.
            var ahead = best.Count > 1 ? 0 : ranked.Count == 1 ? 1 : Math.Abs(ranked[0].Key - ranked[1].Key) / (double)Math.Max(ranked[0].Key, ranked[1].Key);
            foreach (var (seat, value) in best) choices[seat].Add((feat, value, ahead));
        }
        foreach (var seat in people.Select(p => p.SeatId)) choices[seat] = [.. choices[seat].OrderByDescending(x => x.Ahead)]; // equal ones stay in the order of the list

        // Who gets which. If somebody's only title is already taken, whoever has it moves on to another of theirs when they
        // can (and so on, one after the other). That way nobody who led anything goes without.
        var holder = new Dictionary<Feat, Guid>();
        bool Find(Guid seat, HashSet<Feat> tried)
        {
            foreach (var (feat, _, _) in choices[seat])
            {
                if (!tried.Add(feat)) continue;
                if (holder.TryGetValue(feat, out var other) && !Find(other, tried)) continue;
                holder[feat] = seat;
                return true;
            }
            return false;
        }
        foreach (var p in people.OrderByDescending(p => choices[p.SeatId].Select(x => x.Ahead).DefaultIfEmpty(-1).First())) Find(p.SeatId, []);

        var titles = holder.Select(x => (x.Value, Title: new EveningTitle(x.Value, people.First(p => p.SeatId == x.Value).Name, x.Key.Icon, x.Key.Title!, x.Key.Did(evening.Counts[x.Value][x.Key.Id]))))
            .ToDictionary(x => x.Value, x => x.Title);
        var left = new Queue<(string Icon, string Title, string Why)>(new SeededRandom(s.Seed + 32_452_843L).Pick(ForEverybody, ForEverybody.Length));
        foreach (var p in people.Where(p => !titles.ContainsKey(p.SeatId)))
        {
            var (icon, title, why) = left.Dequeue();
            titles[p.SeatId] = new(p.SeatId, p.Name, icon, title, why);
        }
        return people.OrderBy(p => p.Score).ThenByDescending(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => titles[p.SeatId]).ToList();
    }
}
