namespace CivicLens.Application.Relationships;

/// <summary>Runs the lexical baseline over a verified bundle. It calls no model and reads no database.</summary>
public sealed class RetrieveRelationshipCandidates(IRetrievalBundleReader reader)
{
    public const int ReportDepth = 20;

    public async Task<RetrievalReport> ExecuteAsync(string bundleDirectory, CancellationToken cancellationToken)
    {
        var bundle = await reader.ReadAsync(bundleDirectory, cancellationToken);
        var results = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).RetrieveAll();
        return new RetrievalReport(LexicalRetrieval.RetrievalMethodVersion, bundle.ManifestSha256, bundle.CasesSha256, [.. results.Select(Describe)]);
    }

    private static RetrievalCaseReport Describe(RetrievalResult result) =>
        new(result.Case.Name, result.Case.Cutoff, result.Case.Quote, result.Case.Gold, [.. result.Bm25.Take(ReportDepth)],
            [.. result.Bm25PlusVote.Take(ReportDepth)], result.GoldCompleteInTopSlots);
}
