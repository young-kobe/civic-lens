using System.Collections.Immutable;
using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Publication.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CivicLens.Infrastructure.Publication;

/// <summary>
/// Writes one immutable source-coverage snapshot row for each official in a release.
/// Aggregates root-check attempts (<c>requested_url = root_url</c>) inside the publish transaction so child article captures never mask a failing discovery source and public readers stay isolated to <c>public_api.official_coverage</c>.
/// </summary>
internal static class ReleaseOfficialCoverage
{
    private const string ReadOfficialsSql = """
        SELECT o.official_id AS "OfficialId", coalesce(c.statements, 0) AS "PublishedStatements"
          FROM release_officials o
          LEFT JOIN release_official_record_counts c ON c.release_number = o.release_number AND c.official_id = o.official_id
         WHERE o.release_number = {0}
         ORDER BY o.official_id
        """;

    // An attempt has no link to its job. CollectionJobDefinition.IsRoot() owns the rule: a root check requests the root URL of its source.
    private const string ReadAttemptSummarySql = """
        SELECT a.source_id AS "SourceId",
               max(a.observed_at_utc_ticks) FILTER (WHERE a.outcome IN ('captured', 'notModified')) AS "LastSuccessTicks",
               coalesce(bool_or(a.observed_at_utc_ticks >= {2} AND a.outcome IN ('captured', 'notModified')), false) AS "RecentSuccess",
               coalesce((array_agg(a.outcome ORDER BY a.observed_at_utc_ticks DESC, a.attempt_id DESC))[1] NOT IN ('captured', 'notModified'), false) AS "LatestFailed"
          FROM unnest({0}::text[], {1}::text[]) AS s(source_id, root_url)
          JOIN collection_attempts a ON a.source_id = s.source_id AND a.requested_url = s.root_url
         GROUP BY a.source_id
        """;

    public static async Task FillAsync(CollectionAttemptDbContext db, int releaseNumber, DateTimeOffset publishedAtUtc,
        ImmutableDictionary<string, ImmutableArray<OfficialStatementSource>> statementSources, CancellationToken cancellationToken)
    {
        var officials = await db.Database.SqlQueryRaw<OfficialStatementCountRow>(ReadOfficialsSql, releaseNumber).ToArrayAsync(cancellationToken);
        if (officials.Length == 0) return;

        var sources = officials
            .SelectMany(item => statementSources.TryGetValue(item.OfficialId, out var list) ? list : [])
            .DistinctBy(item => item.SourceId, StringComparer.Ordinal)
            .ToArray();
        var windowStartTicks = publishedAtUtc.AddDays(-OfficialSourceCoveragePolicy.WindowDays).UtcTicks;
        var summaries = sources.Length == 0
            ? new Dictionary<string, SourceAttemptSummary>(StringComparer.Ordinal)
            : (await db.Database.SqlQueryRaw<SourceAttemptSummary>(ReadAttemptSummarySql,
                    sources.Select(item => item.SourceId).ToArray(),
                    sources.Select(item => item.RootUrl).ToArray(),
                    windowStartTicks).ToArrayAsync(cancellationToken))
                .ToDictionary(row => row.SourceId, StringComparer.Ordinal);

        foreach (var official in officials)
        {
            var configured = statementSources.TryGetValue(official.OfficialId, out var list) ? list : [];
            long? lastSuccessTicks = null;
            var recentSuccess = false;
            var latestFailed = false;
            foreach (var source in configured)
            {
                if (!summaries.TryGetValue(source.SourceId, out var summary)) continue;
                if (summary.LastSuccessTicks is { } ticks && (lastSuccessTicks is null || ticks > lastSuccessTicks))
                    lastSuccessTicks = ticks;
                if (summary.RecentSuccess) recentSuccess = true;
                if (summary.LatestFailed) latestFailed = true;
            }
            var status = OfficialSourceCoveragePolicy.Evaluate(configured.Length, recentSuccess, latestFailed);
            db.Add(new ReleaseOfficialCoverageRow
            {
                ReleaseNumber = releaseNumber,
                OfficialId = official.OfficialId,
                Status = status,
                SourceCount = configured.Length,
                LastCapturedOn = lastSuccessTicks is { } last ? DateOnly.FromDateTime(new DateTime(last, DateTimeKind.Utc)) : null,
                PublishedStatements = official.PublishedStatements
            });
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private sealed class OfficialStatementCountRow
    {
        public string OfficialId { get; set; } = string.Empty;
        public int PublishedStatements { get; set; }
    }

    private sealed class SourceAttemptSummary
    {
        public string SourceId { get; set; } = string.Empty;
        public long? LastSuccessTicks { get; set; }
        public bool RecentSuccess { get; set; }
        public bool LatestFailed { get; set; }
    }
}
