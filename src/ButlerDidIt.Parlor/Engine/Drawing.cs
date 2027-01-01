using System.Text.Json.Serialization;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>
/// A drawing as the lines someone drew, not as a picture. Lines stay sharp on any screen, can be replayed in the
/// order they were drawn, and are a few KB, so they live in the game's own saved state: nothing to upload, and a
/// deleted party takes its drawings with it.
/// </summary>
public sealed record Drawing
{
    /// <summary>A drawing is a square: every coordinate is from 0 to this, whatever the phone's size.</summary>
    public const int Size = 1000;

    public const int Colors = 8;
    public const int Widths = 3;

    /// <summary>Far more than anyone draws in a round; it keeps one phone from filling the party's state.</summary>
    public const int MaxStrokes = 500;
    public const int MaxPoints = 3000;

    public IReadOnlyList<Stroke> Strokes { get; init; } = [];

    [JsonIgnore]
    public bool IsEmpty => Strokes.Count == 0;

    /// <summary>What's wrong with a drawing a phone sent, or null. The screens draw exactly what's in here, so it's checked, never trusted.</summary>
    public static string? Problem(Drawing d)
    {
        if (d.Strokes is null || d.Strokes.Any(s => s?.Points is null)) return "That drawing couldn't be read.";
        if (d.Strokes.Count > MaxStrokes || d.Strokes.Sum(s => s.Points.Count) > MaxPoints * 2) return "That drawing has too many lines. Undo a few.";
        return d.Strokes.All(s => s.Color is >= 0 and < Colors && s.Width is >= 0 and < Widths
            && s.Points.Count >= 2 && s.Points.Count % 2 == 0 && s.Points.All(p => p is >= 0 and <= Size))
            ? null
            : "That drawing couldn't be read.";
    }
}

/// <summary>One line, from finger down to finger up.</summary>
/// <param name="Color">Which of the screens' colors.</param>
/// <param name="Width">Thin, medium or thick.</param>
/// <param name="Points">x, y, x, y… A dot is a single point.</param>
public sealed record Stroke(int Color, int Width, IReadOnlyList<int> Points);
