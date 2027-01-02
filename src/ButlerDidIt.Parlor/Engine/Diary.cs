using ButlerDidIt.Game;
using ButlerDidIt.Game.Scenarios;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>A round that was played to the end, as the recap tells it (#167).</summary>
public sealed class RoundNote
{
    public int Round { get; set; }
    public string GameId { get; set; } = "";

    /// <summary>Who took the most points from it. Nobody, when nobody took any.</summary>
    public List<RoundSeat> Winners { get; set; } = [];

    public List<Moment> Moments { get; set; } = [];

    /// <summary>Who was dealt in, without the bots. Empty, like the times, for rounds from before these were kept (#194).</summary>
    public List<Guid> Played { get; set; } = [];

    /// <summary>From when it was dealt until its result was in.</summary>
    public DateTimeOffset? BeganAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>What everybody did in it (#196), for the titles at the end and for a group's records: see <see cref="Engine.Feats"/>.</summary>
    public Dictionary<Guid, Dictionary<string, int>> Feats { get; set; } = [];
}

/// <summary>
/// One line about a round: who won and how. Names, scores and words from the decks only. Nothing a guest wrote or drew is
/// ever in here; that's what a <see cref="Keepsake"/> is for.
/// </summary>
public sealed record Moment(string Icon, string Text);

/// <summary>Something a guest drew or wrote that's worth keeping: a favorite drawing, or an answer nobody else gave.</summary>
public sealed class Keepsake
{
    /// <summary>Counts up through the evening, so the host's switch says which one it's about.</summary>
    public int Id { get; set; }
    public int Round { get; set; }
    public string GameId { get; set; } = "";

    /// <summary>Whose it is.</summary>
    public string By { get; set; } = "";

    /// <summary>What it was about: the phrase, the question, the secret word.</summary>
    public string Title { get; set; } = "";

    public Drawing? Drawing { get; set; }
    public string? Text { get; set; }

    /// <summary>What came of it, when that's worth telling.</summary>
    public string? Foot { get; set; }

    /// <summary>
    /// On the recap. At a Family party they all start off it: children drew and wrote these, so each one waits for the
    /// host to say it may be shared. The host can take any of them off at an Adults party.
    /// </summary>
    public bool Shown { get; set; }
}

/// <summary>
/// Writes down each round as it ends (#167): the round itself is put away when the next one starts, and by the end of the
/// evening there'd be nothing left to tell.
/// </summary>
internal static class Diary
{
    /// <summary>Drawings are the largest thing in a party's state, which is saved after every tap. The oldest make room.</summary>
    public const int MaxKeepsakes = 24;

    /// <returns>What was written, or null for a round that was called off.</returns>
    public static RoundNote? Write(ParlorState s, IParlorRound round, DateTimeOffset now)
    {
        var (moments, keepsakes) = round switch
        {
            RelayRound r => About(r),
            FlockRound r => About(r),
            BlendRound r => About(r),
            SlipRound r => About(r),
            ButlerRound r => About(r),
            BlackjackRound { Night: not null } r => AboutNight(r),
            BlackjackRound r => ([.. First(r, r.Points, "🃏", who => $"{who} finished with the most chips.")], []),
            PokerRound { Night: not null } r => AboutNight(r),
            PokerRound r => ([.. First(r, r.Points, "🃏", who => $"{who} finished with the most chips.")], []),
            EightsRound r => ([.. First(r, r.Points, "🎱", who => $"{who} had the fewest points left: {r.Players.Min(p => p.Against)}.")], []),
            CheatRound r => About(r),
            RingRound r => About(r),
            WitRound r => About(r),
            HouseRound r => About(r),
            PinchRound r => About(r),
            BetweenRound r => About(r),
            _ => ([], []),
        };
        // Called off: there's nothing to tell.
        if (round is BlendRound { Outcome: BlendOutcome.CalledOff } or ButlerRound { Outcome: ButlerOutcome.CalledOff } or HouseRound { Outcome: HouseOutcome.CalledOff }) return null;

        var note = new RoundNote { Round = s.Round, GameId = s.GameId!, Winners = Winners(s, round), Moments = moments, Played = round.Seats.Where(x => !x.IsBot).Select(x => x.SeatId).ToList(), BeganAt = s.BeganAt, EndedAt = now };
        note.Feats = Did(s, round, note);
        s.Notes.Add(note);
        foreach (var k in keepsakes)
        {
            (k.Id, k.Round, k.GameId, k.Shown) = (++s.KeepsakesMade, s.Round, s.GameId!, s.Rating != ContentRating.Family);
            s.Keepsakes.Add(k);
        }
        s.Keepsakes.RemoveRange(0, Math.Max(0, s.Keepsakes.Count - MaxKeepsakes));
        return note;
    }

    /// <summary>
    /// Whoever's score went up the most since the round began: the same question for every game, whatever it counts in.
    /// </summary>
    private static List<RoundSeat> Winners(ParlorState s, IParlorRound round)
    {
        // Except for a tournament. Somebody who came second may have knocked out more people, but nobody would say they won it.
        if (round is PokerRound { Night: not null } night && Poker.Ranking(night).FirstOrDefault() is { } first && s.FindPlayer(first.SeatId) is { } champion) return [new(champion.SeatId, champion.Name)];
        var best = s.Players.Select(p => p.Score - p.ScoreBefore).DefaultIfEmpty().Max();
        return best == 0 ? [] : s.Players.Where(p => p.Score - p.ScoreBefore == best).Select(p => new RoundSeat(p.SeatId, p.Name)).ToList();
    }

    /// <summary>What people did, from what was counted along the way and what the round still knows. Not what bots did.</summary>
    private static Dictionary<Guid, Dictionary<string, int>> Did(ParlorState s, IParlorRound round, RoundNote note)
    {
        Feats.Read(round, s.Tally);
        foreach (var seat in note.Played)
            if (s.FindPlayer(seat) is { } p && p.Score > p.ScoreBefore) s.Tally.Add(Feats.Points, seat, p.Score - p.ScoreBefore);
        // Winning takes somebody to win against. Bots are for practice.
        if (note.Played.Count > 1)
            foreach (var winner in note.Winners) s.Tally.Add(Feats.RoundsWon, winner.SeatId);
        return s.Tally.Counts.Where(x => note.Played.Contains(x.Key)).ToDictionary(x => x.Key, x => x.Value);
    }

    private static (List<Moment>, List<Keepsake>) About(RelayRound r)
    {
        // What the phrase had become. The last page may be a drawing of it, so this isn't always the last page.
        static int LastGuess(RelayPad pad) => pad.Pages.FindLastIndex(p => p.Kind == PageKind.Guess);
        // A phrase that came all the way through. It's so rare that it's worth telling.
        var intact = r.Pads.Where(p => LastGuess(p) is >= 0 and var i && p.Pages[i] is { Hidden: false } last && LooseText.SameThing(last.Text!, p.Phrase))
            .Select(p => new Moment("🎯", $"“{p.Phrase}” came through the whole relay in one piece.")).ToList();
        var keepsakes = new List<Keepsake>();
        foreach (var pad in r.Pads)
        {
            if (pad.Favorite is not { } favorite || pad.Pages[favorite] is not { Hidden: false } page) continue;
            var ending = LastGuess(pad);
            keepsakes.Add(new Keepsake
            {
                By = NameOf(r, page.SeatId), Title = $"It started as “{pad.Phrase}”", Drawing = page.Drawing, Text = page.Text,
                Foot = ending < 0 || ending == favorite || pad.Pages[ending].Hidden ? null
                    : $"{(ending > favorite ? "It ended as" : "By then it was")} “{pad.Pages[ending].Text}”",
            });
        }
        return (intact, keepsakes);
    }

    private static (List<Moment>, List<Keepsake>) About(FlockRound r)
    {
        var moments = new List<Moment>();
        var most = r.Feathers.Values.DefaultIfEmpty().Max();
        if (most > 0)
        {
            var who = r.Seats.Where(x => r.Feathers.GetValueOrDefault(x.SeatId) == most).Select(x => x.Name).ToList();
            if (who.Count > 0) moments.Add(new("🪶", $"{Names(who)} flew with the flock {(most == 1 ? "once" : $"{most} times")} out of {r.Questions.Count}."));
        }
        if (r.Duck is { } duck && r.Seats.Any(x => x.SeatId == duck)) moments.Add(new("🦆", $"{NameOf(r, duck)} went home with the Odd Duck."));
        // The last few are plenty, and the later ones usually come from a room that has warmed up.
        return (moments, r.Odd.TakeLast(3).Select(o => new Keepsake { By = o.By, Title = o.Question, Text = o.Text, Foot = "Nobody else said that." }).ToList());
    }

    private static (List<Moment>, List<Keepsake>) About(BlendRound r)
    {
        // Someone who left while they were guessing is still in the round's seats.
        var who = NameOf(r, r.Impostor);
        var moment = r.Outcome switch
        {
            BlendOutcome.GotAway => $"{who} was the impostor, and got away with it.",
            BlendOutcome.NamedIt => $"{who} was the impostor, and was caught, but still named the word: “{r.Secret}”.",
            _ => $"{who} was the impostor, and was caught.",
        };
        var bluff = r.Clues.LastOrDefault(c => c.SeatId == r.Impostor && c is { Text: not null, Hidden: false });
        return ([new("🕵️", moment)], bluff is null ? [] : [new Keepsake { By = who, Title = $"The secret word was “{r.Secret}”, and {who} had no idea", Text = bluff.Text }]);
    }

    private static (List<Moment>, List<Keepsake>) About(SlipRound r)
    {
        var sides = r.Sides.OrderByDescending(x => x.Points).ToList();
        var (first, second) = (sides[0], sides[1]);
        if (first.Points == 0) return ([], []);
        var teams = r.Sides.Count == 2;
        var level = sides.Where(x => x.Points == first.Points).Select(x => x.Name).ToList();
        return ([new("🚨", (level.Count > 1, teams) switch
        {
            (true, true) => $"The {first.Name} and the {second.Name} tied at {first.Points}.",
            (true, _) => $"{Names(level)} tied at {first.Points}.",
            (_, true) => $"The {first.Name} beat the {second.Name}, {first.Points} to {second.Points}.",
            _ => $"{first.Name} came out on top with {first.Points}.",
        })], []);
    }

    private static (List<Moment>, List<Keepsake>) About(ButlerRound r)
    {
        var moment = (r.Outcome, r.Together) switch
        {
            (ButlerOutcome.AllFound, true) => "They found everything together, and never woke the butler.",
            (ButlerOutcome.AllFound, _) => $"The {r.Sides[r.Winner!.Value].Name} found all their doors.",
            (ButlerOutcome.Caught, true) => "The butler caught them!",
            (ButlerOutcome.Caught, _) => $"The {r.Sides[1 - r.Winner!.Value].Name} opened the butler's door!",
            _ => "They ran out of clues.",
        };
        var best = r.Clues.Where(c => c is { Hidden: false, Found: >= 2 } && c.Found >= c.Count).MaxBy(c => c.Found);
        return ([new("🛎️", moment)], best is null ? [] :
            [new Keepsake { By = r.Seats.FirstOrDefault(x => x.SeatId == r.Sides[best.Side].ClueGiver)?.Name ?? r.Sides[best.Side].Name, Title = $"One clue, {best.Found} doors", Text = best.Text }]);
    }

    private static (List<Moment>, List<Keepsake>) About(RingRound r)
    {
        var moments = new List<Moment>();
        var best = r.Seats.Select(x => r.Tips.GetValueOrDefault(x.SeatId)).DefaultIfEmpty().Max();
        if (best > 0) moments.Add(new("🔔", $"{Names(r.Seats.Where(x => r.Tips.GetValueOrDefault(x.SeatId) == best).Select(x => x.Name).ToList())} collected the most tips: {best}."));
        if (r.Quickest is { } quick && r.Seats.Any(x => x.SeatId == quick.SeatId))
            moments.Add(new("⚡", quick.Ms is { } ms
                ? $"{NameOf(r, quick.SeatId)} took {Feats.Seconds(ms)} to get “{quick.Question}”"
                : $"{NameOf(r, quick.SeatId)} needed only {quick.Heard} of the {quick.Words} words of “{quick.Question}”"));
        return (moments, []);
    }

    private static (List<Moment>, List<Keepsake>) About(WitRound r)
    {
        var moments = new List<Moment>();
        var most = r.Seats.Select(x => r.Laughs.GetValueOrDefault(x.SeatId)).DefaultIfEmpty().Max();
        if (most > 0) moments.Add(new("😂", $"{Names(r.Seats.Where(x => r.Laughs.GetValueOrDefault(x.SeatId) == most).Select(x => x.Name).ToList())} got the most laughs: {most}."));
        // Won against another answer, by everybody who could vote. One or two voters agreeing is no feat.
        var served = r.Courses.Where(c => c is { Uncontested: false, Votes.Count: > 0 }).Select(c => (Course: c, Best: c.Answers.MaxBy(a => a.Laughs)!)).ToList();
        foreach (var (course, best) in served.Where(x => x.Course.Votes.Count >= 3 && x.Best.Laughs == x.Course.Votes.Count && r.Seats.Any(p => p.SeatId == x.Best.SeatId)).Take(2))
            moments.Add(new("👏", $"{NameOf(r, best.SeatId)} had every vote with “{course.Prompt}”"));
        return (moments, served.Where(x => x.Best is { Hidden: false, Laughs: > 0 } && r.Seats.Any(p => p.SeatId == x.Best.SeatId)).OrderByDescending(x => x.Best.Laughs).Take(3).Select(x => new Keepsake
        {
            By = NameOf(r, x.Best.SeatId), Title = x.Course.Prompt, Text = x.Best.Text, Foot = x.Best.Laughs == 1 ? "1 laugh" : $"{x.Best.Laughs} laughs",
        }).ToList());
    }

    private static (List<Moment>, List<Keepsake>) About(HouseRound r)
    {
        var culprits = r.Culprits.Select(x => NameOf(r, x)).ToList();
        var did = $"{Names(culprits)} did it at {r.House}";
        List<Moment> moments =
        [
            new("🕯️", r.Outcome == HouseOutcome.Caught
                ? $"{did}, and {(culprits.Count == 1 ? "was" : "were both")} in the cellar by day {r.Night}."
                : $"{did}, and got away with {Names(r.Loot.Take(r.Night).ToList())}."),
        ];
        if (r.Saved.Count > 0)
            moments.Add(new("🛏️", $"{NameOf(r, r.Parts.First(p => p.Value == HousePart.Housekeeper).Key)} kept {Names(r.Saved.Distinct().Select(x => NameOf(r, x)).ToList())} out of the cellar."));
        return (moments, []);
    }

    private static (List<Moment>, List<Keepsake>) About(PinchRound r)
    {
        var moments = new List<Moment>();
        (int Most, string Who) Best(Dictionary<Guid, int> of)
        {
            var most = r.Seats.Select(x => of.GetValueOrDefault(x.SeatId)).DefaultIfEmpty().Max();
            return (most, Names(r.Seats.Where(x => of.GetValueOrDefault(x.SeatId) == most).Select(x => x.Name).ToList()));
        }
        if (Best(r.Fooled) is { Most: > 0 } liar) moments.Add(new("🧂", $"{liar.Who} fooled somebody {(liar.Most == 1 ? "once" : $"{liar.Most} times")}."));
        // (Once isn't a talent. It's one in four by chance.)
        if (Best(r.Found) is { Most: > 1 } judge) moments.Add(new("🔍", $"{judge.Who} found the truth {judge.Most} times."));
        return (moments, r.Fibs.Where(f => !f.Hidden && f.By.Any(x => r.Seats.Any(p => p.SeatId == x))).OrderByDescending(f => f.Fooled).Take(3).Select(f => new Keepsake
        {
            By = Names(f.By.Where(x => r.Seats.Any(p => p.SeatId == x)).Select(x => NameOf(r, x)).ToList()), Title = f.Question, Text = f.Text, Foot = $"Fooled {f.Fooled} of you",
        }).ToList());
    }

    private static (List<Moment>, List<Keepsake>) About(BetweenRound r)
    {
        var moments = new List<Moment>();
        var played = r.Turns.Take(r.Index + 1).Where(t => t.Markers.Count > 0).ToList();
        if (r.Together && r.Seats.Count == 2)
            moments.Add(new("🤝", $"{Names(r.Seats.Select(x => x.Name).ToList())} found {r.Marks.GetValueOrDefault(r.Seats[0].SeatId)} of {SomewhereBetween.Best(r)} marks together."));
        int RightOn(Guid seat) => played.Count(t => t.Markers.TryGetValue(seat, out var at) && SomewhereBetween.MarksFor(t.Point, at) == SomewhereBetween.MaxMarks);
        var most = r.Seats.Select(x => RightOn(x.SeatId)).DefaultIfEmpty().Max();
        if (most > 0) moments.Add(new("🎯", $"{Names(r.Seats.Where(x => RightOn(x.SeatId) == most).Select(x => x.Name).ToList())} put the marker right on it{(most == 1 ? "" : $", {most} times")}."));
        // Understood by everybody. With one or two looking for it, that's luck.
        var clear = played.Where(t => t.Markers.Count >= 3 && t.Markers.Values.All(at => SomewhereBetween.MarksFor(t.Point, at) >= 3) && r.Seats.Any(x => x.SeatId == t.SeatId)).ToList();
        foreach (var t in clear.Take(2)) moments.Add(new("💡", $"Everybody understood {NameOf(r, t.SeatId)}’s clue."));
        return (moments, played.Where(t => t is { Hidden: false, ForClue: > 1 } && r.Seats.Any(x => x.SeatId == t.SeatId)).OrderByDescending(t => t.Markers.Values.Average(at => SomewhereBetween.MarksFor(t.Point, at))).Take(3)
            .Select(t => new Keepsake { By = NameOf(r, t.SeatId), Title = t.Scale.ToString(), Text = t.Clue, Foot = $"{t.ForClue} of {SomewhereBetween.MaxMarks} marks" }).ToList());
    }

    /// <summary>Whoever came first at a card table. It can be a bot: it didn't get the points, but it did win.</summary>
    private static IEnumerable<Moment> First(ICardGame r, Dictionary<Guid, int> points, string icon, Func<string, string> tell)
    {
        var first = r.Seats.Where(x => points.GetValueOrDefault(x.SeatId) == 3).Select(x => x.Name).ToList();
        return first.Count == 0 ? [] : [new(icon, tell(Names(first)))];
    }

    /// <summary>A poker night: who won it, who came next, and who sent the most people home.</summary>
    private static (List<Moment>, List<Keepsake>) AboutNight(PokerRound r)
    {
        var moments = new List<Moment>();
        var table = Poker.Ranking(r).Select(x => x.SeatId).ToList();
        if (table.Count == 0) return ([], []);
        var next = table.Skip(1).Take(2).Select(x => NameOf(r, x)).ToList();
        moments.Add(new("🏆", $"{NameOf(r, table[0])} won the poker night{(r.Players.Count(p => p.Chips > 0) == 1 ? ", with every chip on the table" : ", with the most chips when it ended")}.{(next.Count == 0 ? "" : $" Next came {Names(next)}.")}"));
        return (moments, []);
    }

    /// <summary>A blackjack night: who took the most from it, and how long it went on.</summary>
    private static (List<Moment>, List<Keepsake>) AboutNight(BlackjackRound r)
    {
        var hands = r.Hand == 1 ? "1 hand" : $"{r.Hand} hands";
        var most = r.Points.Values.DefaultIfEmpty().Max();
        var who = r.Seats.Where(x => r.Points.GetValueOrDefault(x.SeatId) == most).Select(x => x.Name).ToList();
        return ([new("🎩", most == 0 || who.Count == 0 ? $"{hands} of Blackjack, and the house kept everything." : $"{Names(who)} did best in {hands} of Blackjack: {most} {(most == 1 ? "point" : "points")}.")], []);
    }

    private static (List<Moment>, List<Keepsake>) About(CheatRound r)
    {
        List<Moment> moments = [.. First(r, r.Points, "🤥", who => $"{who} had the fewest cards left: {r.Players.Min(p => p.Against)}.")];
        void Most(Dictionary<Guid, int> of, string icon, Func<string, int, string> tell)
        {
            // Of the people. Nobody minds what a bot was caught at.
            var people = r.Seats.Where(x => !x.IsBot).ToList();
            var most = people.Select(x => of.GetValueOrDefault(x.SeatId)).DefaultIfEmpty().Max();
            if (most > 0) moments.Add(new(icon, tell(Names(people.Where(x => of.GetValueOrDefault(x.SeatId) == most).Select(x => x.Name).ToList()), most)));
        }
        Most(r.Caught, "🚨", (who, n) => $"{who} got caught cheating {(n == 1 ? "once" : $"{n} times")}.");
        Most(r.Catches, "👀", (who, n) => $"{who} saw through {(n == 1 ? "a bluff" : $"{n} bluffs")}.");
        return (moments, []);
    }

    private static string NameOf(IParlorRound r, Guid seat) => r.Seats.FirstOrDefault(x => x.SeatId == seat)?.Name ?? "Someone";

    internal static string Names(IReadOnlyList<string> names) => names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
}
