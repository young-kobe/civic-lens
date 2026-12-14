using System.Security.Cryptography;
using System.Text;
using CivicLens.Application.Relationships;

namespace CivicLens.Infrastructure.Relationships;

/// <summary>Reads a bundle folder: the files that <c>inputs.py</c> downloads, the private bill metadata file, plus <c>sources.json</c> and <c>cases.json</c> copied beside them. It checks every pinned file the
/// way <c>inputs.py check</c> does, and refuses on a missing file or any mismatch.</summary>
public sealed class FileRetrievalBundleReader : IRetrievalBundleReader
{
    private const string ManifestFile = "sources.json";
    private const string CasesFile = "cases.json";

    private const int MissingFilesShown = 5;

    public async Task<RetrievalBundle> ReadAsync(string directory, CancellationToken cancellationToken)
    {
        var manifestBytes = await ReadControlFileAsync(directory, ManifestFile, cancellationToken);
        var casesBytes = await ReadControlFileAsync(directory, CasesFile, cancellationToken);
        var sources = PinnedSources.Parse(manifestBytes);
        var cases = RetrievalCaseFile.Parse(casesBytes);
        RequireAllPresent(directory, sources);
        var needed = RequirePinned([.. cases.DocumentFiles, BillMetadataFile.Name], sources);
        var documents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var source in sources.Sources)
        {
            var keep = needed.Contains(source.Key);
            var bytes = await VerifyAsync(Path.Combine(directory, source.Key), source, cases, keep, cancellationToken);
            if (bytes is not null) documents[source.Key] = bytes;
        }
        return new RetrievalBundle(sources.ManifestDigest(), Convert.ToHexStringLower(SHA256.HashData(casesBytes)), cases, documents);
    }

    private static async Task<byte[]> ReadControlFileAsync(string directory, string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, name);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken)
            : throw new RetrievalBundleException($"The bundle folder {directory} has no {name}. Copy it from docs/connected-records/experiments/evidence-trials.");
    }

    private static void RequireAllPresent(string directory, PinnedSources sources)
    {
        var missing = sources.Sources.Where(source => !File.Exists(Path.Combine(directory, source.Key))).Select(source => source.Key).ToList();
        if (missing.Count > 0)
            throw new RetrievalBundleException($"Missing {missing.Count} pinned bundle files in {directory}: {string.Join(", ", missing.Take(MissingFilesShown))}.");
    }

    private static HashSet<string> RequirePinned(IEnumerable<string> names, PinnedSources sources)
    {
        var files = names.ToHashSet(StringComparer.Ordinal);
        var unpinned = files.Except(sources.Sources.Select(source => source.Key), StringComparer.Ordinal).ToList();
        return unpinned.Count == 0 ? files
            : throw new RetrievalBundleException($"The cases or the bill stage name files that the manifest does not pin: {string.Join(", ", unpinned)}.");
    }

    /// <summary>Checks one source as <c>inputs.py check</c> does: by its quoted paragraphs when it has a paragraph pin, otherwise by the digest of its bytes.
    /// It returns the bytes only when the caller wants to keep them.</summary>
    private static async Task<byte[]?> VerifyAsync(string path, PinnedSource source, RetrievalCaseSet cases, bool keep, CancellationToken cancellationToken)
    {
        if (source.ParagraphSha256 is { } paragraphPin)
        {
            var page = await File.ReadAllBytesAsync(path, cancellationToken);
            if (QuoteDigest(source.Key, page, cases) != paragraphPin) throw new RetrievalBundleException($"Cited paragraphs changed for {source.Key}.");
            return keep ? page : null;
        }
        var bytePin = source.PinnedDigest;
        byte[]? content = keep ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
        string digest;
        if (content is not null) digest = Convert.ToHexStringLower(SHA256.HashData(content));
        else
        {
            await using var stream = File.OpenRead(path);
            digest = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
        }
        return digest == bytePin ? content : throw new RetrievalBundleException($"Source bytes changed for {source.Key}.");
    }

    private static string QuoteDigest(string key, byte[] page, RetrievalCaseSet cases)
    {
        var paragraphs = HtmlParagraphs.Read(new UTF8Encoding(false, true).GetString(page));
        var selected = new List<string>();
        foreach (var quote in cases.Cases.Where(retrievalCase => retrievalCase.SourceFile == key).Select(retrievalCase => retrievalCase.Quote))
        {
            var matches = paragraphs.Where(paragraph => paragraph.Contains(quote, StringComparison.Ordinal)).ToList();
            if (matches.Count != 1) throw new RetrievalBundleException($"Ambiguous or missing quote in {key}.");
            selected.AddRange(matches);
        }
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', selected))));
    }
}
