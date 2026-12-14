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
            if (IsTokenRune(rune))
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

    private static bool IsTokenRune(Rune rune) => IsRemovedDiacritic(rune) || Rune.GetUnicodeCategory(rune) switch
    {
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter
            or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            or UnicodeCategory.PrivateUse => true,
        _ => false
    };

    /// <summary>The combining marks that unicode61 removes with <c>remove_diacritics=1</c>. Any other combining mark ends a token.</summary>
    private static bool IsRemovedDiacritic(Rune rune) => rune.Value is
        (>= 0x300 and <= 0x304) or (>= 0x306 and <= 0x30C) or 0x30F or 0x311 or 0x31B or (>= 0x323 and <= 0x328) or 0x32D or 0x32E or 0x330 or 0x331;

    /// <summary>Lower-cases the token and removes diacritics as unicode61 does: a combining mark is dropped, and a letter that is an ASCII base plus one
    /// such mark becomes the base. A letter with two marks, such as the Vietnamese "ộ", keeps both.</summary>
    private static string Fold(string token)
    {
        var lower = token.ToLowerInvariant();
        if (lower.All(char.IsAscii)) return lower;
        var folded = new StringBuilder();
        foreach (var rune in lower.EnumerateRunes())
        {
            if (IsRemovedDiacritic(rune)) continue;
            var decomposed = rune.ToString().Normalize(NormalizationForm.FormD);
            var isBaseWithMark = decomposed.Length == 2 && char.IsAscii(decomposed[0]) && IsRemovedDiacritic(new Rune(decomposed[1]));
            folded.Append(isBaseWithMark ? decomposed[0] : rune.ToString());
        }
        return folded.ToString();
    }
}
