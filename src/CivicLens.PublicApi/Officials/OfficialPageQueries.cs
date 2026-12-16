using CivicLens.PublicApi.Bills;
using CivicLens.PublicApi.Http;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;
using Npgsql;

namespace CivicLens.PublicApi.Officials;

/// <summary>
/// The reads that only the official page needs, each inside the caller's snapshot: the vote strip, the statements that a reviewer linked to a vote,
/// the sponsored bills with their introduced dates and furthest stages, the stage counts of those bills, the base rate snapshot, and the newest executive actions of each document type.
/// The strip reads <c>member_votes.breaks_party</c>, the one owner of the party-break rule that <c>official_vote_parties</c> counts for <c>official_party_lines</c>, so the strip and the figures count the same votes.
/// </summary>
internal static class OfficialPageQueries
{
    public const int MarkLimit = 10;
    public const int RowLimit = 5;

    // The latest roll calls of every kind in the Congress, newest first, as the attendance figure counts them. breaks_party is null for a vote with no party line.
    private const string MarksSql = """
        SELECT v.record_id, v.voted_on, v.chamber, v.roll_call_number, v.vote_cast, coalesce(v.breaks_party, false), v.party
          FROM public_api.member_votes v
         WHERE v.official_id = @id AND v.congress = @congress
         ORDER BY v.voted_on DESC, v.chamber, v.roll_call_number DESC, v.record_id
         LIMIT @take
        """;

    // OFFSET 0 keeps the speaker lookup and the vote link correlated through the security barrier views.
    private const string StatementsSql = """
        SELECT s.record_id, s.statement_date, s.headline, s.label, v.record_id, v.headline, v.label, v.voted_on, v.chamber, v.roll_call_number, m.vote_cast,
               s.text_origin, v.text_origin, v.approver
          FROM public_api.statements s
         CROSS JOIN LATERAL (
              SELECT v.record_id, v.headline, v.label, v.voted_on, v.chamber, v.roll_call_number, v.text_origin, l.approver
                FROM public_api.record_links l
               CROSS JOIN LATERAL (SELECT v.* FROM public_api.votes v WHERE v.record_id = l.related_record_id OFFSET 0) v
               WHERE l.kind = 'statement' AND l.record_id = s.record_id AND l.related_kind = 'vote'
               ORDER BY v.voted_on DESC, v.record_id LIMIT 1 OFFSET 0) v
          LEFT JOIN public_api.member_votes m ON m.record_id = v.record_id AND m.official_id = @id
         WHERE EXISTS (SELECT 1 FROM public_api.statement_speakers p
                        WHERE p.record_id = s.record_id AND p.revision_number = s.revision_number AND p.official_id = @id OFFSET 0)
         ORDER BY s.statement_date DESC NULLS LAST, s.record_id
         LIMIT @take
        """;

    // The message "no reviewed links" must stay true, so a statement linked to a bill counts as a link too. A bill is the record kind action.
    private const string BillLinkedStatementSql = """
        SELECT EXISTS (
            SELECT 1 FROM public_api.statements s
             WHERE EXISTS (SELECT 1 FROM public_api.statement_speakers p
                            WHERE p.record_id = s.record_id AND p.revision_number = s.revision_number AND p.official_id = @id OFFSET 0)
               AND EXISTS (SELECT 1 FROM public_api.record_links l
                            WHERE l.kind = 'statement' AND l.record_id = s.record_id AND l.related_kind = 'action' OFFSET 0))
        """;

    /// <summary>The columns of one sponsored bill, in the order of <see cref="ReadBill"/>.</summary>
    internal const string BillColumns = "b.record_id, b.bill_type, b.bill_line, b.bill_title, b.introduced_on, t.latest_action_text, t.latest_action_date";

    /// <summary>The sort day of a sponsored bill: the introduced date, or the second day of year 1 until the backfill fills it, so an undated bill sorts last.
    /// The precedent is the statement day of <see cref="OfficialRecordQueries"/>.</summary>
    internal const string BillDay = "COALESCE(b.introduced_on, DATE '0001-01-02')";

    /// <summary>The bills <c>b</c> of each sponsorship <c>p</c>. The one owner of that join.
    /// OFFSET 0 keeps the bill lookup correlated, so Postgres reads one bill for each sponsorship and never rebuilds the view.</summary>
    private const string SponsorshipBillsSql = """
          FROM public_api.bill_sponsorships p
         CROSS JOIN LATERAL (
              SELECT b.* FROM public_api.bills b
               WHERE b.record_id = p.record_id AND b.revision_number = p.revision_number OFFSET 0) b
        """;

    private const string SponsorFilter = "WHERE p.official_id = @id AND p.role = 'Sponsor'";

    /// <summary>The bills that the official <c>@id</c> sponsored, with their status, for the bills of the official page and the record page.</summary>
    internal const string SponsoredBillsSql = $"""
        {SponsorshipBillsSql}
          {BillStore.StatusSql}
         {SponsorFilter}
        """;

    private const string BillsSql = $"""
        SELECT {BillColumns}, b.furthest_stage
        {SponsoredBillsSql} AND b.congress = @congress
         ORDER BY {BillDay} DESC, b.record_id
         LIMIT @take
        """;

    // The same bills as release_official_bill_counts.sponsored: each distinct bill of the Congress that names the official as sponsor.
    // The pinned status joins in, so a stored stage that lags the status can be refused.
    private const string BillStagesSql = $"""
        SELECT b.furthest_stage, b.bill_type, t.latest_action_text, count(DISTINCT b.record_id)::integer
        {SponsoredBillsSql} AND b.congress = @congress
         GROUP BY b.furthest_stage, b.bill_type, t.latest_action_text
        """;

    private const string BillBaseRateSql = """
        SELECT bills, passed_chamber, unknown_stage FROM public_api.release_bill_fate_counts WHERE congress = @congress AND origin_chamber = @chamber
        """;

    private const string ExecutiveSql = """
        SELECT k.kind, e.record_id, e.headline, e.signed_on
          FROM unnest(@kinds) AS k(kind)
         CROSS JOIN LATERAL (
              SELECT e.record_id, e.headline, e.signed_on FROM public_api.executive_actions e
               WHERE e.official_id = @id AND e.kind = k.kind
               ORDER BY e.signed_on DESC, e.record_id LIMIT @take OFFSET 0) e
         ORDER BY k.kind, e.signed_on DESC, e.record_id
        """;

    private const string WebsiteSql = "SELECT website FROM public_api.release_officials WHERE official_id = @id";

    private const string ExecutiveSpanSql = "SELECT min(signed_on), max(signed_on) FROM public_api.executive_actions WHERE official_id = @id";

    /// <summary>Reads the own website of the official from the release names. A stored address that fails the website rule is a data defect, so it fails the page instead of becoming a link.</summary>
    public static async Task<string?> ReadWebsiteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(WebsiteSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        var website = await command.ExecuteScalarAsync(cancellationToken) as string;
        return website is null || PublishedWebsite.IsValid(website) ? website : throw new InvalidDataException("The stored official website is not a valid https address.");
    }

    /// <summary>Reads the latest roll calls of the strip and returns them oldest first, as the strip draws them from the left.</summary>
    public static async Task<OfficialMarkData[]> ReadMarksAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId, int congress, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(MarksSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        command.Parameters.AddWithValue("congress", congress);
        command.Parameters.AddWithValue("take", MarkLimit);
        var marks = new List<OfficialMarkData>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            marks.Add(new(reader.GetString(0), reader.GetFieldValue<DateOnly>(1), ViewColumns.Enum<PublishedChamber>(reader, 2), reader.GetInt32(3),
                reader.GetString(4), reader.GetBoolean(5), ViewColumns.Text(reader, 6)));
        marks.Reverse();
        return [.. marks];
    }

    public static async Task<OfficialStatementData[]> ReadStatementsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(StatementsSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        command.Parameters.AddWithValue("take", RowLimit);
        var statements = new List<OfficialStatementData>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            statements.Add(new(reader.GetString(0), ViewColumns.Date(reader, 1), reader.GetString(2), ViewColumns.Text(reader, 3), reader.GetString(4),
                reader.GetString(5), ViewColumns.Text(reader, 6), reader.GetFieldValue<DateOnly>(7), ViewColumns.Enum<PublishedChamber>(reader, 8),
                reader.GetInt32(9), ViewColumns.Text(reader, 10))
            {
                TextOrigin = ViewColumns.Enum<PublishedTextOrigin>(reader, 11),
                VoteTextOrigin = ViewColumns.Enum<PublishedTextOrigin>(reader, 12),
                LinkApprover = ViewColumns.NullableEnum<PublishedApprover>(reader, 13)
            });
        return [.. statements];
    }

    public static async Task<bool> ReadHasBillLinkedStatementAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(BillLinkedStatementSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        return await command.ExecuteScalarAsync(cancellationToken) is true;
    }

    public static async Task<OfficialBillData[]> ReadBillsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId, int congress, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(BillsSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        command.Parameters.AddWithValue("congress", congress);
        command.Parameters.AddWithValue("take", RowLimit);
        var bills = new List<OfficialBillData>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            bills.Add(ReadBill(reader) with { FurthestStage = ViewColumns.NullableEnum<BillFurthestStage>(reader, 7) });
        return [.. bills];
    }

    /// <summary>Reads how many bills the official sponsored in the Congress at each furthest stage. A bill with no stored stage, or with a status that goes past its stored stage,
    /// counts at a null stage, so the page can refuse every count. It returns one row for each stage.</summary>
    public static async Task<OfficialBillStageData[]> ReadBillStagesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId, int congress,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(BillStagesSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        command.Parameters.AddWithValue("congress", congress);
        var rows = new List<OfficialBillStageData>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var latest = BillFateWords.LatestStage(ViewColumns.Text(reader, 2), reader.GetString(1));
            var stage = BillFateWords.ConsistentStage(ViewColumns.NullableEnum<BillFurthestStage>(reader, 0), latest);
            rows.Add(new(stage, reader.GetInt32(3)));
        }
        return [.. rows.GroupBy(row => row.Stage, (stage, group) => new OfficialBillStageData(stage, group.Sum(row => row.Bills)))];
    }

    /// <summary>Reads the base rate snapshot of the Congress and the chamber of origin in the active release. Null means that the release holds no snapshot for them.</summary>
    public static async Task<OfficialBillBaseRateData?> ReadBillBaseRateAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int congress, PublishedChamber chamber,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(BillBaseRateSql, connection, transaction);
        command.Parameters.AddWithValue("congress", congress);
        command.Parameters.AddWithValue("chamber", chamber.ToString());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new(chamber, reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2)) : null;
    }

    internal static OfficialBillData ReadBill(NpgsqlDataReader reader) => new(reader.GetString(0), reader.GetString(1), ViewColumns.Text(reader, 2), reader.GetString(3),
        ViewColumns.Date(reader, 4), ViewColumns.Text(reader, 5), ViewColumns.Date(reader, 6));

    /// <summary>Reads the newest actions of each document type and the signing span. The counts come from the official figure, so every number has one owner.</summary>
    public static async Task<OfficialExecutiveData?> ReadExecutiveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId,
        ExecutiveActionsFigure figure, CancellationToken cancellationToken)
    {
        var kinds = figure.ByDocumentType.Select(count => KindOf(count.DocumentType)).ToArray();
        if (kinds.Length == 0) return null;
        var newest = await ReadNewestActionsAsync(connection, transaction, officialId, kinds, cancellationToken);
        if (await ReadSpanAsync(connection, transaction, officialId, cancellationToken) is not var (first, last)) return null;
        var types = figure.ByDocumentType.Zip(kinds, (count, kind) => new OfficialExecutiveType(kind, count.Actions, [.. newest[kind]]));
        return new(figure.ByDocumentType.Sum(count => count.Actions), first, last, [.. types.OrderBy(type => type.Kind)]);
    }

    private static async Task<Dictionary<PublishedExecutiveActionKind, List<OfficialExecutiveRow>>> ReadNewestActionsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, string officialId, PublishedExecutiveActionKind[] kinds, CancellationToken cancellationToken)
    {
        var rows = kinds.ToDictionary(kind => kind, _ => new List<OfficialExecutiveRow>());
        await using var command = new NpgsqlCommand(ExecutiveSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        command.Parameters.AddWithValue("kinds", kinds.Select(kind => kind.ToString()).ToArray());
        command.Parameters.AddWithValue("take", RowLimit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows[ViewColumns.Enum<PublishedExecutiveActionKind>(reader, 0)].Add(new(reader.GetString(1), reader.GetString(2), reader.GetFieldValue<DateOnly>(3)));
        return rows;
    }

    private static PublishedExecutiveActionKind KindOf(string documentType) =>
        Enum.TryParse<PublishedExecutiveActionKind>(documentType, out var kind) && Enum.IsDefined(kind)
            ? kind
            : throw new InvalidDataException("The executive action figure holds an unknown document type.");

    private static async Task<(DateOnly First, DateOnly Last)?> ReadSpanAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string officialId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(ExecutiveSpanSql, connection, transaction);
        command.Parameters.AddWithValue("id", officialId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) && !reader.IsDBNull(0)
            ? (reader.GetFieldValue<DateOnly>(0), reader.GetFieldValue<DateOnly>(1))
            : null;
    }
}
