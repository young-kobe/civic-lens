using System.Data;
using CivicLens.PublicApi.Votes;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;
using Npgsql;

namespace CivicLens.PublicApi.Officials;

/// <summary>
/// Reads everything of one official page inside one repeatable-read snapshot, so the figures, the strip, and the lists come from one release.
/// The official figures come from <see cref="OfficialStore"/>, the recent votes from <see cref="MemberVoteStore"/>, and the rest from <see cref="OfficialPageQueries"/>.
/// </summary>
public sealed class OfficialPageReader(NpgsqlDataSource views)
{
    /// <summary>Reads the page. Null means that no release is active or that the active release names no such official.</summary>
    public async Task<OfficialPageData?> ReadAsync(string officialId, CancellationToken cancellationToken)
    {
        await using var connection = await views.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        if (await OfficialStore.ReadDetailAsync(connection, transaction, officialId, cancellationToken) is not var (detail, publishedAtUtcTicks)) return null;
        var page = Profile(detail, publishedAtUtcTicks);
        return detail.ExecutiveActions is { } executive
            ? page with { Executive = await OfficialPageQueries.ReadExecutiveAsync(connection, transaction, officialId, executive, cancellationToken) }
            : await ReadLegislativeAsync(connection, transaction, page, detail, cancellationToken);
    }

    private static async Task<OfficialPageData> ReadLegislativeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, OfficialPageData page,
        OfficialDetail detail, CancellationToken cancellationToken)
    {
        var id = page.OfficialId;
        var recent = await MemberVoteStore.ReadAsync(connection, transaction, new() { Officials = [id] }, OfficialPageQueries.RowLimit, cancellationToken);
        var marks = detail.Congress is { } congress
            ? await OfficialPageQueries.ReadMarksAsync(connection, transaction, id, congress, cancellationToken)
            : [];
        var bills = detail.Bills is { } figure
            ? await OfficialPageQueries.ReadBillsAsync(connection, transaction, id, figure.Congress, cancellationToken)
            : [];
        var stages = detail.Bills is { Sponsored: > 0 } sponsored
            ? await OfficialPageQueries.ReadBillStagesAsync(connection, transaction, id, sponsored.Congress, cancellationToken)
            : [];
        var baseRate = detail.Bills is { } billsFigure && ChamberOf(page.Kind) is { } chamber
            ? await OfficialPageQueries.ReadBillBaseRateAsync(connection, transaction, billsFigure.Congress, chamber, cancellationToken)
            : null;
        var statements = await OfficialPageQueries.ReadStatementsAsync(connection, transaction, id, cancellationToken);
        return page with
        {
            Website = await OfficialPageQueries.ReadWebsiteAsync(connection, transaction, id, cancellationToken),
            Votes = [.. (recent?.Officials[0].Votes ?? []).Select(vote => Vote(id, vote))],
            Marks = marks,
            Statements = statements,
            HasLinkedStatements = statements.Length > 0 || await OfficialPageQueries.ReadHasBillLinkedStatementAsync(connection, transaction, id, cancellationToken),
            Bills = bills,
            BillStages = stages,
            BillBaseRate = baseRate,
            // Only a page that shows bills has a "See all" link that needs the count.
            RecordBills = bills.Length > 0 ? await OfficialRecordQueries.ReadBillCountAsync(connection, transaction, id, cancellationToken) : 0
        };
    }

    private static PublishedChamber? ChamberOf(PublishedOfficeKind? kind) => kind switch
    {
        PublishedOfficeKind.Senator => PublishedChamber.Senate,
        PublishedOfficeKind.Representative => PublishedChamber.House,
        _ => null
    };

    private static OfficialPageData Profile(OfficialDetail detail, long? publishedAtUtcTicks)
    {
        var official = detail.Official;
        return new(detail.Release, official.OfficialId, official.Name, official.Kind, official.Office, official.State, official.District, official.Party,
            official.Caucus, official.TermEndsOn, official.PhotoPath)
        {
            Terms = [.. detail.Terms.Select(term => new PublishedOfficeTerm
            {
                Office = term.Office, Kind = term.Kind, State = term.State, District = term.District, Party = term.Party, Caucus = term.Caucus, Start = term.StartsOn, End = term.EndsOn
            })],
            PublishedOn = publishedAtUtcTicks is { } ticks ? DateOnly.FromDateTime(new DateTime(ticks, DateTimeKind.Utc)) : null,
            Coverage = detail.Coverage is { } coverage
                ? new OfficialCoverageData(coverage.Status, coverage.SourceCount, coverage.LastCapturedOn, coverage.PublishedStatements)
                : null,
            Attendance = [.. detail.MissedVotes.Select(figure => new OfficialAttendanceData(figure.Chamber, figure.Congress, figure.Missed, figure.Held,
                figure.FirstVotedOn, figure.LastVotedOn))],
            PartyLines = [.. detail.PartyLines.Select(figure => new OfficialPartyLineData(figure.Chamber, figure.Congress, figure.Party, figure.WithParty,
                figure.AgainstParty, figure.Cast, figure.FirstVotedOn, figure.LastVotedOn))],
            BillsCongress = detail.Bills?.Congress,
            SponsoredBills = detail.Bills?.Sponsored ?? 0,
            BillCountsAbsent = OfficialActivityFigures.BillCountsAbsent(detail.Bills, detail.Issues),
            IssuesCongress = detail.Issues?.Congress,
            Issues = [.. (detail.Issues?.Issues ?? []).Where(issue => issue.Name is not null)
                .Select(issue => new OfficialIssueData(issue.IssueId, issue.Name!, issue.SponsoredBills + issue.VotesCast))]
        };
    }

    internal static SharedVoteRowData Vote(string officialId, MemberVote vote) =>
        new(vote.RecordId, vote.VotedOn, vote.Congress, vote.Session, vote.RollCall, vote.Headline, vote.Label, vote.TextOrigin, vote.KindWords, vote.ResultWords,
            [new(officialId, vote.CastWords, vote.Side)]);
}
