using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CivicLens.Application.Relationships;

namespace CivicLens.Infrastructure.Relationships;

/// <summary>The pins of <c>sources.json</c>. A source is pinned by the SHA-256 of its bytes, or by the SHA-256 of the quoted paragraphs of a page that changes around them.</summary>
internal sealed record PinnedSources(IReadOnlyList<PinnedSource> Sources)
{
    public static PinnedSources Parse(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        return new PinnedSources([.. document.RootElement.EnumerateObject().Select(entry => new PinnedSource(entry.Name,
            ReadDigest(entry.Value, "sha256"), ReadDigest(entry.Value, "paragraph_sha256")))]);
    }

    /// <summary>The digest of the sorted lines <c>key digest</c>. It names the exact set of pinned inputs, whatever else the manifest file holds.</summary>
    public string ManifestDigest() => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Concat(
        Sources.OrderBy(source => source.Key, StringComparer.Ordinal).Select(source => $"{source.Key} {source.PinnedDigest}\n")))));

    private static string? ReadDigest(JsonElement entry, string name) => entry.TryGetProperty(name, out var value) ? value.GetString() : null;
}

internal sealed record PinnedSource(string Key, string? Sha256, string? ParagraphSha256)
{
    public string PinnedDigest => ParagraphSha256 ?? Sha256 ?? throw new RetrievalBundleException($"The manifest pins no digest for {Key}.");
}
