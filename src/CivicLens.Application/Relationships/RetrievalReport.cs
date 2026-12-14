using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The outcome of one lexical retrieval run, with what a replay needs to reproduce it.</summary>
public sealed record RetrievalReport(string RetrievalMethodVersion, string ManifestSha256, string CasesSha256, ImmutableArray<RetrievalCaseReport> Cases);

/// <summary>The ranked candidates of one case. Both lists hold the first <see cref="RetrieveRelationshipCandidates.ReportDepth"/> ids. The digest covers the joined list.</summary>
public sealed record RetrievalCaseReport(string Name, DateOnly Cutoff, string Quote, ImmutableArray<string> Gold, ImmutableArray<string> Bm25,
    ImmutableArray<string> Bm25PlusVote, bool GoldCompleteInTopFive, string CandidateSetDigest);
