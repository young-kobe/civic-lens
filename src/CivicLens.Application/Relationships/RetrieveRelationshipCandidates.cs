using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>Runs the lexical baseline over a verified bundle. It calls no model and reads no database.</summary>
public sealed class RetrieveRelationshipCandidates(IRetrievalBundleReader reader)
{
    public const int ReportDepth = 20;

    public async Task<RetrievalReport> ExecuteAsync(string bundleDirectory, CancellationToken cancellationToken)
    {
        var bundle = await reader.ReadAsync(bundleDirectory, cancellationToken);
        var results = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).RetrieveAll();
        ImmutableArray<RetrievalCaseReport> cases = [.. results.Select(result => Describe(result, bundle.ManifestSha256))];
        return new RetrievalReport(LexicalRetrieval.RetrievalMethodVersion, bundle.ManifestSha256, bundle.CasesSha256, RetrievalCoverage.Of(cases), cases);
    }

    private static RetrievalCaseReport Describe(RetrievalResult result, string corpusIdentity)
    {
        ImmutableArray<string> candidates = [.. result.Bm25PlusVote.Take(ReportDepth)];
        return new RetrievalCaseReport(result.Case.Name, result.Case.Cutoff, result.Case.Quote, result.Anchors, result.Case.Gold, [.. result.Bm25.Take(ReportDepth)], candidates,
            result.GoldCompleteInTopSlots, CandidateSetDigest.Compute(LexicalRetrieval.RetrievalMethodVersion, corpusIdentity, result.Case.Cutoff, candidates));
    }
}
