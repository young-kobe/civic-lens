using CivicLens.Publication.Contracts;

namespace CivicLens.Infrastructure.Publication.Persistence;

internal sealed class ReleaseOfficialCoverageRow
{
    public int ReleaseNumber { get; set; }
    public string OfficialId { get; set; } = string.Empty;
    public PublishedSourceCoverageStatus Status { get; set; }
    public int SourceCount { get; set; }
    public DateOnly? LastCapturedOn { get; set; }
    public int PublishedStatements { get; set; }
}
