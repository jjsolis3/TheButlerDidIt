namespace ButlerDidIt.Escape.Rooms;

/// <summary>A handout's envelope in one game (#153): its number, and the puzzle it goes with.</summary>
public sealed record Envelope(int Number, EscapePuzzle Puzzle);

/// <summary>
/// The handouts of one game (#153). Envelopes are numbered in the order the game plays them, stage by stage and each
/// stage's puzzles in its order, counting only the puzzles this game keeps: so they're worked out from the room as
/// built and cut for the game (<see cref="Engine.EscapeEngine.RoomFor"/>), and the printed kit and the screens agree.
/// </summary>
public static class Handouts
{
    public static IReadOnlyList<Envelope> Envelopes(EscapeRoom room) =>
        room.Stages.SelectMany(s => s.Puzzles).Select(room.FindPuzzle).OfType<EscapePuzzle>().Where(p => p.Handout is not null)
            .Select((p, i) => new Envelope(i + 1, p)).ToList();

    /// <summary>The envelope a puzzle's handout is in, or null when it has none in this game.</summary>
    public static int? EnvelopeOf(EscapeRoom room, string puzzleId) => Envelopes(room).FirstOrDefault(e => e.Puzzle.Id == puzzleId)?.Number;

    /// <summary>The longest a handout's title may be: it's written on an envelope.</summary>
    public const int MaxTitle = 60;

    /// <summary>The longest a handout's text may be: it fits on one printed page.</summary>
    public const int MaxText = 2000;
}
