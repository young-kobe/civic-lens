using System.Globalization;
using System.Text.RegularExpressions;
using CivicLens.Core.Documents;

namespace CivicLens.Application.Statements;

/// <summary>
/// Deterministic publication-date checks for backfilled official press releases (D-25).
/// Accepts only a matching YYYY/MM/DD URL path segment or a standalone dateline line in the page header zone,
/// so historical dates mentioned inside body prose still fall back to the 7-day capture window.
/// </summary>
public static partial class StatementHeaderDate
{
    public const int MaximumHeaderOffset = 600;
    public const int MaximumDatelineLength = 80;
    private const int MaximumLocationWords = 3;
    private static readonly DateOnly EarliestAcceptedDate = new(2000, 1, 1);

    private static readonly string[] DateFormats =
    [
        "MMMM d, yyyy", "MMMM d yyyy", "MMM d, yyyy", "MMM d yyyy", "MMM. d, yyyy", "MMM. d yyyy",
        "yyyy-MM-dd", "M/d/yyyy", "M-d-yyyy", "M.d.yyyy"
    ];

    public static bool IsVerified(DateOnly statementDate, SourceSpan? evidence, DocumentExtraction extraction)
    {
        ArgumentNullException.ThrowIfNull(extraction);
        if (statementDate < EarliestAcceptedDate) return false;
        return MatchesUrlDate(statementDate, extraction.SourceAttempt.FinalUrl) || MatchesHeaderDateline(statementDate, evidence, extraction);
    }

    public static bool MatchesUrlDate(DateOnly statementDate, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 2 < segments.Length; i++)
        {
            if (segments[i].Length == 4 &&
                int.TryParse(segments[i], out var year) &&
                int.TryParse(segments[i + 1], out var month) &&
                int.TryParse(segments[i + 2], out var day) &&
                year == statementDate.Year && month == statementDate.Month && day == statementDate.Day)
            {
                return true;
            }
        }
        return false;
    }

    public static bool MatchesHeaderDateline(DateOnly statementDate, SourceSpan? evidence, DocumentExtraction extraction)
    {
        if (evidence is not { } span || span.ExtractionId != extraction.ExtractionId) return false;
        var text = extraction.Text;
        if (span.Start < 0 || span.Length <= 0 || span.Start > MaximumHeaderOffset || span.Start + span.Length > text.Length)
            return false;

        var cited = text.AsSpan(span.Start, span.Length);
        if (cited.IndexOfAny('\r', '\n') >= 0) return false;

        var lineStart = text.LastIndexOf('\n', Math.Max(0, span.Start - 1));
        lineStart = lineStart < 0 ? 0 : lineStart + 1;
        var lineEnd = text.IndexOf('\n', span.Start + span.Length);
        lineEnd = lineEnd < 0 ? text.Length : lineEnd;
        var rawLine = text.AsSpan(lineStart, lineEnd - lineStart);
        var leadingTrim = rawLine.Length - rawLine.TrimStart().Length;
        var trimmed = rawLine.Trim();
        if (trimmed.IsEmpty || trimmed.Length > MaximumDatelineLength) return false;

        var trimmedStart = lineStart + leadingTrim;
        var lineString = trimmed.ToString();
        foreach (Match match in DateTokenPattern().Matches(lineString))
        {
            if (!TryParseDate(match.Value, out var parsed) || parsed != statementDate) continue;
            var matchStart = trimmedStart + match.Index;
            var matchEnd = matchStart + match.Length;
            if (matchStart < span.Start || matchEnd > span.Start + span.Length) continue;

            var prefix = trimmed[..match.Index].Trim();
            var suffix = trimmed[(match.Index + match.Length)..].Trim();
            if (IsDatelinePrefix(prefix) && IsDatelineSuffix(suffix)) return true;
        }
        return false;
    }

    private static bool TryParseDate(string value, out DateOnly parsed)
    {
        var normalized = WhitespacePattern().Replace(value.Trim(), " ");
        return DateOnly.TryParseExact(normalized, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed);
    }

    private static bool IsDatelinePrefix(ReadOnlySpan<char> prefix)
    {
        if (prefix.IsEmpty) return true;
        var text = prefix.ToString();
        text = LabelPrefixPattern().Replace(text, "", 1).Trim();
        if (text.Length == 0) return true;
        text = WeekdayPrefixPattern().Replace(text, "", 1).Trim();
        if (text.Length == 0) return true;
        return IsLocationDateline(text);
    }

    /// <summary>Accepts short capitalized city/state datelines ending with a comma or dash, such as "Washington," or "Washington, D.C.,".
    /// Rejects prose clauses such as "The program began on" or "Passed on".</summary>
    private static bool IsLocationDateline(string text)
    {
        if (text.Length > 32) return false;
        if (text[^1] is not (',' or '-')) return false;
        var body = text[..^1].TrimEnd();
        if (body.Length == 0) return false;
        var words = body.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Length > MaximumLocationWords) return false;
        foreach (var word in words)
        {
            var letters = word.Trim(',', '.');
            if (letters.Length == 0 || !char.IsUpper(letters[0])) return false;
            foreach (var ch in letters)
            {
                if (!char.IsLetter(ch) && ch != '.') return false;
            }
        }
        return true;
    }

    private static bool IsDatelineSuffix(ReadOnlySpan<char> suffix) =>
        suffix.IsEmpty || suffix[0] == '|';

    [GeneratedRegex(@"(?:(?:Jan(?:uary)?|Feb(?:ruary)?|Mar(?:ch)?|Apr(?:il)?|May|Jun(?:e)?|Jul(?:y)?|Aug(?:ust)?|Sep(?:t(?:ember)?)?|Oct(?:ober)?|Nov(?:ember)?|Dec(?:ember)?)\.?\s+\d{1,2}\s*,?\s*\d{4})|(?:\d{4}-\d{2}-\d{2})|(?:\d{1,2}[./-]\d{1,2}[./-]\d{4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateTokenPattern();

    [GeneratedRegex(@"^(?:For\s+Immediate\s+Release|Press\s+Release|News\s+Release|Release|Published|Posted|Date|Updated|Released)\s*[:|\-]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LabelPrefixPattern();

    [GeneratedRegex(@"^(?:Mon(?:day)?|Tue(?:sday)?|Wed(?:nesday)?|Thu(?:rsday)?|Fri(?:day)?|Sat(?:urday)?|Sun(?:day)?)\.?\s*,?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeekdayPrefixPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespacePattern();
}
