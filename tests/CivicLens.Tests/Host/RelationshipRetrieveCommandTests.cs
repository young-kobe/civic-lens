using System.Collections.Immutable;
using System.Text.Json;
using CivicLens.Application.Relationships;
using CivicLens.Host.Relationships;
using CivicLens.Tests.Fixtures;

namespace CivicLens.Tests.Host;

public sealed class RelationshipRetrieveCommandTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("relationship-retrieve").FullName;
    private readonly DateTimeOffset now = new(2026, 12, 10, 8, 30, 0, TimeSpan.Zero);

    private static readonly RetrievalCase OneCase = new("case", new DateOnly(2025, 1, 20), "x.html", "label", "pelican", []);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task TheCommandWritesTheRankedCandidatesWithTheMethodVersionAndTheManifestDigest()
    {
        var exit = await ExecuteAsync(["relationships", "retrieve", "--bundle", "bundle"], new StubReader(Bundle(OneCase)));

        Assert.Equal(0, exit.Code);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(directory, RelationshipRetrieveCommand.ReportDirectory)));
        Assert.EndsWith("20261210T083000Z.json", file, StringComparison.Ordinal);
        using var report = JsonDocument.Parse(File.ReadAllText(file));
        Assert.Equal(LexicalRetrieval.RetrievalMethodVersion, report.RootElement.GetProperty("retrievalMethodVersion").GetString());
        Assert.Equal(new string('a', 64), report.RootElement.GetProperty("manifestSha256").GetString());
        var retrieved = Assert.Single(report.RootElement.GetProperty("cases").EnumerateArray());
        Assert.Equal("case", retrieved.GetProperty("name").GetString());
        Assert.Equal("119s5es/1", retrieved.GetProperty("bm25")[0].GetString());
        var anchor = Assert.Single(retrieved.GetProperty("anchors").EnumerateArray());
        Assert.Equal("119s5", anchor.GetProperty("key").GetString());
        Assert.Equal("titleMatch", anchor.GetProperty("source").GetString());
        Assert.Contains(LexicalRetrieval.RetrievalMethodVersion, exit.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCoverageKeepsACaseWithNoAnchorInTheAnswerableDenominator()
    {
        RetrievalCase[] cases =
        [
            new("covered", new DateOnly(2025, 1, 20), "x.html", "label", "pelican", ["119s5es/1"]),
            new("no anchor", new DateOnly(2025, 1, 20), "x.html", "label", "walrus", ["119s5es/1"]),
            new("insufficient", new DateOnly(2025, 1, 20), "x.html", "label", "pelican", [])
        ];

        var exit = await ExecuteAsync(["relationships", "retrieve", "--bundle", "bundle"], new StubReader(Bundle(cases)));

        Assert.Equal(0, exit.Code);
        var file = Assert.Single(Directory.GetFiles(Path.Combine(directory, RelationshipRetrieveCommand.ReportDirectory)));
        using var report = JsonDocument.Parse(File.ReadAllText(file));
        var noAnchor = report.RootElement.GetProperty("cases").EnumerateArray().Single(retrieved => retrieved.GetProperty("name").GetString() == "no anchor");
        Assert.Empty(noAnchor.GetProperty("anchors").EnumerateArray());
        var coverage = report.RootElement.GetProperty("coverage");
        Assert.Equal(2, coverage.GetProperty("answerable").GetInt32());
        Assert.Equal(1, coverage.GetProperty("covered").GetInt32());
        Assert.Equal(1, coverage.GetProperty("insufficient").GetInt32());
    }

    [Fact]
    public async Task ARefusedBundleExitsWithOneAndWritesNoReport()
    {
        var exit = await ExecuteAsync(["relationships", "retrieve", "--bundle", "bundle"], new StubReader(null));

        Assert.Equal(1, exit.Code);
        Assert.Contains("Source bytes changed for x", exit.Error, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(directory));
    }

    [Theory]
    [InlineData("relationships", "retrieve")]
    [InlineData("relationships", "retrieve", "--bundle")]
    [InlineData("relationships", "retrieve", "bundle")]
    [InlineData("relationships", "retrieve", "--bundle", "a", "b")]
    public async Task TheCommandNeedsExactlyOneBundleFolder(params string[] args)
    {
        var exit = await ExecuteAsync(args, new StubReader(Bundle(OneCase)));

        Assert.Equal(2, exit.Code);
        Assert.Contains("relationships retrieve --bundle", exit.Error, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFileSystemEntries(directory));
    }

    private async Task<(int Code, string Output, string Error)> ExecuteAsync(string[] args, IRetrievalBundleReader reader)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await RelationshipRetrieveCommand.ExecuteAsync(args, new RetrieveRelationshipCandidates(reader), directory, output, error,
            new FakeClock(now), CancellationToken.None);
        return (code, output.ToString(), error.ToString());
    }

    private static RetrievalBundle Bundle(params RetrievalCase[] retrievalCases)
    {
        var cases = new RetrievalCaseSet([.. retrievalCases], [new DatedDocument("119s5es", new DateOnly(2025, 1, 20))], []);
        var xml = "<bill><section><enum>1.</enum><text>pelican</text></section></bill>"u8.ToArray();
        return new RetrievalBundle(new string('a', 64), new string('b', 64), cases, new Dictionary<string, byte[]>
        {
            ["119s5es.xml"] = xml,
            [BillMetadataFile.Name] = "119|s|5|2025-01-10|Pelican Act|Wildlife|A summary.\n"u8.ToArray()
        });
    }

    private sealed class StubReader(RetrievalBundle? bundle) : IRetrievalBundleReader
    {
        public Task<RetrievalBundle> ReadAsync(string directory, CancellationToken cancellationToken) =>
            Task.FromResult(bundle ?? throw new RetrievalBundleException("Source bytes changed for x."));
    }
}
