using System.Collections.Immutable;
using System.Data;
using CivicLens.Application;
using CivicLens.Application.Briefs;
using CivicLens.Application.Publication;
using CivicLens.Application.Relationships;
using CivicLens.Core.Briefs;
using CivicLens.Core.Relationships;
using CivicLens.Core.Review;
using CivicLens.Infrastructure.Actions.Persistence;
using CivicLens.Infrastructure.Analysis;
using CivicLens.Infrastructure.Briefs;
using CivicLens.Infrastructure.Briefs.Persistence;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Relationships;
using CivicLens.Infrastructure.Relationships.Persistence;
using CivicLens.Infrastructure.Publication.Persistence;
using CivicLens.Infrastructure.Review;
using CivicLens.Infrastructure.Review.Persistence;
using CivicLens.Infrastructure.Statements.Persistence;
using CivicLens.Infrastructure.ExecutiveActions.Persistence;
using CivicLens.Infrastructure.Votes;
using CivicLens.Infrastructure.Votes.Persistence;
using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace CivicLens.Infrastructure.Publication;

public sealed partial class PostgresPublicationStore : IPublicationStore
{
    private const string PublishOperation = "publish-release";
    private const int MaximumPageSize = 100;
    private const string UniqueViolation = PostgresErrorCodes.UniqueViolation;

    private readonly IDbContextFactory<CollectionAttemptDbContext> contextFactory;
    private readonly CodeVersion codeVersion;
    private readonly PostgresAnalysisQueue<BriefAnalysisRow, BriefAnalysisBudgetRow, BriefDraftRun> briefQueue;

    public PostgresPublicationStore(IDbContextFactory<CollectionAttemptDbContext> contextFactory, CodeVersion codeVersion)
        : this(contextFactory, codeVersion, new(contextFactory, new BriefDraftQueueMapping(contextFactory))) { }

    private PostgresPublicationStore(IDbContextFactory<CollectionAttemptDbContext> contextFactory, CodeVersion codeVersion,
        PostgresAnalysisQueue<BriefAnalysisRow, BriefAnalysisBudgetRow, BriefDraftRun> briefQueue)
    {
        this.contextFactory = contextFactory;
        this.codeVersion = codeVersion;
        this.briefQueue = briefQueue;
    }

    public static PostgresPublicationStore FromConnectionString(string connectionString, CodeVersion codeVersion)
    {
        _ = PostgresCollectionAttemptStore.FromConnectionString(connectionString);
        var options = new DbContextOptionsBuilder<CollectionAttemptDbContext>().UseNpgsql(connectionString).Options;
        return new(new PooledDbContextFactory<CollectionAttemptDbContext>(options), codeVersion);
    }

    public async Task<PublicationState> GetStateAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var releases = db.Set<PublicationReleaseRow>().AsNoTracking();
        var latest = await releases.MaxAsync(row => (int?)row.ReleaseNumber, cancellationToken) ?? 0;
        var active = await releases.SingleOrDefaultAsync(row => row.IsActive, cancellationToken);
        return new(latest, active is null ? null : ToSummary(active));
    }

    public async Task<TimeSpan?> ReadAgeOfNewestReleaseAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var now = await DatabaseClock.ReadAsync(db, cancellationToken);
        var newest = await db.Set<PublicationReleaseRow>().AsNoTracking().MaxAsync(row => (long?)row.PublishedAtUtcTicks, cancellationToken);
        return newest is null ? null : TimeSpan.FromTicks(now.Ticks - newest.Value);
    }

    public async Task<int> CountApprovedOutsideActiveReleaseAsync(IReadOnlyCollection<PublishedRecordReference> withdrawn,
        CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReviewQueries.CountApprovedOutsideActiveReleaseAsync(db, withdrawn, cancellationToken);
    }

    public async Task<IReadOnlyList<PublicationReleaseSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaximumPageSize);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Set<PublicationReleaseRow>().AsNoTracking()
            .OrderByDescending(candidate => candidate.ReleaseNumber).Take(limit).ToListAsync(cancellationToken);
        return rows.Select(ToSummary).ToList();
    }

    public async Task<IReadOnlyList<PublicationReleaseSummary>> ListAllAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Set<PublicationReleaseRow>().AsNoTracking().OrderBy(row => row.ReleaseNumber).ToListAsync(cancellationToken);
        return rows.Select(ToSummary).ToList();
    }

    public async Task<IReadOnlyList<PublishedEntryCandidate>> ReadEntryCandidatesAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedEntries.ReadCandidatesAsync(db, cancellationToken);
    }

    public async Task<StoredRelease> ReadReleaseAsync(int releaseNumber, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var records = await PublishedEntries.ReadReleaseAsync(db, releaseNumber, cancellationToken);
        var withdrawals = await PublicationWithdrawalRows.ReadAsync(db, releaseNumber, cancellationToken);
        return new(records, withdrawals, await PublicationWithdrawalRows.PredateAsync(db, releaseNumber, cancellationToken));
    }

    public async Task<int> AddEntriesAsync(IReadOnlyCollection<PublishedRecordEntry> entries, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var created = await PublishedEntries.InsertAsync(db, entries,
            "A commit wrote this row with other facts than the kept folder. Compare the row with the kept folders before you run the backfill again.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return created;
    }

    public async Task<int> FillBillLinesAsync(IReadOnlyCollection<PublishedRecordEntry> entries, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var filled = await PublishedEntries.FillBillLinesAsync(db, entries,
            "A commit or another run wrote this row with another bill line or other facts than the kept folder. Compare the row with the kept folders before you run the backfill again.",
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return filled;
    }

    public async Task<IReadOnlyList<VoteColumnGap>> ReadVoteColumnGapsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await VoteStoredColumnRows.ReadGapsAsync(db, cancellationToken);
    }

    public async Task WriteVoteColumnsAsync(IReadOnlyCollection<VoteStoredColumns> columns, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysBeforeBriefs, cancellationToken);
        await VoteStoredColumnRows.WriteAsync(db, columns, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> FillOfficialPhotoPathsAsync(int releaseNumber, IReadOnlyDictionary<string, string> photoPaths, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseNameRows.FillPhotoPathsAsync(db, releaseNumber, photoPaths, cancellationToken);
    }

    public async Task<int> FillOfficialSortNamesAsync(IReadOnlyDictionary<string, string> sortNames, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseNameRows.FillSortNamesAsync(db, sortNames, cancellationToken);
    }

    public async Task<IReadOnlyList<PublishedEntryDay>> ReadEntryDaysWithoutCongressAsync(PublishedEntryDay? after, int limit, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedEntries.ReadDaysWithoutCongressAsync(db, after, limit, cancellationToken);
    }

    public async Task<int> FillEntryCongressesAsync(IReadOnlyCollection<PublishedEntryDay> entries, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedEntries.FillCongressesAsync(db, entries, cancellationToken);
    }

    public async Task<int> FillApproversAsync(IReadOnlyCollection<PublishedRecordEntry> entries, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var filled = await PublishedEntries.FillApproversAsync(db, entries,
            "The published approval differs from its kept record file.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return filled;
    }

    public async Task<int> FillApprovalTimesAsync(IReadOnlyCollection<PublishedRecordEntry> entries, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var filled = await PublishedEntries.FillApprovalTimesAsync(db, entries,
            "The published approval time differs from its kept record file.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return filled;
    }

    public async Task<int> AddBillStatusesAsync(int releaseNumber, IReadOnlyCollection<PublishedBillStatus> statuses,
        CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseBillStatusRows.InsertMissingAsync(db, releaseNumber, statuses, cancellationToken);
    }

    public async Task<IReadOnlyList<BillStatusGap>> ReadBillStatusGapsAsync(BillStatusGap? after, int limit, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseBillStatusRows.ReadGapsAsync(db, after, limit, cancellationToken);
    }

    public async Task<int> FillBillStatusStagesAsync(IReadOnlyCollection<BillStatusGap> gaps, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseBillStatusRows.FillStagesAsync(db, gaps, cancellationToken);
    }

    public async Task<IReadOnlyList<BillHistoryStageGap>> ReadBillHistoryStageGapsAsync(BillHistoryStageGap? after, int limit, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedBillHistories.ReadStageGapsAsync(db, after, limit, cancellationToken);
    }

    public async Task<int> FillBillHistoryStagesAsync(IReadOnlyCollection<BillHistoryStageGap> gaps, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedBillHistories.FillStagesAsync(db, gaps, cancellationToken);
    }

    public async Task<int> AddVoteBillsAsync(int releaseNumber, IReadOnlyCollection<ReleaseVoteBill> voteBills, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseVoteBillRows.InsertMissingAsync(db, releaseNumber, voteBills, cancellationToken);
    }

    public async Task<IReadOnlyList<ReleaseVoteBill>> ReadVoteBillsAsync(int releaseNumber, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReleaseVoteBillRows.ReadAsync(db, releaseNumber, cancellationToken);
    }

    public async Task<PublicationReleaseSummary> ActivateAsync(int releaseNumber, Func<string, CancellationToken, Task> requireFiles,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(requireFiles);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysBeforeBriefs, cancellationToken);
        await BriefStaleness.TakeLocksAsync(briefQueue, db, cancellationToken);
        var row = await db.Set<PublicationReleaseRow>().AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.ReleaseNumber == releaseNumber, cancellationToken)
            ?? throw new ArgumentException($"Release {releaseNumber} has not been committed.", nameof(releaseNumber));
        await requireFiles(row.DirectoryName, cancellationToken);
        await BriefStaleness.RequeueAfterActivationAsync(briefQueue, db, releaseNumber, cancellationToken);
        await ClearActiveAsync(db, cancellationToken);
        await db.Set<PublicationReleaseRow>().Where(candidate => candidate.ReleaseNumber == releaseNumber)
            .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.IsActive, true), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToSummary(row);
    }

    public async Task<PublicationReleaseSummary?> ServeActiveAsync(Func<string, CancellationToken, Task> serve,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(serve);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysInOrder, cancellationToken);
        var active = await db.Set<PublicationReleaseRow>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.IsActive, cancellationToken);
        if (active is not null) await serve(active.DirectoryName, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return active is null ? null : ToSummary(active);
    }

    public async Task PruneAsync(Func<ReleaseRetentionPlan, string?, CancellationToken, Task> retire, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(retire);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysInOrder, cancellationToken);
        var plan = await PublicationReleaseRetention.ReadAsync(db, cancellationToken);
        var active = await db.Set<PublicationReleaseRow>().AsNoTracking().Where(row => row.IsActive)
            .Select(row => row.DirectoryName).SingleOrDefaultAsync(cancellationToken);
        await retire(plan, active, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<PublicationReleaseSummary?> FindReplayAsync(string actorSubject, string idempotencyKey,
        string payloadHash, CancellationToken cancellationToken)
    {
        ReviewIdempotency.ValidateRequest(actorSubject, idempotencyKey, payloadHash);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await ReviewIdempotency.ReadReplayAsync<PublicationReleaseSummary>(db, actorSubject, PublishOperation, idempotencyKey,
            payloadHash, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<PublishedRecordReference, DateTimeOffset>> ReadFirstPublishedAsync(
        IReadOnlyCollection<PublishedRecordReference> records, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedRecords.ReadAsync(db, records, cancellationToken);
    }

    public async Task<int> AddFirstPublishedAsync(IReadOnlyCollection<PublishedFirstPublication> records, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await PublishedRecords.InsertAsync(db, records, cancellationToken);
    }

    public async Task<PublicationReleaseSummary> CommitAsync(string actorSubject, PublicationCommit commit,
        string idempotencyKey, string payloadHash, CancellationToken cancellationToken)
    {
        ReviewIdempotency.ValidateRequest(actorSubject, idempotencyKey, payloadHash);
        if (ReviewAuthor.IsAnalysis(actorSubject))
            throw new UnauthorizedAccessException("A model author cannot publish.");
        ValidateCommit(commit);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await PostgresAdvisoryLock.BeginWriteAsync(db, PostgresAdvisoryLock.ReviewKeysBeforeBriefs, cancellationToken);
        await BriefStaleness.TakeLocksAsync(briefQueue, db, cancellationToken);
        var replay = await ReviewIdempotency.ReadReplayAsync<PublicationReleaseSummary>(db, actorSubject, PublishOperation, idempotencyKey,
            payloadHash, cancellationToken);
        if (replay is not null)
        {
            await transaction.CommitAsync(cancellationToken);
            return replay;
        }

        await RequireUnchangedReleasesAsync(db, commit, cancellationToken);
        await RequireUnchangedReviewStateAsync(db, commit, cancellationToken);
        await RequireCurrentCitationsAsync(db, commit, cancellationToken);
        await ReleaseBillHistories.RequireAndAddAsync(db, commit, cancellationToken);
        await PublishedEntries.RequireHistoricalApproversAsync(db, commit.AddedEntries, cancellationToken);
        await BriefStaleness.RequeueAfterPublicationAsync(briefQueue, db, commit, cancellationToken);
        await ClearActiveAsync(db, cancellationToken);
        var publishedAt = await DatabaseClock.ReadAsync(db, cancellationToken);
        var summary = new PublicationReleaseSummary(commit.ReleaseNumber, commit.DirectoryName, publishedAt.Offset, commit.Records.Length);
        db.Add(ToRow(actorSubject, commit, publishedAt, codeVersion));
        ReleaseNameRows.Add(db, commit.ReleaseNumber, commit.Names);
        ReleaseBillStatusRows.Add(db, commit.ReleaseNumber, commit.BillStatuses);
        ReleaseVoteBillRows.Add(db, commit.ReleaseNumber, commit.VoteBills);
        ReviewIdempotency.Add(db, actorSubject, PublishOperation, idempotencyKey, payloadHash, ReviewJson.Serialize(summary));
        await SaveAsync(db, cancellationToken);
        await PublicationRecordStates.RecordAsync(db, commit, cancellationToken);
        var firstPublications = commit.AddedEntries.Select(PublishedFirstPublication.Of).ToList();
        await PublishedRecords.InsertAsync(db, firstPublications, cancellationToken);
        await PublishedRecords.RequireStoredTimesAsync(db, firstPublications, cancellationToken);
        await PublishedEntries.InsertAsync(db, commit.AddedEntries, "Rebuild the release.", cancellationToken);
        await PublishedEntries.FillBillLinesAsync(db, commit.RewrittenEntries,
            "A carried action has no entry row or holds another bill line. Run releases entries backfill, then publish again.", cancellationToken);
        await CorrectionHistoryCopies.BindAsync(db, commit.ReleaseNumber, commit.Records, commit.CorrectionHistories, cancellationToken);
        await VoteStoredColumnRows.WriteAsync(db, commit.VoteColumns, cancellationToken);
        if (commit.Names.Facets.Issues.Length > 0)
        {
            var congress = CongressCalendar.CongressOn(publishedAt.Day);
            await ReleaseIssueCounts.FillAsync(db, commit.ReleaseNumber, congress, cancellationToken);
            await ReleaseIssuePartyCounts.FillAsync(db, commit.ReleaseNumber, congress, cancellationToken);
        }
        await ReleaseBillCounts.FillAsync(db, commit.ReleaseNumber,
            CongressCalendar.CongressOn(publishedAt.Day), commit.Records, cancellationToken);
        await ReleaseOfficialCoverage.FillAsync(db, commit.ReleaseNumber, publishedAt.Offset, commit.OfficialStatementSources, cancellationToken);
        await PublicationWithdrawalRows.RecordAsync(db, commit, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return summary;
    }

    private static async Task SaveAsync(CollectionAttemptDbContext db, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation })
        {
            throw new PublicationConflictException("Another release already took this number or directory.");
        }
    }

    private static Task ClearActiveAsync(CollectionAttemptDbContext db, CancellationToken cancellationToken) =>
        db.Set<PublicationReleaseRow>().Where(row => row.IsActive)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.IsActive, false), cancellationToken);

    public async Task<IReadOnlyDictionary<PublishedRecordReference, ReviewedRecord>> ReadReviewStatusesAsync(
        IReadOnlyCollection<PublishedRevisionBinding> published, CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var current = await ReadCurrentReviewStatesAsync(db, [.. published.Select(record => (record.Kind, record.RecordId))], cancellationToken);
        var unpublished = published.Where(record => current.TryGetValue((record.Kind, record.RecordId), out var state) &&
            state.ReviewStatus == ReviewStatus.Approved && state.RevisionNumber != record.RevisionNumber);
        var actors = await ReadApprovalActorsAsync(db, unpublished, cancellationToken);
        return current.ToDictionary(state => new PublishedRecordReference(state.Key.Kind, state.Key.RecordId),
            state => new ReviewedRecord(state.Value.ReviewStatus, actors.GetValueOrDefault(state.Key)));
    }

    // The newest approval of a record opens its review cycle, so one row for each record holds the actor.
    private static async Task<Dictionary<(PublishedRecordKind, string), string>> ReadApprovalActorsAsync(CollectionAttemptDbContext db,
        IEnumerable<PublishedRevisionBinding> records, CancellationToken cancellationToken)
    {
        var actors = new Dictionary<(PublishedRecordKind, string), string>();
        foreach (var group in records.GroupBy(record => record.Kind))
        {
            var (_, table, idColumn) = ReviewTables.For(group.Key);
            var sql = $$"""
                SELECT DISTINCT ON (d.{{idColumn}}) d.{{idColumn}} AS "RecordId", d.actor_subject AS "ActorSubject"
                FROM {{table}} d WHERE d.{{idColumn}} = ANY({0}) AND d.kind = 'Approve'
                ORDER BY d.{{idColumn}}, d.review_state_version DESC
                """;
            var rows = await db.Database.SqlQueryRaw<ApprovalRow>(sql, (object)group.Select(record => record.RecordId).ToArray())
                .ToArrayAsync(cancellationToken);
            foreach (var row in rows)
                actors[(group.Key, row.RecordId)] = row.ActorSubject;
        }
        return actors;
    }

    private sealed class ApprovalRow
    {
        public string RecordId { get; set; } = "";
        public string ActorSubject { get; set; } = "";
    }

    private static async Task RequireUnchangedReleasesAsync(CollectionAttemptDbContext db, PublicationCommit commit,
        CancellationToken cancellationToken)
    {
        var releases = db.Set<PublicationReleaseRow>().AsNoTracking();
        var latest = await releases.MaxAsync(candidate => (int?)candidate.ReleaseNumber, cancellationToken) ?? 0;
        if (latest != commit.ReleaseNumber - 1)
            throw new PublicationConflictException("Another release was committed first. Rebuild from the latest release.");
        var active = await releases.Where(candidate => candidate.IsActive)
            .Select(candidate => (int?)candidate.ReleaseNumber).SingleOrDefaultAsync(cancellationToken);
        if (active != commit.BaseReleaseNumber)
            throw new PublicationConflictException("The active release changed after the release was built. Rebuild it.");
    }

    private static async Task RequireUnchangedReviewStateAsync(CollectionAttemptDbContext db, PublicationCommit commit,
        CancellationToken cancellationToken)
    {
        var named = commit.AddedRecords.Select(expectation => (expectation.Kind, expectation.RecordId))
            .Concat(commit.WithdrawnRecords.Select(record => (record.Kind, record.RecordId))).ToArray();
        var current = await ReadCurrentReviewStatesAsync(db, named, cancellationToken);
        foreach (var expectation in commit.AddedRecords)
        {
            if (!current.TryGetValue((expectation.Kind, expectation.RecordId), out var state) ||
                state.RevisionNumber != expectation.RevisionNumber || state.ReviewStateVersion != expectation.ReviewStateVersion)
                throw new PublicationConflictException("Review state changed after the release was built. Rebuild it.");
        }
        foreach (var reference in commit.WithdrawnRecords)
        {
            if (!current.TryGetValue((reference.Kind, reference.RecordId), out var state))
                throw new ArgumentException($"{reference} has no review record, so it cannot be withdrawn.");
            if (!PublishedRecordRules.IsWithdrawable(state.ReviewStatus))
                throw new ArgumentException(
                    $"{reference} is {state.ReviewStatus} in review. Only a record that review blocked can be withdrawn.");
        }
    }

    private static async Task RequireCurrentCitationsAsync(CollectionAttemptDbContext db, PublicationCommit commit,
        CancellationToken cancellationToken)
    {
        var cited = (await ReadAddedBriefCitationsAsync(db, commit.AddedRecords, cancellationToken))
            .Concat(await ReadAddedRelationshipCitationsAsync(db, commit.AddedRecords, cancellationToken)).ToArray();
        if ((await CitedRevisions.FindNotCurrentAsync(db, cited, commit.Records, cancellationToken)).Count > 0)
            throw new PublicationConflictException("A cited record changed after the release was built. Rebuild it.");
    }

    private static async Task<IEnumerable<PublishedRevisionBinding>> ReadAddedBriefCitationsAsync(CollectionAttemptDbContext db,
        ImmutableArray<ReviewStateExpectation> expectations, CancellationToken cancellationToken)
    {
        var briefs = expectations.Where(expectation => expectation.Kind == PublishedRecordKind.Brief).ToArray();
        if (briefs.Length == 0) return [];
        var stored = await BriefRevisionRows.ReadAsync(db, db.Set<BriefRevisionRow>().FromSqlRaw(
                "SELECT r.* FROM brief_revisions r JOIN unnest({0}, {1}) AS k(id, number) ON r.record_id = k.id AND r.revision_number = k.number",
                briefs.Select(brief => brief.RecordId).ToArray(), briefs.Select(brief => brief.RevisionNumber).ToArray()).AsNoTracking(),
            cancellationToken);
        return stored.Select(revision => revision.Read()).SelectMany(revision => revision.Citations).Select(BriefRecordReader.BindingOf);
    }

    private static async Task<IEnumerable<PublishedRevisionBinding>> ReadAddedRelationshipCitationsAsync(CollectionAttemptDbContext db,
        ImmutableArray<ReviewStateExpectation> expectations, CancellationToken cancellationToken)
    {
        var relationships = expectations.Where(expectation => expectation.Kind == PublishedRecordKind.Relationship).ToArray();
        if (relationships.Length == 0) return [];
        var rows = await db.Set<RelationshipRevisionRow>().FromSqlRaw(
                "SELECT r.* FROM relationship_revisions r JOIN unnest({0}, {1}) AS k(id, number) ON r.record_id = k.id AND r.revision_number = k.number",
                relationships.Select(relationship => relationship.RecordId).ToArray(),
                relationships.Select(relationship => relationship.RevisionNumber).ToArray())
            .AsNoTracking().ToArrayAsync(cancellationToken);
        return rows.Select(RelationshipRevisionRows.CitationsOf).SelectMany(citations => new[] { citations.Statement, citations.Target })
            .Select(RelationshipRecordKinds.BindingOf);
    }

    private static async Task<Dictionary<(PublishedRecordKind Kind, string RecordId), ReviewState>>
        ReadCurrentReviewStatesAsync(CollectionAttemptDbContext db, (PublishedRecordKind Kind, string RecordId)[] named,
            CancellationToken cancellationToken)
    {
        var current = new Dictionary<(PublishedRecordKind, string), ReviewState>();
        await AddDocumentChangeStatesAsync(db, IdsOf(named, PublishedRecordKind.DocumentChange), current, cancellationToken);
        await AddStatementStatesAsync(db, IdsOf(named, PublishedRecordKind.Statement), current, cancellationToken);
        await AddActionStatesAsync(db, IdsOf(named, PublishedRecordKind.Action), current, cancellationToken);
        await AddVoteStatesAsync(db, IdsOf(named, PublishedRecordKind.Vote), current, cancellationToken);
        await AddExecutiveActionStatesAsync(db, IdsOf(named, PublishedRecordKind.ExecutiveAction), current, cancellationToken);
        await AddRelationshipStatesAsync(db, IdsOf(named, PublishedRecordKind.Relationship), current, cancellationToken);
        await AddBriefStatesAsync(db, IdsOf(named, PublishedRecordKind.Brief), current, cancellationToken);
        return current;
    }

    private static async Task AddDocumentChangeStatesAsync(CollectionAttemptDbContext db, string[] draftIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (draftIds.Length == 0) return;
        var changes = await db.Set<DocumentChangeDraftRow>().AsNoTracking()
            .Where(row => draftIds.Contains(row.DraftId))
            .Select(row => new { Id = row.DraftId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in changes)
            current[(PublishedRecordKind.DocumentChange, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddStatementStatesAsync(CollectionAttemptDbContext db, string[] candidateIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (candidateIds.Length == 0) return;
        var statements = await db.Set<StatementDraftRow>().AsNoTracking()
            .Where(row => candidateIds.Contains(row.CandidateId))
            .Select(row => new { Id = row.CandidateId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in statements)
            current[(PublishedRecordKind.Statement, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddActionStatesAsync(CollectionAttemptDbContext db, string[] recordIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (recordIds.Length == 0) return;
        var actions = await db.Set<ActionDraftRow>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .Select(row => new { Id = row.RecordId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in actions)
            current[(PublishedRecordKind.Action, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddVoteStatesAsync(CollectionAttemptDbContext db, string[] recordIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (recordIds.Length == 0) return;
        var votes = await db.Set<VoteDraftRow>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .Select(row => new { Id = row.RecordId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in votes)
            current[(PublishedRecordKind.Vote, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddExecutiveActionStatesAsync(CollectionAttemptDbContext db, string[] recordIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (recordIds.Length == 0) return;
        var actions = await db.Set<ExecutiveActionDraftRow>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .Select(row => new { Id = row.RecordId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in actions)
            current[(PublishedRecordKind.ExecutiveAction, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddRelationshipStatesAsync(CollectionAttemptDbContext db, string[] recordIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (recordIds.Length == 0) return;
        var relationships = await db.Set<RelationshipDraftRow>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .Select(row => new { Id = row.RecordId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in relationships)
            current[(PublishedRecordKind.Relationship, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static async Task AddBriefStatesAsync(CollectionAttemptDbContext db, string[] recordIds,
        Dictionary<(PublishedRecordKind, string), ReviewState> current, CancellationToken cancellationToken)
    {
        if (recordIds.Length == 0) return;
        var briefs = await db.Set<BriefDraftRow>().AsNoTracking()
            .Where(row => recordIds.Contains(row.RecordId))
            .Select(row => new { Id = row.RecordId, row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus })
            .ToArrayAsync(cancellationToken);
        foreach (var row in briefs)
            current[(PublishedRecordKind.Brief, row.Id)] = new(row.CurrentRevisionNumber, row.ReviewStateVersion, row.ReviewStatus);
    }

    private static string[] IdsOf((PublishedRecordKind Kind, string RecordId)[] named, PublishedRecordKind kind) =>
        [.. named.Where(record => record.Kind == kind).Select(record => record.RecordId)];

    private readonly record struct ReviewState(int RevisionNumber, int ReviewStateVersion, ReviewStatus ReviewStatus);

    private static PublicationReleaseRow ToRow(string actorSubject, PublicationCommit commit, DatabaseTime publishedAt, CodeVersion codeVersion) => new()
    {
        ReleaseNumber = commit.ReleaseNumber,
        DirectoryName = commit.DirectoryName,
        ActorSubject = actorSubject,
        PublishedAtUtcTicks = publishedAt.Ticks,
        RecordCount = commit.Records.Length,
        IsActive = true,
        CodeVersion = codeVersion.Sha
    };

    private static PublicationReleaseSummary ToSummary(PublicationReleaseRow row) => new(row.ReleaseNumber,
        row.DirectoryName, new DateTimeOffset(row.PublishedAtUtcTicks, TimeSpan.Zero), row.RecordCount);

    private static void ValidateCommit(PublicationCommit commit)
    {
        ArgumentNullException.ThrowIfNull(commit);
        ArgumentOutOfRangeException.ThrowIfLessThan(commit.ReleaseNumber, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(commit.ReleaseNumber, 999_999);
        if (commit.BaseReleaseNumber < 1 || commit.BaseReleaseNumber >= commit.ReleaseNumber)
            throw new ArgumentException("The base release must precede the new release.", nameof(commit));
        ReleasePaths.RequireDirectoryName(commit.DirectoryName);
        if (!commit.DirectoryName.StartsWith($"{commit.ReleaseNumber:D6}-", StringComparison.Ordinal))
            throw new ArgumentException("Release directory name does not match the release number.", nameof(commit));
        if (commit.Records.IsDefault || commit.AddedRecords.IsDefault || commit.WithdrawnRecords.IsDefault || commit.Withdrawals.IsDefault || commit.AddedEntries.IsDefault || commit.RewrittenEntries.IsDefault || commit.VoteColumns.IsDefault || commit.VoteBills.IsDefault || commit.BillHistories.IsDefault || commit.CorrectionHistories.IsDefault)
            throw new ArgumentException("Release records are required.", nameof(commit));
    }
}
