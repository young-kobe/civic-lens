using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

public sealed record SourcesCoverageRowData(
    string OfficialId, string Name, PublishedOfficeKind? Kind, string? State, int? District, string? Party,
    PublishedSourceCoverageStatus Status, int SourceCount, DateOnly? LastCapturedOn, int PublishedStatements);

public sealed record SourcesCoveragePageData(
    int Release, DateOnly? PublishedOn, int ActiveCount, int DegradedCount, int UnavailableCount, int NoSourceCount,
    SourcesCoverageRowData[] Officials);
