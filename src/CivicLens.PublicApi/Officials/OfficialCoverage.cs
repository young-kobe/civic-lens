using CivicLens.Publication.Contracts;

namespace CivicLens.PublicApi.Officials;

public sealed record OfficialCoverage(PublishedSourceCoverageStatus Status, int SourceCount, DateOnly? LastCapturedOn, int PublishedStatements);
