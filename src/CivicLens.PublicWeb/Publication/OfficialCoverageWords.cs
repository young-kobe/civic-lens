using CivicLens.PublicWeb.Components.Ui;
using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>Plain-language labels for per-official statement source coverage.</summary>
public static class OfficialCoverageWords
{
    public const string PageTitle = "Sources we could read";

    public const string PageLede = "Statement coverage differs across officials because official websites vary in feed access and uptime. Fewer published statements do not mean an official said less.";

    public static string StatusLabel(PublishedSourceCoverageStatus status) => status switch
    {
        PublishedSourceCoverageStatus.Active => "Active",
        PublishedSourceCoverageStatus.Degraded => "Partially unavailable",
        PublishedSourceCoverageStatus.Unavailable => "Unavailable",
        PublishedSourceCoverageStatus.NoSource => "No source configured",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Coverage status is not known.")
    };

    public static string LastReadText(PublishedSourceCoverageStatus status, DateOnly? lastCapturedOn) =>
        lastCapturedOn is { } day ? Moment.Day(day) : status == PublishedSourceCoverageStatus.NoSource ? "None" : "Not yet read";

    public static string OfficialSummary(OfficialCoverageData coverage) => coverage.Status switch
    {
        PublishedSourceCoverageStatus.Active when coverage.LastCapturedOn is { } day => $"Official statement source read on {Moment.Day(day)}.",
        PublishedSourceCoverageStatus.Active => "Official statement source active.",
        PublishedSourceCoverageStatus.Degraded when coverage.LastCapturedOn is { } day => $"Official statement source partially unavailable; last read on {Moment.Day(day)}.",
        PublishedSourceCoverageStatus.Degraded => "Official statement source partially unavailable.",
        PublishedSourceCoverageStatus.Unavailable when coverage.LastCapturedOn is { } day => $"Official statement source currently unavailable; last read on {Moment.Day(day)}.",
        PublishedSourceCoverageStatus.Unavailable => "Official statement source configured, not yet read.",
        PublishedSourceCoverageStatus.NoSource => "No official statement source configured yet.",
        _ => throw new ArgumentOutOfRangeException(nameof(coverage), coverage.Status, "Coverage status is not known.")
    };
}
