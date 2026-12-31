using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Publication.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CivicLens.Infrastructure.Publication;

/// <summary>Owns the delete of the per-release rows of releases that left retention.</summary>
public sealed partial class PostgresPublicationStore
{
    // Children come before the tables that they reference. Tables that hold state across releases are not here: publication_releases,
    // publication_record_states, the withdrawal tables, published_* and brief_revisions.
    private static readonly string[] ReleaseRowTables =
    [
        "release_issue_party_counts", "release_issue_party_lineups", "release_issue_includes", "release_issue_excludes", "release_issues",
        "release_official_bill_counts", "release_official_record_counts", "release_official_terms", "release_official_coverage", "release_officials",
        "release_bill_fate_counts", "release_bill_counts", "release_policy_areas", "release_vote_bills",
        "release_bill_statuses", "release_bill_histories", "release_correction_histories"
    ];

    private static readonly string[] DeleteReleaseRowsSql = [.. ReleaseRowTables.Select(table => $"DELETE FROM {table} WHERE release_number = {{0}}")];

    // This SQL repeats the retention rule only to choose candidates. The recheck through IsRetained under the lock is the authority.
    private static readonly string UnretainedReleasesWithRowsSql = $$"""
        SELECT p.release_number AS "Value"
          FROM publication_releases p
         WHERE NOT p.is_active AND p.directory_name <> {0} AND NOT p.release_number = ANY({1}) AND p.release_number > {3}
           AND ({{string.Join(" OR ", ReleaseRowTables.Select(table => $"EXISTS (SELECT 1 FROM {table} t WHERE t.release_number = p.release_number)"))}})
         ORDER BY p.release_number
         LIMIT {2}
        """;

    private const int CandidatePageSize = 50;

    public async Task<RetiredReleaseRowsPruned> PruneRetiredReleaseRowsAsync(int limit, IReleaseDirectory releases, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentNullException.ThrowIfNull(releases);
        var candidates = await ReadCandidatesAsync(limit + 1, releases, cancellationToken);
        var examined = candidates.Take(limit).ToArray();
        var pruned = 0;
        long rowsDeleted = 0;
        foreach (var releaseNumber in examined)
        {
            var deleted = await DeleteRetiredReleaseRowsAsync(releaseNumber, releases, cancellationToken);
            if (deleted is null) continue;
            pruned++;
            rowsDeleted += deleted.Value;
        }
        return new(examined.Length, pruned, rowsDeleted, candidates.Count > limit);
    }

    // A release with files is skipped here too, so the oldest of them cannot starve a bounded run.
    private async Task<List<int>> ReadCandidatesAsync(int wanted, IReleaseDirectory releases, CancellationToken cancellationToken)
    {
        List<int> candidates = [];
        var after = 0;
        while (candidates.Count < wanted)
        {
            var page = await ReadUnretainedReleasesWithRowsAsync(after, releases, cancellationToken);
            foreach (var releaseNumber in page.Numbers)
            {
                if (candidates.Count < wanted && !await ReleaseFiles.ExistAsync(releases, page.Directories[releaseNumber], cancellationToken)) candidates.Add(releaseNumber);
            }
            if (page.Numbers.Length < CandidatePageSize) break;
            after = page.Numbers[^1];
        }
        return candidates;
    }

    private async Task<(int[] Numbers, Dictionary<int, string> Directories)> ReadUnretainedReleasesWithRowsAsync(int after, IReleaseDirectory releases,
        CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var plan = await PublicationReleaseRetention.ReadAsync(db, cancellationToken);
        var served = await releases.GetActiveAsync(cancellationToken) ?? string.Empty;
        var numbers = await db.Database.SqlQueryRaw<int>(UnretainedReleasesWithRowsSql, served, plan.KeptNumbers.ToArray(), CandidatePageSize, after)
            .ToArrayAsync(cancellationToken);
        var directories = await db.Set<PublicationReleaseRow>().AsNoTracking().Where(row => numbers.Contains(row.ReleaseNumber))
            .ToDictionaryAsync(row => row.ReleaseNumber, row => row.DirectoryName, cancellationToken);
        return (numbers, directories);
    }

    private async Task<long?> DeleteRetiredReleaseRowsAsync(int releaseNumber, IReleaseDirectory releases, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysInOrder, cancellationToken);
        var plan = await PublicationReleaseRetention.ReadAsync(db, cancellationToken);
        var current = await db.Set<PublicationReleaseRow>().AsNoTracking().SingleOrDefaultAsync(row => row.ReleaseNumber == releaseNumber, cancellationToken);
        if (current is null || IsRetained(plan, current, await releases.GetActiveAsync(cancellationToken))) return null;
        if (await ReleaseFiles.ExistAsync(releases, current.DirectoryName, cancellationToken)) return null;
        long deleted = 0;
        foreach (var sql in DeleteReleaseRowsSql)
            deleted += await db.Database.ExecuteSqlRawAsync(sql, [releaseNumber], cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return deleted;
    }
}
