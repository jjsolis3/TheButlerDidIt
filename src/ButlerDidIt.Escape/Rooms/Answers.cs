using ButlerDidIt.Game;

namespace ButlerDidIt.Escape.Rooms;

/// <summary>How a typed answer is compared with the accepted ones: forgiving about case, spacing, punctuation and a leading article.</summary>
public static class Answers
{
    public static string Normalize(string text) => LooseText.Normalize(text);

    public static bool Matches(EscapePuzzle puzzle, string attempt)
    {
        var given = Normalize(attempt);
        return given.Length > 0 && puzzle.Answers.Any(a => Normalize(a) == given);
    }
}
