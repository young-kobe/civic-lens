using System.Collections.Immutable;
using System.Text;
using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class LexicalRetrievalTests
{
    internal const string Edition = "119s5es";
    internal static readonly DateOnly EditionDate = new(2025, 1, 20);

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
        Assert.DoesNotContain("roll9", result.Bm25PlusVote.Take(4));
        Assert.DoesNotContain("roll11", result.Bm25PlusVote);
        Assert.True(result.GoldCompleteInTopSlots);
    }

    [Fact]
    public void NothingDatedAfterTheCutoffIsSearched()
    {
        var early = Case("early", "2025-01-09", "unique pelican", gold: []);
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

    private static RetrievalCaseSet Cases(RetrievalCase[] cases) => new([.. cases], [new DatedDocument(Edition, EditionDate)],
        [new DatedDocument("roll3", new DateOnly(2025, 1, 15)), new DatedDocument("roll7", EditionDate), new DatedDocument("roll9", new DateOnly(2025, 1, 10)), new DatedDocument("roll11", new DateOnly(2025, 2, 1))]);

    internal static RetrievalBundle Bundle(RetrievalCaseSet cases)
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
            ["roll11.xml"] = Senate("S. 5", "pelican later vote")
        };
        return new RetrievalBundle(new string('a', 64), new string('b', 64), cases, documents);
    }

    internal static byte[] Senate(string measure, string question) => Bytes($"""
        <roll_call_vote><congress>119</congress><amendment><amendment_to_document_number>{measure}</amendment_to_document_number></amendment>
        <vote_question_text>{question}</vote_question_text><vote_document_text>text</vote_document_text><vote_result_text>Passed</vote_result_text></roll_call_vote>
        """);

    internal static byte[] Bytes(string xml) => Encoding.UTF8.GetBytes(xml);
}
