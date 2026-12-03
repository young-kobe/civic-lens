using CivicLens.Core;

namespace CivicLens.Application.Relationships;

public sealed record RelationshipPilotRunContext(string? CandidateSetDigest, string? RetrievalMethodVersion, DateTimeOffset? AsOfUtc)
{
    public const int MaximumMethodVersionLength = 64;

    public void Validate()
    {
        if (CandidateSetDigest is not null && !LowercaseHex.Is(CandidateSetDigest, 64))
            throw new ArgumentException("The candidate set digest must be a 64-character lowercase hex SHA-256.", nameof(CandidateSetDigest));
        if (RetrievalMethodVersion is not null && (string.IsNullOrWhiteSpace(RetrievalMethodVersion) || RetrievalMethodVersion.Length > MaximumMethodVersionLength))
            throw new ArgumentException("The retrieval method version must be non-empty and within 64 characters.", nameof(RetrievalMethodVersion));
    }
}
