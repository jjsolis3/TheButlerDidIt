using ButlerDidIt.Game;
using ButlerDidIt.Game.Engine;

namespace ButlerDidIt.Parlor.Engine;

/// <summary>A one-word clue about the words on a board, in Blend In and Mind the Butler: one word, and none that's on the board.</summary>
internal static class WordClue
{
    public const int MaxLength = 24;

    public static bool IsEmpty(string? text) => LooseText.Normalize(text ?? "").Length == 0;

    /// <summary>The clue as it goes on the TV, or what's wrong with it. What's wrong never depends on anything secret: trying words must not give something away.</summary>
    public static string Checked(string? text, IEnumerable<string> board)
    {
        if (IsEmpty(text)) throw new GameRuleException("Write a word first.");
        var clue = text!.Trim();
        if (clue.Any(char.IsWhiteSpace)) throw new GameRuleException("Just one word!");
        if (clue.Length > MaxLength) throw new GameRuleException($"Keep it under {MaxLength} characters.");
        if (board.Any(w => IsOn(w, clue))) throw new GameRuleException("That's on the board. Say something about it instead.");
        return clue;
    }

    /// <summary>"Ice cream" is on the board, and so are "ice" and "cream".</summary>
    private static bool IsOn(string word, string clue) =>
        LooseText.SameThing(word, clue) || word.Split(' ', '-').Any(part => part.Length > 2 && LooseText.SameThing(part, clue));
}
