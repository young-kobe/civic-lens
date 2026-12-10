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

    [Fact]
    public void TheFixtureCoversTiesAndNoMatchQueries()
    {
        Assert.Contains(Fixture.Queries, query => query.Ranked.Count == 0);
        Assert.Contains(Fixture.Queries, query => query.Ranked.SequenceEqual(["t/1", "t/2"]));
    }
}
