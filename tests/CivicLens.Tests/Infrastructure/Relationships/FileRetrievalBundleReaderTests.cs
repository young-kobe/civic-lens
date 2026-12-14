using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CivicLens.Application.Relationships;
using CivicLens.Infrastructure.Relationships;

namespace CivicLens.Tests.Infrastructure.Relationships;

public sealed class FileRetrievalBundleReaderTests : IDisposable
{
    private const string Quote = "second paragraph";
    private const string Page = "<html><p>first</p><p>the second paragraph &amp; more</p></html>";
    private const string BillTexts = "119|s|5|2025-01-10|Pelican Act|Wildlife|A summary.\n";
    private const string Vote = "<roll_call_vote><congress>119</congress></roll_call_vote>";
    private readonly string directory = Directory.CreateTempSubdirectory("retrieval-bundle").FullName;

    public FileRetrievalBundleReaderTests() => WriteBundle();

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public async Task AVerifiedBundleYieldsTheCasesTheNeededFilesAndStableDigests()
    {
        var bundle = await new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None);

        Assert.Equal("roll3", Assert.Single(bundle.Cases.Votes).Key);
        Assert.Equal([BillMetadataFile.Name, "roll3.xml"], bundle.Documents.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(Encoding.UTF8.GetBytes(BillTexts), bundle.Documents[BillMetadataFile.Name]);
        Assert.Equal(Encoding.UTF8.GetBytes(Vote), bundle.Documents["roll3.xml"]);
        Assert.Equal(Hex($"extra.bin {Hex("large file")}\npage.html {ParagraphDigest()}\n{BillMetadataFile.Name} {Hex(BillTexts)}\nroll3.xml {Hex(Vote)}\n"), bundle.ManifestSha256);
        Assert.Equal(Hex(File.ReadAllBytes(Path.Combine(directory, "cases.json"))), bundle.CasesSha256);
    }

    [Fact]
    public async Task ChangedBytesAreRefusedWithTheNameOfTheFile()
    {
        File.WriteAllText(Path.Combine(directory, "extra.bin"), "tampered");

        var refusal = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        Assert.Contains("Source bytes changed for extra.bin", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChangedCitedParagraphIsRefusedButChangedTextAroundItIsNot()
    {
        File.WriteAllText(Path.Combine(directory, "page.html"), Page.Replace("<p>first</p>", "<p>first changed</p>", StringComparison.Ordinal));
        await new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None);

        File.WriteAllText(Path.Combine(directory, "page.html"), Page.Replace("more", "less", StringComparison.Ordinal));
        var refusal = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        Assert.Contains("Cited paragraphs changed for page.html", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AQuoteInTwoParagraphsOrNoneIsRefused()
    {
        File.WriteAllText(Path.Combine(directory, "page.html"), "<p>no match here</p>");

        var refusal = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        Assert.Contains("Ambiguous or missing quote in page.html", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATamperedBillMetadataFileIsRefusedAndAnUnpinnedOneToo()
    {
        File.WriteAllText(Path.Combine(directory, BillMetadataFile.Name), BillTexts.Replace("Pelican", "Eagle", StringComparison.Ordinal));
        var tampered = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        File.Delete(Path.Combine(directory, "sources.json"));
        File.WriteAllText(Path.Combine(directory, "sources.json"), JsonSerializer.Serialize(new Dictionary<string, object>()));
        var unpinned = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        Assert.Contains($"Source bytes changed for {BillMetadataFile.Name}", tampered.Message, StringComparison.Ordinal);
        Assert.Contains(BillMetadataFile.Name, unpinned.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("extra.bin", "Missing 1 pinned bundle files")]
    [InlineData("cases.json", "has no cases.json")]
    [InlineData("sources.json", "has no sources.json")]
    public async Task AMissingFileIsRefused(string name, string message)
    {
        File.Delete(Path.Combine(directory, name));

        var refusal = await Assert.ThrowsAsync<RetrievalBundleException>(() => new FileRetrievalBundleReader().ReadAsync(directory, CancellationToken.None));

        Assert.Contains(message, refusal.Message, StringComparison.Ordinal);
    }

    private void WriteBundle()
    {
        File.WriteAllText(Path.Combine(directory, "extra.bin"), "large file");
        File.WriteAllText(Path.Combine(directory, "page.html"), Page);
        File.WriteAllText(Path.Combine(directory, "roll3.xml"), Vote);
        File.WriteAllText(Path.Combine(directory, BillMetadataFile.Name), BillTexts);
        File.WriteAllText(Path.Combine(directory, "cases.json"), JsonSerializer.Serialize(new
        {
            retrieval = new[] { new object[] { "case", "2025-01-20", "page.html", "label", Quote, Array.Empty<string>() } },
            editions = new Dictionary<string, string>(),
            votes = new Dictionary<string, string> { ["roll3"] = "2025-01-15" }
        }));
        File.WriteAllText(Path.Combine(directory, "sources.json"), JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["extra.bin"] = new { url = "https://example.invalid/extra", sha256 = Hex("large file") },
            ["page.html"] = new { url = "https://example.invalid/page", paragraph_sha256 = ParagraphDigest() },
            ["roll3.xml"] = new { url = "https://example.invalid/roll3", sha256 = Hex(Vote) },
            [BillMetadataFile.Name] = new { sha256 = Hex(BillTexts) }
        }));
    }

    private static string ParagraphDigest() => Hex("the second paragraph & more");

    private static string Hex(string text) => Hex(Encoding.UTF8.GetBytes(text));

    private static string Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
