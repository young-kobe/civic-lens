using CivicLens.Publication.Contracts;
using CivicLens.PublicWeb.Publication;

namespace CivicLens.Tests.PublicWeb;

public sealed class SourcesCoveragePageTests
{
    [Fact]
    public void WordsExplainEveryCoverageStatusClearly()
    {
        var day = new DateOnly(2026, 11, 20);
        Assert.Contains("20 Nov 2026", OfficialCoverageWords.OfficialSummary(new(PublishedSourceCoverageStatus.Active, 1, day, 5)));
        Assert.Contains("partially unavailable", OfficialCoverageWords.OfficialSummary(new(PublishedSourceCoverageStatus.Degraded, 2, day, 3)));
        Assert.Contains("currently unavailable", OfficialCoverageWords.OfficialSummary(new(PublishedSourceCoverageStatus.Unavailable, 1, day, 0)));
        Assert.Contains("not yet read", OfficialCoverageWords.OfficialSummary(new(PublishedSourceCoverageStatus.Unavailable, 1, null, 0)));
        Assert.Contains("No official statement source configured", OfficialCoverageWords.OfficialSummary(new(PublishedSourceCoverageStatus.NoSource, 0, null, 0)));
    }

    [Fact]
    public async Task SourcesPageShowsEmptyStateWhenNoCoverageRowsExist()
    {
        var data = new SourcesCoveragePageData(10, new DateOnly(2026, 11, 20), 0, 0, 0, 0, []);

        var page = await ListPageRender.RenderAsync<SourcesCoveragePage>(data, "Data");

        Assert.Contains("No coverage snapshot yet", page.Body!.TextContent);
    }

    [Fact]
    public async Task SourcesPageShowsSummaryCountsAndOfficialTable()
    {
        var data = new SourcesCoveragePageData(10, new DateOnly(2026, 11, 20), 1, 0, 0, 1,
        [
            new("warren", "Elizabeth Warren", PublishedOfficeKind.Senator, "MA", null, "Democrat",
                PublishedSourceCoverageStatus.Active, 1, new DateOnly(2026, 11, 19), 12),
            new("markey", "Edward J. Markey", PublishedOfficeKind.Senator, "MA", null, "Democrat",
                PublishedSourceCoverageStatus.NoSource, 0, null, 0)
        ]);

        var page = await ListPageRender.RenderAsync<SourcesCoveragePage>(data, "Data");
        var html = page.DocumentElement.OuterHtml;

        Assert.Contains("Elizabeth Warren", html);
        Assert.Contains("19 Nov 2026", html);
        Assert.Contains("No source configured", html);
        Assert.Contains("officials/warren.html", html);
    }

    [Fact]
    public async Task OfficialProfileShowsCoverageNoteWhenPresentAndLinksSourcesPage()
    {
        var data = new OfficialPageData(10, "warren", "Elizabeth Warren", PublishedOfficeKind.Senator, "sen", "MA", null, "Democrat", null, null, null)
        {
            Coverage = new(PublishedSourceCoverageStatus.Active, 1, new DateOnly(2026, 11, 19), 4)
        };

        var page = await ListPageRender.RenderAsync<OfficialProfilePage>(data, "Data");
        var html = page.DocumentElement.OuterHtml;

        Assert.Contains("Official statement source read on 19 Nov 2026.", html);
        Assert.Contains("sources.html", html);
    }
}
