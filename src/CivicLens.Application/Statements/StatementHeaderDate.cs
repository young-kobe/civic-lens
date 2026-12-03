using CivicLens.Core.Documents;

namespace CivicLens.Application.Statements;

/// <summary>
/// Deterministic publication-date checks for backfilled official press releases (D-25).
/// Accepts only a matching YYYY/MM/DD URL path segment or a standalone dateline line in the page header zone,
/// so historical dates mentioned inside body prose still fall back to the 7-day capture window.
/// </summary>
public static class StatementHeaderDate
{
    public const int MaximumHeaderOffset = 600;
    public const int MaximumDatelineLength = 80;
    private const int MaximumPrefixLength = 32;
    private const int MaximumPrefixWords = 3;
    private static readonly DateOnly EarliestAcceptedDate = new(2000, 1, 1);

    public static bool IsVerified(DateOnly statementDate, SourceSpan? evidence, DocumentExtraction extraction)
    {
        ArgumentNullException.ThrowIfNull(extraction);
        if (statementDate < EarliestAcceptedDate) return false;
        return MatchesUrlDate(statementDate, extraction.SourceAttempt.FinalUrl) || MatchesHeaderDateline(evidence, extraction);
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

    public static bool MatchesHeaderDateline(SourceSpan? evidence, DocumentExtraction extraction)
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
        var line = text.AsSpan(lineStart, lineEnd - lineStart).Trim();
        if (line.IsEmpty || line.Length > MaximumDatelineLength) return false;

        var prefix = text.AsSpan(lineStart, span.Start - lineStart).Trim();
        var suffix = text.AsSpan(span.Start + span.Length, lineEnd - (span.Start + span.Length)).Trim();
        return IsDatelinePrefix(prefix) && IsDatelineSuffix(suffix);
    }

    private static bool IsDatelinePrefix(ReadOnlySpan<char> prefix)
    {
        if (prefix.IsEmpty) return true;
        if (prefix.Length > MaximumPrefixLength) return false;
        var words = 0;
        var inWord = false;
        foreach (var ch in prefix)
        {
            if (!(char.IsLetter(ch) || ch is ' ' or ',' or '.' or '-' or ':' or '\t')) return false;
            if (char.IsLetter(ch))
            {
                if (!inWord) { words++; inWord = true; }
            }
            else inWord = false;
        }
        return words <= MaximumPrefixWords;
    }

    private static bool IsDatelineSuffix(ReadOnlySpan<char> suffix) =>
        suffix.IsEmpty || suffix[0] == '|';
}
