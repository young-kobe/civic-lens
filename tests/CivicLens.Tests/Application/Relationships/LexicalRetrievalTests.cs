using System.Collections.Immutable;
using System.Text;
using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class LexicalRetrievalTests
{
    internal const string Edition = "119s5es";
    private static readonly DateOnly EditionDate = new(2025, 1, 20);

    [Fact]
    public void ASectionBecomesWindowsOf120WordsAtAStrideOf100AndAQuotedBlockStaysInsideItsSection()
    {
        var corpus = RetrievalCorpus.Build(Bundle(Cases([])));

        var windows = corpus.Passages.Where(passage => passage.Id == $"{Edition}/1").Select(passage => passage.Text.Split(' ').Length).ToList();
        Assert.Equal([120, 120, 71], windows);
        Assert.Contains(corpus.Passages, passage => passage.Id == $"{Edition}/5" && passage.Text.Contains("quoted amendment words", StringComparison.Ordinal));
        Assert.DoesNotContain(corpus.Passages, passage => passage.Text.Contains("outside quoted block", StringComparison.Ordinal));
    }

    [Fact]
    public void ARepeatedOrMissingSectionNumberGetsItsPositionInTheEdition()
    {
        var ids = RetrievalCorpus.Build(Bundle(Cases([]))).Passages.Select(passage => passage.Id).Distinct().Where(id => id.Contains('/', StringComparison.Ordinal)).ToList();

        Assert.Equal([$"{Edition}/1", $"{Edition}/2@2", $"{Edition}/2@3", $"{Edition}/@4", $"{Edition}/5"], ids);
    }

    [Fact]
    public void TheVotesOnTheBillOfTheBestSectionFollowTheBestSections()
    {
        var retrievalCase = Case("direct", "2025-01-20", "unique pelican", gold: ["roll7"]);
        var bundle = Bundle(Cases([retrievalCase]));

        var result = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(retrievalCase);

        Assert.DoesNotContain("roll3", result.Bm25);
        Assert.Equal([$"{Edition}/2@2", $"{Edition}/2@3", "roll7", "roll3"], result.Bm25PlusVote.Take(4));
        Assert.DoesNotContain("roll9", result.Bm25PlusVote);
        Assert.DoesNotContain("roll11", result.Bm25PlusVote);
        Assert.True(result.GoldCompleteInTopSlots);
    }

    [Fact]
    public void ADistractorBillThatBeatsTheGoldSectionInFlatSearchDoesNotDisplaceItWhenTheQuoteNamesTheGoldBill()
    {
        var retrievalCase = Case("named", "2025-01-20", "S. 5 nests nests", gold: [$"{Edition}/2@3"]);
        var bundle = Bundle(Cases([retrievalCase], distractor: true), distractor: true);
        var flat = new Bm25Index(RetrievalCorpus.Build(bundle).Passages).Rank(LexicalTerms.OfQuery(retrievalCase.Quote));

        var result = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(retrievalCase);

        Assert.StartsWith("119s7es/", flat[0], StringComparison.Ordinal);
        Assert.Equal($"{Edition}/2@3", result.Bm25PlusVote[0]);
        Assert.DoesNotContain(result.Bm25, id => id.StartsWith("119s7es/", StringComparison.Ordinal));
    }

    [Fact]
    public void ABillWithNoNumberInTheQuoteIsAnchoredByItsTitle()
    {
        var retrievalCase = Case("titled", "2025-01-20", "unique pelican lands", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        var anchors = new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase);

        Assert.Equal([new BillAnchor("119s5", BillAnchorSource.TitleMatch)], [.. anchors]);
    }

    [Fact]
    public void ABillThatTheQuoteNamesReportsNamedBillEvenWhenItsTitleDoesNotMatch()
    {
        var retrievalCase = Case("named", "2025-01-20", "S. 9 kangaroo", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        var anchors = new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase);

        Assert.Equal([new BillAnchor("119s9", BillAnchorSource.NamedBill)], [.. anchors]);
    }

    [Fact]
    public void ABillThatIsBothNamedAndTitleMatchedIsAnchoredOnceAsNamedBill()
    {
        var retrievalCase = Case("both", "2025-01-20", "S. 5 unique pelican", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        var anchors = new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase);

        Assert.Equal([new BillAnchor("119s5", BillAnchorSource.NamedBill)], [.. anchors]);
    }

    [Fact]
    public void AWordThatOnlyASummaryHoldsAnchorsNothing()
    {
        var retrievalCase = Case("summary", "2025-01-20", "never searched", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        Assert.Empty(new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase));
    }

    [Fact]
    public void ABillDatedAfterTheCutoffIsNeverAnchoredByNumberOrByTitle()
    {
        var retrievalCase = Case("early", "2025-01-09", "S. 5 unique pelican act", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        Assert.Empty(new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase));
    }

    [Fact]
    public void ACaseWithNoAnchorHasNoCandidatesAndNoFlatFallback()
    {
        var retrievalCase = Case("none", "2025-01-20", "kangaroo", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        var result = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(retrievalCase);

        Assert.Empty(result.Anchors);
        Assert.Empty(result.Bm25);
        Assert.Empty(result.Bm25PlusVote);
    }

    [Fact]
    public void TheResultCarriesTheAnchorsInTheOrderThatStageTwoSearched()
    {
        var retrievalCase = Case("order", "2025-01-20", "S. 9 unique pelican", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));

        var result = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(retrievalCase);

        Assert.Equal([new BillAnchor("119s9", BillAnchorSource.NamedBill), new BillAnchor("119s5", BillAnchorSource.TitleMatch)], [.. result.Anchors]);
        Assert.Equal([.. result.Anchors], [.. new BillAnchors(RetrievalCorpus.Build(bundle)).Find(retrievalCase)]);
        Assert.NotEmpty(result.Bm25);
        Assert.All(result.Bm25, id => Assert.Contains(RetrievalCorpus.Build(bundle).BillOf(id), result.Anchors.Select(anchor => anchor.Key)));
    }

    [Fact]
    public void TheAnchorCapKeepsTheBillsThatTheQuoteNamesBeforeTheTitleMatches()
    {
        var bills = BillTexts("119|s|1|2025-01-01|Alpha Act", "119|s|2|2025-01-01|Alpha Act", "119|s|3|2025-01-01|Alpha Act", "119|s|9|2025-01-01|Unrelated Act",
            "119|hr|44|2025-01-01|Unrelated Act");
        var retrievalCase = Case("capped", "2025-01-20", "alpha alpha S. 9 and H.R. 44 and S. 9", gold: []);
        var bundle = Bundle(Cases([retrievalCase]));
        var documents = new Dictionary<string, byte[]>(bundle.Documents) { [BillMetadataFile.Name] = bills };

        var anchors = new BillAnchors(RetrievalCorpus.Build(bundle with { Documents = documents })).Find(retrievalCase);

        Assert.Equal([new BillAnchor("119hr44", BillAnchorSource.NamedBill), new BillAnchor("119s9", BillAnchorSource.NamedBill), new BillAnchor("119s1", BillAnchorSource.TitleMatch)], [.. anchors]);
    }

    [Theory]
    [InlineData("119|s|5|2025-01-10|Title|Area")]
    [InlineData("119|xx|5|2025-01-10|Title|Area|Summary")]
    [InlineData("119|s|five|2025-01-10|Title|Area|Summary")]
    [InlineData("119|s|5|10 Jan 2025|Title|Area|Summary")]
    public void AMalformedBillRecordIsRefusedWithItsLineNumber(string line)
    {
        var bundle = Bundle(Cases([]));
        var documents = new Dictionary<string, byte[]>(bundle.Documents) { [BillMetadataFile.Name] = Bytes($"119|s|9|2025-01-10|Title|Area|Summary\n\n{line}\n") };

        var refusal = Assert.Throws<RetrievalBundleException>(() => RetrievalCorpus.Build(bundle with { Documents = documents }));

        Assert.Contains("Line 3 of", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NothingDatedAfterTheCutoffIsSearched()
    {
        var early = Case("early", "2025-01-15", "unique pelican", gold: []);
        var bundle = Bundle(Cases([early]));

        var result = new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(early);

        Assert.Empty(result.Bm25);
        Assert.Empty(result.Bm25PlusVote);
        Assert.False(result.GoldCompleteInTopSlots);
    }

    [Fact]
    public void AGoldReferenceThatIsNotEligibleAtTheCutoffIsRefused()
    {
        var tooEarly = Case("early", "2025-01-09", "unique pelican", gold: ["roll7"]);
        var bundle = Bundle(Cases([tooEarly]));

        Assert.Throws<InvalidDataException>(() => new LexicalRetrieval(RetrievalCorpus.Build(bundle), bundle.Cases).Retrieve(tooEarly));
    }

    private static RetrievalCase Case(string name, string cutoff, string quote, string[] gold) =>
        new(name, DateOnly.Parse(cutoff, System.Globalization.CultureInfo.InvariantCulture), "source.html", "label", quote, [.. gold]);

    private static RetrievalCaseSet Cases(RetrievalCase[] cases, bool distractor = false) => new([.. cases],
        distractor ? [new DatedDocument(Edition, EditionDate), new DatedDocument("119s7es", EditionDate)] : [new DatedDocument(Edition, EditionDate)],
        [new DatedDocument("roll3", new DateOnly(2025, 1, 15)), new DatedDocument("roll7", EditionDate), new DatedDocument("roll9", new DateOnly(2025, 1, 10)), new DatedDocument("roll11", new DateOnly(2025, 2, 1))]);

    private static RetrievalBundle Bundle(RetrievalCaseSet cases, bool distractor = false)
    {
        var documents = new Dictionary<string, byte[]>
        {
            [$"{Edition}.xml"] = Bytes($"""
                <bill><legis-body>
                  <section><enum>1.</enum><text>{string.Join(' ', Enumerable.Range(0, 270).Select(i => $"w{i}"))}</text></section>
                  <section><enum>2.</enum><text>unique pelican lands</text></section>
                  <section><enum>2.</enum><text>pelican nests elsewhere</text></section>
                  <section><enum></enum><text>nothing relevant</text></section>
                  <section><enum>5.</enum><text>before <quoted-block><section><enum>9.</enum><text>quoted amendment words</text></section></quoted-block></text></section>
                  <quoted-block><section><enum>77.</enum><text>outside quoted block</text></section></quoted-block>
                </legis-body></bill>
                """),
            ["roll3.xml"] = Senate("S. 5", "unrelated question"),
            ["roll7.xml"] = Senate("S. 5", "pelican amendment"),
            ["roll9.xml"] = Senate("S. 9", "pelican other bill"),
            ["roll11.xml"] = Senate("S. 5", "pelican later vote"),
            [BillMetadataFile.Name] = BillTexts("119|s|5|2025-01-10|Unique Pelican Act", "119|s|9|2025-01-10|Other Matters Act")
        };
        if (distractor)
        {
            documents["119s7es.xml"] = Bytes("<bill><legis-body><section><enum>1.</enum><text>pelican nests pelican nests pelican nests</text></section></legis-body></bill>");
            documents[BillMetadataFile.Name] = BillTexts("119|s|5|2025-01-10|Unique Pelican Act", "119|s|7|2025-01-10|Marsh Drainage Act");
        }
        return new RetrievalBundle(new string('a', 64), new string('b', 64), cases, documents);
    }

    internal static byte[] Senate(string measure, string question) => Bytes($"""
        <roll_call_vote><congress>119</congress><amendment><amendment_to_document_number>{measure}</amendment_to_document_number></amendment>
        <vote_question_text>{question}</vote_question_text><vote_document_text>text</vote_document_text><vote_result_text>Passed</vote_result_text></roll_call_vote>
        """);

    internal static byte[] BillTexts(params string[] lines) => Bytes(string.Concat(lines.Select(line => $"{line}|Policy area|A summary that is never searched.\n")));

    internal static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);
}
