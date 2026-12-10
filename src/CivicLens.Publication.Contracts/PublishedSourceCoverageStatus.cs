namespace CivicLens.Publication.Contracts;

/// <summary>Snapshot of statement source collection coverage for one official in one release.</summary>
public enum PublishedSourceCoverageStatus
{
    Active,
    Degraded,
    Unavailable,
    NoSource
}
