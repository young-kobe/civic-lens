using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CivicLens.Application.Relationships;

/// <summary>Turns text into the index terms of SQLite FTS5 <c>tokenize='porter'</c>: unicode61 tokens (letters, numbers and private-use characters, folded to
/// lower case without diacritics) that the Porter stemmer then reduces.</summary>
public static partial class LexicalTerms
{
    [GeneratedRegex("[a-z0-9]+")]
    private static partial Regex QueryWordPattern();

    public static IEnumerable<string> OfText(string text) => Tokens(text).Select(PorterStemmer.Stem);

    /// <summary>The terms of a query, one for each word, in order. A repeated word stays repeated, as it does in an FTS5 <c>OR</c> query.</summary>
    public static IReadOnlyList<string> OfQuery(string query) =>
        [.. QueryWordPattern().Matches(query.ToLowerInvariant()).Select(match => PorterStemmer.Stem(match.Value))];

    private static IEnumerable<string> Tokens(string text)
    {
        var token = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (IsTokenRune(rune, token.Length > 0))
            {
                token.Append(rune.ToString());
                continue;
            }
            if (token.Length == 0) continue;
            if (Fold(token.ToString()) is { Length: > 0 } folded) yield return folded;
            token.Clear();
        }
        if (token.Length > 0 && Fold(token.ToString()) is { Length: > 0 } last) yield return last;
    }

    private static bool IsTokenRune(Rune rune, bool insideToken) => Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            or UnicodeCategory.PrivateUse => true,
        UnicodeCategory.NonSpacingMark => insideToken,
        _ => false
    };

    private static string Fold(string token)
    {
        var lower = token.ToLowerInvariant();
        if (lower.All(char.IsAscii)) return lower;
        var decomposed = lower.Normalize(NormalizationForm.FormD);
        return string.Concat(decomposed.Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark));
    }
}
