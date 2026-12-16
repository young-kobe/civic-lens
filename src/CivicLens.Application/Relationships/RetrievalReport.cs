using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The outcome of one lexical retrieval run, with what a replay needs to reproduce it. The report is the record of a pilot run: no database row holds it.</summary>
public sealed record RetrievalReport(string RetrievalMethodVersion, string ManifestSha256, string CasesSha256, RetrievalCoverage Coverage, ImmutableArray<RetrievalCaseReport> Cases);

/// <summary>The stage 1 anchors and the ranked candidates of one case. The anchors are in the order of stage 1 and show why a weak answer has no candidate: no anchor, or the wrong bill. Both ranked lists hold the first <see cref="RetrieveRelationshipCandidates.ReportDepth"/> ids. The digest covers the joined list.</summary>
public sealed record RetrievalCaseReport(string Name, DateOnly Cutoff, string Quote, ImmutableArray<BillAnchor> Anchors, ImmutableArray<string> Gold, ImmutableArray<string> Bm25,
    ImmutableArray<string> Bm25PlusVote, bool GoldCompleteInTopFive, string CandidateSetDigest);
