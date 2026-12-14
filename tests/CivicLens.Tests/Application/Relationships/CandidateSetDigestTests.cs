using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class CandidateSetDigestTests
{
    private static readonly DateOnly Cutoff = new(2025, 1, 20);
    private static readonly string[] Ids = ["119s5es/2@2", "roll7", "roll3"];

    [Fact]
    public void TheSameInputsGiveTheSameDigestSoAReplayCanCompareIt()
    {
        var first = CandidateSetDigest.Compute("method-v1", Cutoff, Ids);
        var second = CandidateSetDigest.Compute("method-v1", Cutoff, [.. Ids]);

        Assert.Equal(first, second);
        new RelationshipPilotRunContext(first, "method-v1", null).Validate();
    }

    [Fact]
    public void ACandidateOrderCutoffOrMethodVersionChangeMovesTheDigest()
    {
        var baseline = CandidateSetDigest.Compute("method-v1", Cutoff, Ids);

        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v1", Cutoff, Ids.Reverse()));
        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v1", Cutoff.AddDays(1), Ids));
        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v2", Cutoff, Ids));
    }

    [Fact]
    public async Task TheReportDigestCoversTheJoinedListThatTheReportHolds()
    {
        var retrievalCase = new RetrievalCase("c", Cutoff, "source.html", "label", "unique pelican", []);
        var bundle = LexicalRetrievalTests.Bundle(new RetrievalCaseSet([retrievalCase], [new DatedDocument("119s5es", Cutoff)], []));

        var report = (await new RetrieveRelationshipCandidates(new FixedReader(bundle)).ExecuteAsync("unused", CancellationToken.None)).Cases.Single();

        Assert.NotEmpty(report.Bm25PlusVote);
        Assert.Equal(CandidateSetDigest.Compute(LexicalRetrieval.RetrievalMethodVersion, Cutoff, report.Bm25PlusVote), report.CandidateSetDigest);
    }

    private sealed class FixedReader(RetrievalBundle bundle) : IRetrievalBundleReader
    {
        public Task<RetrievalBundle> ReadAsync(string directory, CancellationToken cancellationToken) => Task.FromResult(bundle);
    }
}
