using CivicLens.Application.Collection;
using CivicLens.Application.Publication;
using CivicLens.Collection.Contracts;
using CivicLens.Publication.Contracts;

namespace CivicLens.Tests.Application.Publication;

public sealed class OfficialSourceCoveragePolicyTests
{
    [Theory]
    [InlineData(0, false, false, PublishedSourceCoverageStatus.NoSource)]
    [InlineData(0, true, false, PublishedSourceCoverageStatus.NoSource)]
    [InlineData(1, false, false, PublishedSourceCoverageStatus.Unavailable)]
    [InlineData(1, false, true, PublishedSourceCoverageStatus.Unavailable)]
    [InlineData(1, true, false, PublishedSourceCoverageStatus.Active)]
    [InlineData(2, true, true, PublishedSourceCoverageStatus.Degraded)]
    public void EvaluateClassifiesEveryCombinationOfSourceCountAndAttemptHistory(int sourceCount, bool recentSuccess, bool latestFailure,
        PublishedSourceCoverageStatus expected) =>
        Assert.Equal(expected, OfficialSourceCoveragePolicy.Evaluate(sourceCount, recentSuccess, latestFailure));

    [Fact]
    public void StatementSourcesOfIncludesEnabledNonApiSourcesCoveringTheOfficialOnThePublishDate()
    {
        var config = new CollectionConfiguration
        {
            People =
            [
                new() { Id = "warren", Name = "Elizabeth Warren" },
                new() { Id = "markey", Name = "Edward J. Markey" }
            ],
            Sources =
            [
                new()
                {
                    Id = "warren-rss",
                    Url = "https://www.warren.senate.gov/rss",
                    AllowedOrigin = "https://www.warren.senate.gov",
                    AllowedPathPrefix = "/",
                    Mode = CollectionMode.Feed,
                    OfficeOf = "warren",
                    Coverage = [new() { PersonId = "warren", StartsOn = new DateOnly(2025, 1, 1) }]
                },
                new()
                {
                    Id = "warren-disabled",
                    Url = "https://www.warren.senate.gov/old",
                    AllowedOrigin = "https://www.warren.senate.gov",
                    AllowedPathPrefix = "/",
                    Enabled = false,
                    OfficeOf = "warren",
                    Coverage = [new() { PersonId = "warren" }]
                },
                new()
                {
                    Id = "markey-ended",
                    Url = "https://www.markey.senate.gov/old",
                    AllowedOrigin = "https://www.markey.senate.gov",
                    AllowedPathPrefix = "/",
                    OfficeOf = "markey",
                    Coverage = [new() { PersonId = "markey", EndsBefore = new DateOnly(2026, 1, 1) }]
                },
                new()
                {
                    Id = "congress-api",
                    Url = "https://api.congress.gov/v3/bill",
                    AllowedOrigin = "https://api.congress.gov",
                    AllowedPathPrefix = "/v3/",
                    Mode = CollectionMode.Api,
                    ApiParser = ApiParser.CongressBillList,
                    MinimumCongress = 119,
                    BackfillFrom = new DateOnly(2025, 1, 3)
                }
            ]
        };

        var map = OfficialSourceCoveragePolicy.StatementSourcesOf(config, new DateOnly(2026, 6, 1));

        Assert.Equal<OfficialStatementSource>([new("warren-rss", "https://www.warren.senate.gov/rss")], map["warren"]);
        Assert.False(map.ContainsKey("markey"));
    }
}
