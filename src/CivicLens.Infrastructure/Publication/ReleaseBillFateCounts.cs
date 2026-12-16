using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Collection;
using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CivicLens.Infrastructure.Publication;

/// <summary>
/// Owns the bill fate counts of one immutable release: for each Congress and chamber of origin, how many of the bills that the public bill views show passed a chamber.
/// The eligible bills come from <see cref="ReleaseBillCounts"/>, so the bills rule has one owner. The stage is the stored furthest stage of the bill history that the release
/// binds, which <see cref="BillHistoryRules"/> wrote, and a bill counts apart when it has no stored stage or when its pinned status goes past that stage. The writer saves the rows once, and the read-only verifier compares them.
/// </summary>
internal static class ReleaseBillFateCounts
{
    // {0} is the release number, {1} the bill types that start in the House, {2} the stages past one chamber, {3} the Senate bill types, and
    // {4} the "stored stage|status stage" pairs that the pinned status contradicts. A bill is unknown when its stage is missing, its status stage is not written yet, or the pair is contradicted.
    private const string ExpectedBody = """
        SELECT congress, origin_chamber, count(*)::integer AS bills,
               count(*) FILTER (WHERE NOT is_unknown AND furthest_stage = ANY({2}))::integer AS passed_chamber,
               count(*) FILTER (WHERE is_unknown)::integer AS unknown_stage
          FROM (SELECT b.congress,
                       CASE WHEN b.bill_type = ANY({1}) THEN 'House' WHEN b.bill_type = ANY({3}) THEN 'Senate' END AS origin_chamber,
                       h.furthest_stage,
                       (h.furthest_stage IS NULL OR (s.record_id IS NOT NULL AND s.status IS NULL)
                        OR h.furthest_stage || '|' || COALESCE(s.status, 'Other') = ANY({4})) AS is_unknown
                  FROM expected_release_eligible_bills b
                  LEFT JOIN release_bill_histories rh ON rh.release_number = {0} AND rh.record_id = b.record_id
                  LEFT JOIN published_bill_histories h ON h.detail_job_id = rh.detail_job_id AND h.projection_version = rh.projection_version
                  LEFT JOIN release_bill_statuses s ON s.release_number = {0} AND s.record_id = b.record_id) bills
         GROUP BY congress, origin_chamber
        """;

    private const string Columns = "congress, origin_chamber, bills, passed_chamber, unknown_stage";

    private const string ExpectedSql = $"""
        DROP TABLE IF EXISTS pg_temp.expected_release_bill_fate_counts;
        CREATE TEMP TABLE expected_release_bill_fate_counts ON COMMIT DROP AS
        {ReleaseBillCounts.EligibleBillsCtes}
        {ExpectedBody};
        """;

    private const string ExactMatchPredicate = $"""
        NOT EXISTS (
            (SELECT {Columns} FROM expected_release_bill_fate_counts
             EXCEPT SELECT {Columns} FROM release_bill_fate_counts WHERE release_number = {"{0}"})
            UNION ALL
            (SELECT {Columns} FROM release_bill_fate_counts WHERE release_number = {"{0}"}
             EXCEPT SELECT {Columns} FROM expected_release_bill_fate_counts))
        """;

    private const string ExistingSql = """SELECT EXISTS (SELECT 1 FROM release_bill_fate_counts WHERE release_number = {0}) AS "Value" """;

    private const string InsertSql = $"""
        INSERT INTO release_bill_fate_counts (release_number, {Columns})
        SELECT {"{0}"}, {Columns} FROM expected_release_bill_fate_counts
        """;

    private const string VerifySql = $"""SELECT {ExactMatchPredicate} AS "Value" """;

    private const string VerifyReadOnlySql = $$"""
        {{ReleaseBillCounts.EligibleBillsCtes}},
             expected_release_bill_fate_counts AS MATERIALIZED ({{ExpectedBody}})
        SELECT {{ExactMatchPredicate}} AS "Matches",
               EXISTS (SELECT 1 FROM release_bill_fate_counts WHERE release_number = {0}) AS "HasRows"
        """;

    /// <summary>Writes the rows of the release, or accepts rows that equal the expected counts. It returns false when it wrote no row.</summary>
    public static async Task<bool> FillAsync(CollectionAttemptDbContext db, int releaseNumber, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(ExpectedSql, Parameters(releaseNumber), cancellationToken);
        var existing = await db.Database.SqlQueryRaw<bool>(ExistingSql, releaseNumber).SingleAsync(cancellationToken);
        var inserted = existing ? 0 : await db.Database.ExecuteSqlRawAsync(InsertSql, [releaseNumber], cancellationToken);
        if (!await db.Database.SqlQueryRaw<bool>(VerifySql, releaseNumber).SingleAsync(cancellationToken))
            throw new BillCountRefusedException(existing
                ? $"Release {releaseNumber} already has an incomplete or changed bill fate count snapshot."
                : $"Release {releaseNumber} bill fate count snapshots differ from its published revisions.");
        return inserted > 0;
    }

    /// <summary>Compares the saved rows with the expected counts in both directions. A release with no bills expects no rows.</summary>
    public static async Task<BillCountStatus> VerifyAsync(CollectionAttemptDbContext db, int releaseNumber, CancellationToken cancellationToken)
    {
        var row = await db.Database.SqlQueryRaw<VerificationRow>(VerifyReadOnlySql, Parameters(releaseNumber)).SingleAsync(cancellationToken);
        if (row.Matches) return BillCountStatus.Verified;
        return row.HasRows ? BillCountStatus.DifferentRows : BillCountStatus.MissingRows;
    }

    private static object[] Parameters(int releaseNumber) =>
    [
        releaseNumber,
        BillNumbers.TypesStartingIn(PublishedChamber.House),
        Enum.GetValues<BillFurthestStage>().Where(BillFateWords.PassedChamber).Select(stage => stage.ToString()).ToArray(),
        BillNumbers.TypesStartingIn(PublishedChamber.Senate),
        ContradictedPairs()
    ];

    private static string[] ContradictedPairs() =>
    [
        .. from furthest in Enum.GetValues<BillFurthestStage>()
           from latest in Enum.GetValues<BillStatusStage>()
           where BillFateWords.ConsistentStage(furthest, latest) is null
           select $"{furthest}|{latest}"
    ];

    private sealed class VerificationRow
    {
        public bool Matches { get; set; }
        public bool HasRows { get; set; }
    }
}
