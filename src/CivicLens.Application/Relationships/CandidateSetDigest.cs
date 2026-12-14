using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CivicLens.Application.Relationships;

/// <summary>The SHA-256 of the ordered candidate ids of one retrieval case, with the method version, the corpus identity, and the case cutoff that produced them.</summary>
public static class CandidateSetDigest
{
    public const string Version = "candidate-set-v1";

    public static string Compute(string retrievalMethodVersion, string corpusIdentity, DateOnly cutoff, IEnumerable<string> orderedIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(corpusIdentity);
        var text = string.Join('|', Version, retrievalMethodVersion, corpusIdentity, cutoff.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), string.Join('\n', orderedIds));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
