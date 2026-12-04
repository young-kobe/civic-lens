using System.Collections.Immutable;
using CivicLens.Application.Actions;
using CivicLens.Publication.Contracts;

namespace CivicLens.Application.Publication;

public sealed record PublicationCommit(int ReleaseNumber, int? BaseReleaseNumber, string DirectoryName,
    ImmutableArray<PublishedRevisionBinding> Records,
    ImmutableArray<ReviewStateExpectation> AddedRecords)
{
    public ImmutableArray<PublishedRecordReference> WithdrawnRecords { get; init; } = [];

    public required ImmutableArray<PublishedWithdrawal> Withdrawals { get; init; }


    public ImmutableArray<PublishedRecordEntry> AddedEntries { get; init; } = [];
    public ImmutableArray<PublishedRecordEntry> RewrittenEntries { get; init; } = [];

    public ImmutableArray<VoteStoredColumns> VoteColumns { get; init; } = [];

    public required ReleaseNames Names { get; init; }

    /// <summary>The bill statuses that the release pins. The next publish reads them back as the previous status of each action.</summary>
    public ImmutableArray<ActionBillStatus> BillStatuses { get; init; } = [];

    /// <summary>The action record that each vote of the release links. A vote with no action in the release has no link.</summary>
    public ImmutableArray<ReleaseVoteBill> VoteBills { get; init; } = [];

    public ImmutableArray<BillHistoryBinding> BillHistories { get; init; } = [];

    public ImmutableArray<CorrectionHistoryBinding> CorrectionHistories { get; init; } = [];

    /// <summary>Enabled statement sources and root URLs configured for each official at publish time.</summary>
    public ImmutableDictionary<string, ImmutableArray<OfficialStatementSource>> OfficialStatementSources { get; init; } =
        ImmutableDictionary<string, ImmutableArray<OfficialStatementSource>>.Empty;
}
