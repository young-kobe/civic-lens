using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class CandidateSetDigestTests
{
    private static readonly DateOnly Cutoff = new(2025, 1, 20);
    private static readonly string[] Ids = ["119s5es/2@2", "roll7", "roll3"];

    [Fact]
    public void TheSameInputsGiveTheSameDigestSoAReplayCanCompareIt()
    {
        var first = CandidateSetDigest.Compute("method-v1", "corpus-a", Cutoff, Ids);
        var second = CandidateSetDigest.Compute("method-v1", "corpus-a", Cutoff, [.. Ids]);

        Assert.Equal(first, second);
        new RelationshipPilotRunContext(first, "method-v1", null).Validate();
    }

    [Fact]
    public void ACandidateOrderCutoffMethodVersionOrCorpusChangeMovesTheDigest()
    {
        var baseline = CandidateSetDigest.Compute("method-v1", "corpus-a", Cutoff, Ids);

        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v1", "corpus-a", Cutoff, Ids.Reverse()));
        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v1", "corpus-a", Cutoff.AddDays(1), Ids));
        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v1", "corpus-b", Cutoff, Ids));
        Assert.NotEqual(baseline, CandidateSetDigest.Compute("method-v2", "corpus-a", Cutoff, Ids));
    }

    [Fact]
    public void ABlankCorpusIdentityIsRefused()
    {
        Assert.Throws<ArgumentException>(() => CandidateSetDigest.Compute("method-v1", " ", Cutoff, Ids));
    }

    [Fact]
    public async Task TheReportDigestCoversExactlyTheTruncatedJoinedListThatTheReportHolds()
    {
        var retrievalCase = new RetrievalCase("c", Cutoff, "source.html", "label", "unique pelican", []);
        var sections = string.Concat(Enumerable.Range(1, 25).Select(n => $"<section><enum>{n}.</enum><text>unique pelican {n}</text></section>"));
        var documents = new Dictionary<string, byte[]>
        {
            [$"{LexicalRetrievalTests.Edition}.xml"] = LexicalRetrievalTests.Bytes($"<bill><legis-body>{sections}</legis-body></bill>"),
            ["roll7.xml"] = LexicalRetrievalTests.Senate("S. 5", "pelican amendment"),
            [BillMetadataFile.Name] = LexicalRetrievalTests.BillTexts("119|s|5|2025-01-10|Pelican Act")
        };
        var cases = new RetrievalCaseSet([retrievalCase], [new DatedDocument(LexicalRetrievalTests.Edition, Cutoff)], [new DatedDocument("roll7", Cutoff)]);
        var bundle = new RetrievalBundle(new string('a', 64), new string('b', 64), cases, documents);

        var report = (await new RetrieveRelationshipCandidates(new FixedReader(bundle)).ExecuteAsync("unused", CancellationToken.None)).Cases.Single();
        var fullJoined = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(retrievalCase).Bm25PlusVote;

        Assert.True(fullJoined.Length > RetrieveRelationshipCandidates.ReportDepth);
        Assert.NotEqual(report.Bm25, report.Bm25PlusVote);
        Assert.Equal(RetrieveRelationshipCandidates.ReportDepth, report.Bm25PlusVote.Length);
        Assert.Equal(CandidateSetDigest.Compute(LexicalRetrieval.RetrievalMethodVersion, bundle.ManifestSha256, Cutoff, fullJoined.Take(RetrieveRelationshipCandidates.ReportDepth)), report.CandidateSetDigest);
    }

    [Fact]
    public async Task TheDigestOfAReportCaseIsTheSameAsBeforeTheReportShowedAnchors()
    {
        var retrievalCase = new RetrievalCase("c", Cutoff, "source.html", "label", "S. 5 pelican", []);
        var documents = new Dictionary<string, byte[]>
        {
            [$"{LexicalRetrievalTests.Edition}.xml"] = LexicalRetrievalTests.Bytes("<bill><legis-body><section><enum>1.</enum><text>unique pelican</text></section></legis-body></bill>"),
            [BillMetadataFile.Name] = LexicalRetrievalTests.BillTexts("119|s|5|2025-01-10|Pelican Act")
        };
        var cases = new RetrievalCaseSet([retrievalCase], [new DatedDocument(LexicalRetrievalTests.Edition, Cutoff)], []);
        var bundle = new RetrievalBundle(new string('a', 64), new string('b', 64), cases, documents);

        var report = (await new RetrieveRelationshipCandidates(new FixedReader(bundle)).ExecuteAsync("unused", CancellationToken.None)).Cases.Single();

        Assert.Equal("fd51aebecbb24fb29bc3a277fe37c78b6f4f1116ad9964891351dd65f1cb6dc4", report.CandidateSetDigest);
    }

    private sealed class FixedReader(RetrievalBundle bundle) : IRetrievalBundleReader
    {
        public Task<RetrievalBundle> ReadAsync(string directory, CancellationToken cancellationToken) => Task.FromResult(bundle);
    }
}
