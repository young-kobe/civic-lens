using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>Snapshot of statement source collection coverage for one official in one release.</summary>
public sealed record OfficialCoverageData(PublishedSourceCoverageStatus Status, int SourceCount, DateOnly? LastCapturedOn, int PublishedStatements);
