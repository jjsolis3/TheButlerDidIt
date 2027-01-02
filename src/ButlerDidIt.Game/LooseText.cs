using System.Text;

namespace ButlerDidIt.Game;

/// <summary>Comparing what people type, forgivingly: for a puzzle's answers, and for who said the same thing in a parlor game.</summary>
public static class LooseText
{
    private static readonly string[] Articles = ["a ", "an ", "the "];

    /// <summary>Only the letters and digits, in lower case, without accents (phone keyboards often skip them) or a leading "a", "an" or "the".</summary>
    public static string Normalize(string text)
    {
        var s = text.Trim().ToLowerInvariant();
        foreach (var article in Articles)
        {
            if (s.StartsWith(article, StringComparison.Ordinal)) { s = s[article.Length..]; break; }
        }
        var kept = new StringBuilder(s.Length);
        // FormD splits "é" into "e" and a separate accent mark. The mark isn't a letter, so the filter drops it.
        foreach (var ch in s.Normalize(NormalizationForm.FormD)) if (char.IsLetterOrDigit(ch)) kept.Append(ch);
        return kept.ToString();
    }

    /// <summary>The same thing said twice: equal once normalized, or one the other's plural ("a dog" and "Dogs!", "cherry" and "cherries").</summary>
    public static bool SameThing(string one, string other)
    {
        var (a, b) = (Normalize(one), Normalize(other));
        return a == b || IsPlural(a, b) || IsPlural(b, a);
    }

    private static bool IsPlural(string one, string many) =>
        one.Length >= 2 && char.IsLetter(one[^1]) && (many == one + "s" || many == one + "es" || (one[^1] == 'y' && many == one[..^1] + "ies"));
}
