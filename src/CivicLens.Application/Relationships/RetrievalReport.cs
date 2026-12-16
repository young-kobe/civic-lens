using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The outcome of one lexical retrieval run, with what a replay needs to reproduce it. The report is the record of a pilot run: no database row holds it.</summary>
public sealed record RetrievalReport(string RetrievalMethodVersion, string ManifestSha256, string CasesSha256, RetrievalCoverage Coverage, ImmutableArray<RetrievalCaseReport> Cases);

/// <summary>The candidate coverage of the pilot with its denominator. A case with gold ids is answerable, and a case with none is insufficient. An answerable case is
/// covered when all its gold ids are in the first <see cref="RetrievalResult.TopSlots"/> joined candidates. Every case stays in a count, so a case with no anchor counts
/// as not covered.</summary>
public sealed record RetrievalCoverage(int Answerable, int Covered, int Insufficient)
{
    public static RetrievalCoverage Of(IReadOnlyCollection<RetrievalCaseReport> cases)
    {
        var answerable = cases.Count(retrieved => !retrieved.Gold.IsEmpty);
        return new RetrievalCoverage(answerable, cases.Count(retrieved => retrieved.GoldCompleteInTopFive), cases.Count - answerable);
    }
}

/// <summary>The stage 1 anchors and the ranked candidates of one case. The anchors are in the order of stage 1 and show why a weak answer has no candidate: no anchor, or the wrong bill. Both ranked lists hold the first <see cref="RetrieveRelationshipCandidates.ReportDepth"/> ids. The digest covers the joined list.</summary>
public sealed record RetrievalCaseReport(string Name, DateOnly Cutoff, string Quote, ImmutableArray<BillAnchor> Anchors, ImmutableArray<string> Gold, ImmutableArray<string> Bm25,
    ImmutableArray<string> Bm25PlusVote, bool GoldCompleteInTopFive, string CandidateSetDigest);
