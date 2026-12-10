using System.Text.Json;

namespace CivicLens.Tests.Fixtures.RetrievalParity;

/// <summary>The expected values of <c>fts5-parity.json</c>. SQLite FTS5 with <c>tokenize='porter'</c> and Python's <c>HTMLParser</c> produced them once, as <c>generate.py</c> in this folder shows.</summary>
internal sealed record ParityFixture(string Provenance, List<ParityPassage> Passages, List<ParityQuery> Queries, List<List<string>> Stems, List<ParityPage> Pages)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static ParityFixture Load() => JsonSerializer.Deserialize<ParityFixture>(
        File.ReadAllText(Path.Combine(RepositoryRoot.FullName, "tests", "CivicLens.Tests", "Fixtures", "RetrievalParity", "fts5-parity.json")), Options)!;
}

internal sealed record ParityPassage(string Id, string Text);

internal sealed record ParityQuery(string Name, string Query, List<string> Ranked);

internal sealed record ParityPage(string Html, List<string> Paragraphs);
