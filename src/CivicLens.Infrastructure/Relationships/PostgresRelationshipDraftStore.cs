using System.Data;
using System.Linq.Expressions;
using CivicLens.Application.Relationships;
using CivicLens.Core.Relationships;
using CivicLens.Infrastructure.Analysis;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Relationships.Persistence;
using Microsoft.EntityFrameworkCore;
using State = CivicLens.Application.Analysis.AnalysisState;

namespace CivicLens.Infrastructure.Relationships;

public sealed class PostgresRelationshipDraftStore : PostgresAnalysisStore<RelationshipDraftRun>, IRelationshipDraftStore
{
    public const string Table = "relationship_analysis";

    private static readonly string ReadSettledRunSql =
        $"SELECT {RelationshipStaleness.SettledFingerprint("{0}")} AS \"Fingerprint\", {RelationshipStaleness.SettledReason("{0}")} AS \"Reason\"";

    private readonly IDbContextFactory<CollectionAttemptDbContext> contextFactory;
    private readonly PostgresAnalysisQueue<RelationshipAnalysisRow, RelationshipAnalysisBudgetRow, RelationshipDraftRun> queue;

    public PostgresRelationshipDraftStore(IDbContextFactory<CollectionAttemptDbContext> contextFactory)
        : this(contextFactory, new(contextFactory, new RelationshipDraftQueueMapping())) { }

    private PostgresRelationshipDraftStore(IDbContextFactory<CollectionAttemptDbContext> contextFactory,
        PostgresAnalysisQueue<RelationshipAnalysisRow, RelationshipAnalysisBudgetRow, RelationshipDraftRun> queue) : base(queue)
    {
        this.contextFactory = contextFactory;
        this.queue = queue;
    }

    public async Task<RelationshipDraftRun?> GetRunAsync(string runId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.Set<RelationshipAnalysisRunRow>().AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.RunId == runId && candidate.Task == RelationshipDraftTask.Task, cancellationToken);
        return row is null ? null : new(AnalysisRunRows.ToRun(row), row.Reason, ReadPilotContext(row));
    }

    private static RelationshipPilotRunContext? ReadPilotContext(RelationshipAnalysisRunRow row) =>
        row.CandidateSetDigest is null && row.RetrievalMethodVersion is null && row.AsOfUtcTicks is null
            ? null
            : new(row.CandidateSetDigest, row.RetrievalMethodVersion,
                row.AsOfUtcTicks is { } ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : null);

    public async Task<RelationshipDraftEvidence?> ReadEvidenceAsync(string pairId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pairId);
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var row = await db.Set<RelationshipAnalysisRow>().AsNoTracking()
            .SingleOrDefaultAsync(entry => entry.PairId == pairId && entry.Task == RelationshipDraftTask.Task, cancellationToken);
        if (row is null) return null;
        var isAction = row.TargetKind == RelationshipRecordKind.Action;
        var settled = await db.Database.SqlQueryRaw<SettledRun>(ReadSettledRunSql, pairId).SingleAsync(cancellationToken);
        return new(pairId, row.TargetKind,
            (await RelationshipEvidenceReader.ReadStatementsAsync(db, [row.StatementCandidateId], RelationshipRevisionScope.Approved, cancellationToken)).SingleOrDefault(),
            isAction ? await RelationshipEvidenceReader.ReadActionAsync(db, row.TargetRecordId, RelationshipRevisionScope.Approved, cancellationToken) : null,
            isAction ? null : await RelationshipEvidenceReader.ReadVoteAsync(db, row.TargetRecordId, RelationshipRevisionScope.Approved, cancellationToken),
            settled.Fingerprint, await RelationshipDraftRows.ReadCurrentAsync(db, pairId, cancellationToken),
            settled.Reason == RelationshipDraftErrorCodes.NoRelationship);
    }

    public async Task<int> RefreshPairsAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await RelationshipStaleness.TakeLocksAsync(db, RelationshipPairScope.All, cancellationToken);
        var found = await RelationshipPairSource.FindAllAsync(db, cancellationToken);
        await RelationshipStaleness.ApplyAsync(queue, db, found, RelationshipPairScope.All, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return found.Length;
    }

    public async Task<int> CountStatementsWithoutCongressAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return RelationshipPairFinder.CountStatementsWithoutCongress(
            await RelationshipEvidenceReader.ReadStatementsAsync(db, null, RelationshipRevisionScope.Approved, cancellationToken));
    }

    public async Task<IReadOnlyList<RelationshipDraftListItem>> ListAsync(RelationshipDraftView? view, int limit,
        CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var entries = db.Set<RelationshipAnalysisRow>().AsNoTracking().Where(row => row.Task == RelationshipDraftTask.Task);
        if (view is { } selected) entries = entries.Where(InView(selected));
        var rows = await entries.OrderBy(entry => entry.CreatedAtUtcTicks).ThenBy(entry => entry.PairId).Take(limit).ToArrayAsync(cancellationToken);
        var latest = await AnalysisRunLookup.Latest<RelationshipAnalysisRunRow>(db, RelationshipDraftTask.Task,
                nameof(RelationshipAnalysisRunRow.PairId), [.. rows.Select(row => row.PairId)])
            .Select(run => new { run.PairId, run.RunId }).ToDictionaryAsync(run => run.PairId, run => run.RunId, cancellationToken);
        return [.. rows.Select(row => new RelationshipDraftListItem(row.PairId, row.StatementCandidateId, row.TargetKind, row.TargetRecordId,
            row.Status, ViewOf(row.Status, row.ErrorCode), row.ErrorCode, row.Attempts, latest.GetValueOrDefault(row.PairId)))];
    }

    public async Task<IReadOnlyDictionary<RelationshipDraftView, int>> CountAsync(CancellationToken cancellationToken)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await AnalysisQueueCounts.CountAsync<RelationshipAnalysisRow, RelationshipDraftView>(db, RelationshipDraftTask.Task, ViewOf,
            cancellationToken);
    }

    private static readonly (RelationshipDraftView View, string? ErrorCode)[] SucceededViews =
    [
        (RelationshipDraftView.Drafted, null),
        (RelationshipDraftView.Unchanged, RelationshipDraftErrorCodes.Unchanged),
        (RelationshipDraftView.NoRelationship, RelationshipDraftErrorCodes.NoRelationship),
        (RelationshipDraftView.NoLongerMatches, RelationshipDraftErrorCodes.NoLongerMatches),
    ];

    private static Expression<Func<RelationshipAnalysisRow, bool>> InView(RelationshipDraftView view) => view switch
    {
        RelationshipDraftView.Pending => AnalysisQueueStates.IsPending<RelationshipAnalysisRow>(),
        RelationshipDraftView.Failed => AnalysisQueueStates.IsFailed<RelationshipAnalysisRow>(),
        _ => AnalysisQueueStates.IsSucceeded<RelationshipAnalysisRow>(SucceededViews.Single(item => item.View == view).ErrorCode)
    };

    private static RelationshipDraftView ViewOf(State status, string? errorCode) =>
        status == State.Succeeded ? SucceededViews.Single(item => item.ErrorCode == errorCode).View
            : AnalysisQueueStates.IsFailed(status) ? RelationshipDraftView.Failed : RelationshipDraftView.Pending;

    private sealed class SettledRun
    {
        public string? Fingerprint { get; set; }
        public string? Reason { get; set; }
    }
}
