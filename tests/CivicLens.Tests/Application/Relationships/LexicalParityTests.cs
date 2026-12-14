using CivicLens.Application.Relationships;
using CivicLens.Tests.Fixtures.RetrievalParity;

namespace CivicLens.Tests.Application.Relationships;

/// <summary>The C# scorer must rank as SQLite FTS5 does, as the baseline's <c>lexical()</c> uses it. The expected values are committed, so no test runs Python.</summary>
public sealed class LexicalParityTests
{
    private static readonly ParityFixture Fixture = ParityFixture.Load();

    public static TheoryData<string> QueryNames() => [.. Fixture.Queries.Select(query => query.Name)];

    [Fact]
    public void EveryStemMatchesTheFts5PorterTokenizer()
    {
        var wrong = Fixture.Stems.Where(pair => string.Join(' ', LexicalTerms.OfText(pair[0])) != pair[1]).Select(pair => pair[0]).ToList();

        Assert.Empty(wrong);
        Assert.True(Fixture.Stems.Count > 100);
    }

    [Theory]
    [MemberData(nameof(QueryNames))]
    public void ARankingMatchesSqliteBm25Exactly(string name)
    {
        var query = Fixture.Queries.Single(candidate => candidate.Name == name);
        var index = new Bm25Index(Fixture.Passages.Select(passage => new RetrievalPassage(passage.Id, passage.Text)));

        var ranked = index.Rank(LexicalTerms.OfQuery(query.Query));

        Assert.Equal(query.Ranked, ranked);
    }

    // Expected values came from SQLite 3.37.2 FTS5 with tokenize='porter unicode61' (remove_diacritics=1), read through fts5vocab.
    [Theory]
    [InlineData("H\u1ed9", "h\u1ed9")]
    [InlineData("ho", "ho")]
    [InlineData("\u00e9", "e")]
    [InlineData("\u00d1and\u00fa", "nandu")]
    [InlineData("Cr\u00e8me Br\u00fbl\u00e9e", "creme brule")]
    [InlineData("e\u0301", "e")]
    [InlineData("o\u0323\u0302", "o")]
    [InlineData("\u00f1\u0303", "n")]
    [InlineData("o\u0305o", "o o")]
    [InlineData("\u01d6", "\u01d6")]
    [InlineData("\u1ec7", "\u1ec7")]
    [InlineData("\u01e3", "\u01e3")]
    [InlineData("\u0386", "\u03ac")]
    [InlineData("\u0419\u043e\u0434", "\u0439\u043e\u0434")]
    public void DiacriticsFoldAsTheFts5Unicode61TokenizerFoldsThem(string text, string expected) =>
        Assert.Equal(expected, string.Join(' ', LexicalTerms.OfText(text)));

    [Fact]
    public void TheFixtureCoversTiesAndNoMatchQueries()
    {
        Assert.Contains(Fixture.Queries, query => query.Ranked.Count == 0);
        Assert.Contains(Fixture.Queries, query => query.Ranked.SequenceEqual(["t/1", "t/2"]));
    }
}
