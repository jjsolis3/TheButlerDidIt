using ButlerDidIt.Game.Scenarios;
using ButlerDidIt.Parlor.Decks;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>What the butler says something about.</summary>
public enum HostCueKind
{
    /// <summary>A round is beginning.</summary>
    Opening,

    /// <summary>A round is over, and its scores are up.</summary>
    Result,

    /// <summary>The evening is over.</summary>
    Farewell,
}

/// <summary>The evening's AI host (#168): "the butler". Off without an AI, and whenever the party's host likes.</summary>
public sealed class AiHost
{
    public bool On { get; set; }

    /// <summary>Its lines are recorded in a voice of its own. Otherwise the TV's browser reads them.</summary>
    public bool Voice { get; set; }
}

/// <summary>A moment for the butler to say something about, and what it said.</summary>
public sealed class HostCue
{
    public int Id { get; set; }
    public HostCueKind Kind { get; set; }
    public int Round { get; set; }
    public DateTimeOffset At { get; set; }

    /// <summary>
    /// Everything the AI is told about it, written here so that it's the engine that decides. Names, scores and what the
    /// cards say: never a secret of the round, and never anything a guest wrote or drew, which could be private, or could
    /// be an order to the AI.
    /// </summary>
    public List<string> Facts { get; set; } = [];

    public string? Text { get; set; }
    public string? AudioUrl { get; set; }

    /// <summary>Passed over: something newer came up, the AI failed, or the line came too late or wasn't fit to say.</summary>
    public bool Skipped { get; set; }
}

/// <summary>
/// When the butler speaks and what it may know (#168). The engine never calls the AI: it only notes the moments, and takes
/// the lines when they come. A game never waits for one.
/// </summary>
public static class EveningHost
{
    /// <summary>A couple of sentences. It's read out loud, and everyone wants to get on with it.</summary>
    public const int MaxLine = 240;

    /// <summary>After this long an opening has missed its moment: everyone is playing by then.</summary>
    public static readonly TimeSpan TooLate = TimeSpan.FromSeconds(30);

    /// <summary>The last few are kept, so it doesn't say the same thing again.</summary>
    internal const int MaxCues = 6;

    public static readonly VoiceProfile Voice = new() { Accent = "en-GB", Pitch = 0.85, Rate = 0.95, Style = "a butler: dry, courteous, quietly amused" };

    // ------------------------------------------------------------------ the moments

    /// <summary>
    /// The host has picked a game. When it's explained first (#191), the butler introduces it while everybody reads, and
    /// doesn't again once it's dealt.
    /// </summary>
    internal static void Opens(ParlorState s, DateTimeOffset now)
    {
        if (s.Rules is { } rules)
        {
            var next = ParlorGames.Find(rules.GameId)!;
            Note(s, HostCueKind.Opening, now,
            [
                $"Round {s.Round + 1} of the evening is about to begin. The game is {next.Title}.",
                $"It's the first time tonight, and everyone is reading how it goes: {(next == ParlorGames.RingForService ? RingForService.HowItGoes(rules.Bells) : next.Summary)}",
                $"Playing: {Names(ParlorEngine.Reading(s).Select(p => p.Name))}.",
                .. InFront(s),
            ], s.Round + 1);
            return;
        }
        var game = ParlorGames.Find(s.GameId!)!;
        Note(s, HostCueKind.Opening, now,
        [
            $"Round {s.Round} of the evening is beginning. The game is {game.Title}.",
            s.Notes.Any(n => n.GameId == game.Id) ? "They've played it before tonight." : $"It's the first time tonight. How it goes: {(s.Ring is { } ring ? RingForService.HowItGoes(ring.Style) : game.Summary)}",
            // In the order they joined. The round's own order can be a secret: in Doodle Relay it says whose drawing you're guessing.
            $"Playing: {Names(s.Players.Where(p => s.Current!.Seats.Any(x => x.SeatId == p.SeatId)).Select(p => p.Name))}.",
            .. s.Current!.Seats.Where(x => x.IsBot).Select(x => x.Name).ToList() is { Count: > 0 } bots ? [$"The app plays for the empty chairs: {Names(bots)}."] : Array.Empty<string>(),
            // A scene to set, out of our own deck. Who did it isn't known to anybody yet, and the butler isn't told either.
            .. s.House is { } house ? [$"It's set at {house.House}. Nobody can leave, because: {house.Why}"] : Array.Empty<string>(),
            .. InFront(s),
        ]);
    }

    /// <summary>After the round is written down (<see cref="Diary"/>): what the recap will tell is what the butler is told.</summary>
    internal static void TellsTheResult(ParlorState s, RoundNote note, DateTimeOffset now)
    {
        var facts = new List<string> { $"Round {note.Round} is over. The game was {ParlorGames.Find(note.GameId)!.Title}." };
        facts.Add(note.Winners.Count == 0 ? "Nobody scored in it." : $"Most points in this round: {Names(note.Winners.Select(w => w.Name))}.");
        if (note.Winners is [var winner] && InARow(s, winner.SeatId) is > 1 and var wins) facts.Add($"{winner.Name} has now won {wins} rounds in a row.");
        facts.AddRange(note.Moments.Select(m => m.Text));

        var (before, after) = (Leaders(s, p => p.ScoreBefore), Leaders(s, p => p.Score));
        if (before.Count > 0 && !after.Select(p => p.SeatId).ToHashSet().SetEquals(before.Select(p => p.SeatId)))
            facts.Add($"Before this round {Names(before.Select(p => p.Name))} {(before.Count == 1 ? "was" : "were")} in front.");
        facts.AddRange(InFront(s));
        Note(s, HostCueKind.Result, now, facts);
    }

    internal static void SaysGoodbye(ParlorState s, DateTimeOffset now)
    {
        if (s.Notes.Count == 0) return; // nothing was played, so there's nothing to say
        var ranked = s.Players.OrderByDescending(p => p.Score).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var facts = new List<string>
        {
            $"The evening is over, after {Count(s.Notes.Count, "round")}. They played {Names(s.Notes.Select(n => ParlorGames.Find(n.GameId)!.Title).Distinct())}.",
        };
        if (Leaders(s, p => p.Score) is { Count: > 0 } winners) facts.Add($"{Names(winners.Select(p => p.Name))} won the evening with {Count(winners[0].Score, "point")}.");
        // Only who came close. Whoever came last knows it already, and hasn't come to be told by a machine.
        var close = ranked.Where(p => p.Score > 0 && p.Score < ranked[0].Score).Take(2).ToList();
        if (close.Count > 0) facts.Add($"Close behind: {Names(close.Select(p => $"{p.Name} ({p.Score})"))}.");
        facts.Add($"Everyone who played: {Names(s.Players.Select(p => p.Name))}.");
        // One or two to play with. They're all on the TV, so there's no need to read them out.
        if (s.Titles.Count > 0) facts.Add($"Titles that are on the TV: {string.Join("; ", s.Titles.Select(t => $"{t.Name}, “{t.Title}” ({t.Why})"))}.");
        Note(s, HostCueKind.Farewell, now, facts);
    }

    private static void Note(ParlorState s, HostCueKind kind, DateTimeOffset now, List<string> facts, int? round = null)
    {
        if (!s.AiHost.On) return;
        s.Cues.Add(new HostCue { Id = ++s.CuesMade, Kind = kind, Round = round ?? s.Round, At = now, Facts = facts });
        s.Cues.RemoveRange(0, Math.Max(0, s.Cues.Count - MaxCues));
    }

    private static List<ParlorPlayer> Leaders(ParlorState s, Func<ParlorPlayer, int> score)
    {
        var best = s.Players.Select(score).DefaultIfEmpty().Max();
        return best <= 0 ? [] : s.Players.Where(p => score(p) == best).ToList();
    }

    private static IEnumerable<string> InFront(ParlorState s) =>
        Leaders(s, p => p.Score) is { Count: > 0 } first ? [$"In front for the evening: {Names(first.Select(p => p.Name))} with {Count(first[0].Score, "point")}."] : [];

    private static int InARow(ParlorState s, Guid seat) => s.Notes.AsEnumerable().Reverse().TakeWhile(n => n.Winners is [var w] && w.SeatId == seat).Count();

    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    private static string Names(IEnumerable<string> names) => Diary.Names(names.ToList());

    // ------------------------------------------------------------------ the lines

    /// <summary>
    /// What it's about is still what's on the TV. A line that comes later than that is never heard: an opening once the
    /// round is over, a result once the next game has begun, or anything at all while somebody is describing in Slip-Up or
    /// the TV is reading questions and answers.
    /// </summary>
    public static bool Fits(ParlorState s, HostCue cue) => s.Rules is not null ? s.AiHost.On && cue.Kind == HostCueKind.Opening && cue.Round == s.Round + 1 : s.AiHost.On && cue.Round == s.Round && cue.Kind switch
    {
        HostCueKind.Opening => s.Phase == ParlorPhase.Playing && s.Current is { IsOver: false } && s.Slip is null or { Turn: 0, Stage: SlipStage.Ready }
            && s.Ring is null or { Stage: RingStage.Ready } && s.Wit is null or { Stage: WitStage.Writing }
            && s.House is null or { Stage: HouseStage.Briefing } or { Stage: HouseStage.Night, Night: 1 } && s.Pinch is null or { Stage: PinchStage.Writing, Index: 0 }
            && s.Between is null or { Stage: BetweenStage.Writing },
        HostCueKind.Result => s.BetweenRounds,
        _ => s.Phase == ParlorPhase.Finished,
    };

    /// <summary>The moment that's waiting for its line, if this is still one.</summary>
    internal static HostCue? Waiting(ParlorState s, int id) => s.Cues.Find(c => c.Id == id && c is { Text: null, Skipped: false });

    internal static void Say(ParlorState s, SayLine c)
    {
        var cue = Waiting(s, c.CueId)!;
        var line = Tidy(c.Text);
        // A result can come late, as long as the scores are still up. An opening can't.
        var late = cue.Kind == HostCueKind.Opening && c.Now - cue.At > TooLate;
        if (late || !Fits(s, cue) || !Suits(line, s.Rating)) cue.Skipped = true;
        else (cue.Text, cue.AudioUrl) = (line, c.AudioUrl);
    }

    /// <summary>
    /// The line as it's shown and read: on one line, without the quotation marks or asterisks models like to add, and cut
    /// after the last whole sentence that fits.
    /// </summary>
    public static string Tidy(string text)
    {
        var t = string.Join(' ', text.Replace("*", "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim('"', '“', '”', ' ');
        if (t.Length <= MaxLine) return t;
        t = t[..MaxLine];
        var end = t.LastIndexOfAny(['.', '!', '?']);
        if (end > 0) return t[..(end + 1)];
        var space = t.LastIndexOf(' ');
        return t[..(space > 0 ? space : MaxLine - 1)] + "…";
    }

    /// <summary>Fit to say at this party. The AI is asked to keep a Family party clean; this is the same check its cards get, in case it didn't.</summary>
    public static bool Suits(string line, ContentRating rating) => line.Length > 0 && (rating != ContentRating.Family || !DeckChecks.ForFamilies([line]).Any());
}
