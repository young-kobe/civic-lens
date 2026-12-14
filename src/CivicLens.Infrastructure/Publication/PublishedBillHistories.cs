using System.Data;
using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Collection.BillStream;
using CivicLens.Infrastructure.Publication.Persistence;
using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace CivicLens.Infrastructure.Publication;

internal static class PublishedBillHistories
{
    public static async Task EnsureAsync(CollectionAttemptDbContext db, BillHistoryCapture capture, CancellationToken cancellationToken)
    {
        // The snapshot keeps the capture fixed while the body is copied, without holding review locks.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var existing = await db.Set<PublishedBillHistoryRow>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.DetailJobId == capture.DetailJobId &&
                row.ProjectionVersion == capture.ProjectionVersion, cancellationToken);
        if (existing is not null)
        {
            RequireMatchingMetadata(existing, capture);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        if (await BillHistoryCaptures.ReadCompleteAsync(db, capture.DetailJobId, cancellationToken) != capture)
            throw new PublicationConflictException("The selected bill history is no longer complete or has different capture metadata.");
        var (publicLaw, furthestStage) = await ReadHistoryRulesAsync(db, capture.DetailJobId, cancellationToken);
        // INSERT SELECT streams the body inside Postgres; no action object graph is loaded by the publisher.
        var copied = await db.Database.ExecuteSqlRawAsync("""
            WITH inserted AS (
                INSERT INTO published_bill_histories
                    (detail_job_id, projection_version, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count, public_law, furthest_stage)
                VALUES ({0}, {1}, {2}, {3}, {4}, {5}, {6}, {7}, {8}, {9})
                ON CONFLICT DO NOTHING RETURNING detail_job_id, projection_version)
            INSERT INTO published_bill_history_actions
                (detail_job_id, projection_version, position, action_date, action_time, text, type, action_code, source_system_code, source_system_name)
            SELECT a.detail_job_id, i.projection_version, a.position, a.action_date, a.action_time, a.text, a.type, a.action_code, a.source_system_code, a.source_system_name
              FROM bill_actions a JOIN inserted i ON i.detail_job_id = a.detail_job_id
            """, [capture.DetailJobId, capture.ProjectionVersion, capture.SourceId, capture.Congress, capture.BillType, capture.BillNumber,
                capture.ObservedAtUtc.UtcTicks, capture.ActionCount, new NpgsqlParameter("public_law", NpgsqlDbType.Text) { Value = (object?)publicLaw ?? DBNull.Value }, furthestStage.ToString()], cancellationToken);
        if (copied != capture.ActionCount)
            throw new InvalidDataException("The copied history body does not match its verified import count.");
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Reads up to <paramref name="limit"/> histories with no furthest stage that follow <paramref name="after"/> in key order, with their copied actions.</summary>
    public static async Task<IReadOnlyList<BillHistoryStageGap>> ReadStageGapsAsync(CollectionAttemptDbContext db, BillHistoryStageGap? after, int limit,
        CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQueryRaw<StageGapRow>("""
            SELECT h.detail_job_id AS "DetailJobId", h.projection_version AS "ProjectionVersion", a.text AS "Text", a.type AS "Type"
            FROM (SELECT detail_job_id, projection_version FROM published_bill_histories
                  WHERE furthest_stage IS NULL AND (detail_job_id, projection_version) > ({0}, {1})
                  ORDER BY detail_job_id, projection_version LIMIT {2}) h
            LEFT JOIN published_bill_history_actions a ON a.detail_job_id = h.detail_job_id AND a.projection_version = h.projection_version
            ORDER BY h.detail_job_id, h.projection_version
            """, after?.DetailJobId ?? "", after?.ProjectionVersion ?? 0, limit).ToArrayAsync(cancellationToken);
        return [.. rows.GroupBy(row => (row.DetailJobId, row.ProjectionVersion)).Select(group => new BillHistoryStageGap(group.Key.DetailJobId, group.Key.ProjectionVersion,
            [.. group.Where(row => row.Text is not null).Select(row => new BillHistoryAction(row.Text!, row.Type))]))];
    }

    /// <summary>Writes the furthest stage of histories that hold none. A history that holds a stage stays as it is. Returns the number of rows that this call wrote.</summary>
    public static Task<int> FillStagesAsync(CollectionAttemptDbContext db, IReadOnlyCollection<BillHistoryStageGap> gaps, CancellationToken cancellationToken) =>
        gaps.Count == 0 ? Task.FromResult(0) : db.Database.ExecuteSqlRawAsync("""
            UPDATE published_bill_histories h SET furthest_stage = k.stage
            FROM unnest({0}::text[], {1}::int[], {2}::text[]) AS k(detail_job_id, projection_version, stage)
            WHERE h.detail_job_id = k.detail_job_id AND h.projection_version = k.projection_version AND h.furthest_stage IS NULL
            """, [gaps.Select(gap => gap.DetailJobId).ToArray(), gaps.Select(gap => gap.ProjectionVersion).ToArray(),
                gaps.Select(gap => gap.Stage.ToString()).ToArray()], cancellationToken);

    private sealed class StageGapRow
    {
        public string DetailJobId { get; set; } = "";
        public int ProjectionVersion { get; set; }
        public string? Text { get; set; }
        public string? Type { get; set; }
    }

    public static void RequireMatchingMetadata(PublishedBillHistoryRow row, BillHistoryCapture capture)
    {
        if (row.DetailJobId != capture.DetailJobId || row.ProjectionVersion != capture.ProjectionVersion ||
            row.SourceId != capture.SourceId || row.Congress != capture.Congress || row.BillType != capture.BillType ||
            row.BillNumber != capture.BillNumber || row.ObservedAtUtcTicks != capture.ObservedAtUtc.UtcTicks || row.ActionCount != capture.ActionCount)
            throw new InvalidDataException("A history capture was reused with different metadata.");
    }

    // One read loads the text and type of every action of the capture, bounded by the action count. It serves both history rules. The newest action that states a public law number gives the law.
    private static async Task<(string? PublicLaw, BillFurthestStage FurthestStage)> ReadHistoryRulesAsync(CollectionAttemptDbContext db, string detailJobId,
        CancellationToken cancellationToken)
    {
        var rows = await db.Set<BillActionRow>().AsNoTracking().Where(row => row.DetailJobId == detailJobId)
            .OrderByDescending(row => row.Position).Select(row => new { row.Text, row.Type }).ToArrayAsync(cancellationToken);
        var publicLaw = rows.Select(row => BillStatusMeaning.PublicLawNumberOf(row.Text)).FirstOrDefault(number => number is not null);
        return (publicLaw, BillHistoryRules.FurthestStage(rows.Select(row => new BillHistoryAction(row.Text, row.Type))));
    }
}
