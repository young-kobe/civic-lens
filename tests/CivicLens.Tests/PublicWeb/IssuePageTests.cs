using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using CivicLens.Application.Analysis;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CivicLens.Tests.PublicWeb;

public sealed class IssuePageTests
{
    private const string Root = "https://civic-lens.test/";
    private static readonly IssueVoteData Vote = new(new string('a', 64), new(2026, 3, 3), PublishedChamber.Senate, "Senate passes a firearms bill", null, PublishedTextOrigin.Person, "Passed", 52, 48);
    private static readonly IssueBillData Bill = new(new string('b', 64), "H.R. 1 would set storage rules.", AiLabelWords.ModelWording, PublishedTextOrigin.Model, "hr", "Current bill line.", "Rosa DeLauro",
        "Referred to the House Committee on the Judiciary.", new(2026, 2, 1));

    private static IssuePageData Data(IssueLineUpData? lineUp = null, IssueVoteData[]? votes = null, IssueBillData[]? bills = null) =>
        new(7, "firearms", "Firearms", "Federal firearms law and regulation.", ["Background checks"], ["Crime statements"], 119, 3, 2, 186, votes ?? [Vote], bills ?? [Bill], lineUp);

    [Fact]
    public async Task EachRecordRowLabelIsDrawnByAiLabel()
    {
        AiLabelAssert.DrawnByAiLabel((await RenderAsync(Data())).QuerySelector("#bills")!, AiLabelWords.ModelWording);
        AiLabelAssert.DrawnByAiLabel((await RenderAsync(Data(bills: [Bill with { Label = AiLabelWords.CodeWording, TextOrigin = PublishedTextOrigin.Code }]))).QuerySelector("#bills")!, AiLabelWords.CodeWording);
    }

    [Fact]
    public async Task TheCountLineNamesTheWhatTheTagAndTheReleaseAndTheTagCaveatFollowsIt()
    {
        var page = await RenderAsync(Data());

        Assert.Equal("This release holds 3 substantive roll call votes and 186 bills and resolutions tagged Firearms in the 119th Congress.", page.QuerySelector("[data-issue-counts]")!.TextContent);
        Assert.Contains(PublishedWording.IssueTagCaveat, page.QuerySelector(".issue-hero")!.TextContent);
    }

    [Fact]
    public async Task EveryBillCountNamesBillsAndResolutionsWithOneNounRule()
    {
        var lineUp = new IssueLineUpData(119, 3, [new("Democrat", 2), new("Republican", 1)], 0);
        var page = await RenderAsync(Data(lineUp: lineUp, bills: [Bill]) with { BillCount = 5 });

        Assert.Contains("The 1 newest of 5.", page.QuerySelector("#bills")!.TextContent);
        Assert.Contains("3 bills and resolutions tagged Firearms", page.QuerySelector("#parties")!.TextContent);
        Assert.Equal(["2 Democrat sponsor", "1 Republican sponsor"], page.QuerySelectorAll("#parties .party-bar-legend li").Select(row => Compact(row.TextContent)));
    }

    [Fact]
    public async Task EachListedSectionLinksItsFullListFilteredByTheIssueAndAnEmptySectionHasNoLink()
    {
        var page = await RenderAsync(Data() with { BillCount = 1234 });

        var votes = Assert.Single(page.QuerySelectorAll("#votes a[href*='?issue=']"));
        Assert.Equal((Root + "votes.html?issue=firearms", "See all roll call votes tagged Firearms"), (votes.GetAttribute("href"), votes.TextContent));
        Assert.Equal("See all roll call votes tagged Firearms, of every kind and Congress, newest first.", votes.ParentElement!.TextContent);
        var bills = Assert.Single(page.QuerySelectorAll("#bills a[href*='?issue=']"));
        Assert.Equal((Root + "bills.html?issue=firearms", "See all 1,234 bills"), (bills.GetAttribute("href"), bills.TextContent));
        Assert.Equal("See all 1,234 bills, newest first.", bills.ParentElement!.TextContent);

        var empty = await RenderAsync(Data(votes: [], bills: []));
        Assert.Empty(empty.QuerySelectorAll("a[href*='?issue=']"));
    }

    private static string Compact(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [Fact]
    public async Task OneVoteAndOneBillUseTheSingularNouns()
    {
        var page = await RenderAsync(Data() with { SubstantiveVotes = 1, BillCount = 1 });

        Assert.Equal("This release holds 1 substantive roll call vote and 1 bill or resolution tagged Firearms in the 119th Congress.", page.QuerySelector("[data-issue-counts]")!.TextContent);
    }

    [Fact]
    public async Task TheScopePanelListsWhatTheTagIncludesAndExcludesAndEachCardIsAbsentWhenItsListIsEmpty()
    {
        var both = await RenderAsync(Data());
        var onlyIncludes = await RenderAsync(Data() with { Excludes = [] });
        var none = await RenderAsync(Data() with { Includes = [], Excludes = [] });

        Assert.True(ListPageRender.Precedes(both.QuerySelector(".issue-tabs")!, both.QuerySelector(".issue-scope")!));
        Assert.Equal([PublishedWording.IssueIncludesLabel, PublishedWording.IssueExcludesLabel], both.QuerySelectorAll(".issue-scope-card h2").Select(heading => heading.TextContent));
        Assert.Equal(["Background checks"], both.QuerySelectorAll(".issue-scope-card:first-child li").Select(item => item.TextContent));
        Assert.Equal([PublishedWording.IssueIncludesLabel], onlyIncludes.QuerySelectorAll(".issue-scope-card h2").Select(heading => heading.TextContent));
        Assert.Null(none.QuerySelector(".issue-scope"));
    }

    [Fact]
    public async Task TheSplitVoteLineCountsTheSplitVotesOfTheSubstantiveVotesAndIsAbsentWithNoVotes()
    {
        var page = await RenderAsync(Data());
        var none = await RenderAsync(Data() with { SubstantiveVotes = 0, SplitVotes = 0, Votes = [] });

        Assert.StartsWith("2 of those 3 votes were split votes", page.QuerySelector("[data-issue-split]")!.TextContent);
        Assert.Null(none.QuerySelector("[data-issue-split]"));
    }

    [Theory]
    [InlineData(1, 3, "1 of those 3 votes was a split vote.")]
    [InlineData(2, 3, "2 of those 3 votes were split votes.")]
    [InlineData(0, 3, "0 of those 3 votes were split votes.")]
    [InlineData(1, 1, "1 of that 1 vote was a split vote.")]
    public async Task TheSplitVoteLineUsesTheSingularOnlyForOneSplitVote(int split, int substantive, string expected)
    {
        var page = await RenderAsync(Data() with { SplitVotes = split, SubstantiveVotes = substantive });

        Assert.StartsWith(expected.TrimEnd('.'), page.QuerySelector("[data-issue-split]")!.TextContent);
    }

    [Fact]
    public async Task AReleaseWithNoCongressShowsNoCountLineBecauseTheTimeFrameIsUnknown()
    {
        var page = await RenderAsync(Data() with { Congress = null });

        Assert.Null(page.QuerySelector("[data-issue-counts]"));
        Assert.Null(page.QuerySelector("[data-issue-split]"));
    }

    [Fact]
    public async Task TheSectionTabsLinkTheSectionsAndTheTagsLinkGoesToTheMethodPage()
    {
        var withParties = await RenderAsync(Data(new IssueLineUpData(119, 1, [new("Democrat", 1)], 0)));
        var without = await RenderAsync(Data());

        Assert.Equal(["#your-members", "#votes", "#bills", "#parties"], withParties.QuerySelectorAll(".issue-tabs a").Select(link => link.GetAttribute("href")));
        Assert.Equal(["#your-members", "#votes", "#bills"], without.QuerySelectorAll(".issue-tabs a").Select(link => link.GetAttribute("href")));
        Assert.Null(without.QuerySelector(".issue-tabs [aria-current]"));
        Assert.Equal(Root + "method.html#issue-tags", without.QuerySelector(".issue-hero .small a")!.GetAttribute("href"));
    }

    [Fact]
    public async Task TheVoteSectionKeepsTheCaveatThatARollCallConcernsItsQuestionNotTheWholeIssue()
    {
        var page = await RenderAsync(Data());

        Assert.Equal("Each vote below is about its own question, not about the whole issue. A vote does not show a position on the issue.", page.QuerySelector("#votes .issue-note")!.TextContent);
        Assert.Contains("52 Yes", page.QuerySelector("#votes .record-counts")!.TextContent);
    }

    [Fact]
    public async Task ModelVoteHeadlinesShareFirstUseWithTheManualSplitVoteTermAndWrittenHeadlinesStayPlain()
    {
        var model = Vote with { Headline = "Split vote on an Amendment", TextOrigin = PublishedTextOrigin.Model };
        var code = Vote with { RecordId = new string('c', 64), Headline = "Cloture", TextOrigin = PublishedTextOrigin.Code };
        var person = Vote with { RecordId = new string('d', 64), Headline = "Nomination" };
        var page = await RenderAsync(Data(votes: [model, code, person], bills: [Bill with { Headline = "Amendment" }]));

        var split = Assert.Single(page.QuerySelectorAll("[data-issue-split] button.term"));
        Assert.Equal(Glossary.Term("split-vote").PopoverId, split.GetAttribute("popovertarget"));
        var rows = page.QuerySelectorAll("#votes .record-row");
        var explain = Assert.Single(rows[0].QuerySelectorAll("button.term"));
        Assert.Equal("Explain Amendment", explain.TextContent);
        Assert.Same(explain, rows[0].QuerySelector("div > a")!.NextElementSibling);
        Assert.All(rows.Skip(1), row => Assert.Empty(row.QuerySelectorAll("button.term")));
        Assert.Empty(page.QuerySelectorAll("#bills .record-row button.term"));
    }

    [Fact]
    public async Task ABillKeepsItsPublicAiLabelAsAChipAfterTheLinkAndTheSourceOfItsBillLine()
    {
        var page = await RenderAsync(Data());
        var row = page.QuerySelector("#bills .record-row")!;

        Assert.Null(row.QuerySelector("a .ai-label"));
        AiLabelAssert.IsChip(row.QuerySelector(".ai-label")!, AiLabelWords.ModelChip, AiLabelWords.ModelWording);
        Assert.Contains("Current bill line.", row.QuerySelector(".bill-line")!.TextContent);
        Assert.Contains(PublishedWording.BillLineSource, row.TextContent);
    }

    [Fact]
    public async Task ABillRowShowsTheLatestOfficialActionLineOfTheBillListAndNoSponsorshipDateAndABillWithNoStoredStatusShowsNoDate()
    {
        var undated = Bill with { RecordId = new string('c', 64), LatestActionText = null, LatestActionDate = null };
        var page = await RenderAsync(Data(bills: [Bill, undated]));

        var rows = page.QuerySelectorAll("#bills .record-row");
        Assert.Contains("Latest official action 1 Feb 2026: In committee: sent to the House Committee on the Judiciary.", rows[0].TextContent);
        Assert.DoesNotContain("Latest official action", rows[1].TextContent);
        Assert.DoesNotContain("sponsorship", page.QuerySelector("#bills")!.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Null(page.QuerySelector("#bills .issue-note"));
    }

    [Fact]
    public async Task TheDefinitionOfTheIssueFollowsItsNameAndIsAbsentWhenTheIssueHasNone()
    {
        var with = await RenderAsync(Data());
        var without = await RenderAsync(Data() with { Definition = null });

        Assert.Equal("Federal firearms law and regulation.", with.QuerySelector(".issue-hero h1 + .issue-definition")!.TextContent);
        Assert.Null(without.QuerySelector(".issue-definition"));
    }

    [Fact]
    public async Task AVoteWithNoMemberListCountsShowsItsResultAndNoZeroTally()
    {
        var page = await RenderAsync(Data(votes: [Vote with { Yea = null, Nay = null }]));
        var counts = page.QuerySelector("#votes .record-counts")!;

        Assert.Equal("Passed", counts.TextContent);
        Assert.Empty(counts.QuerySelectorAll("b"));
    }

    [Fact]
    public async Task ARowWithoutALabelShowsNoLabel()
    {
        var page = await RenderAsync(Data(bills: [Bill with { Label = null, BillLine = null, Sponsor = null }]));

        Assert.Equal(2, page.QuerySelectorAll("#bills .record-row a > span").Length);
        Assert.DoesNotContain(AiLabelWords.ModelWording, page.QuerySelector("#bills")!.TextContent);
        Assert.Null(page.QuerySelector("#bills .bill-line"));
    }

    [Fact]
    public async Task NoLineUpAndAnEmptyLineUpRenderNoPartySectionSoNoZeroShows()
    {
        Assert.Null((await RenderAsync(Data(null))).QuerySelector("#parties"));
        Assert.Null((await RenderAsync(Data(new IssueLineUpData(119, 0, [], 0)))).QuerySelector("#parties"));
    }

    [Fact]
    public async Task TheLineUpListsEachPartyAndTheUnknownCountOnlyWhenItIsAboveZero()
    {
        var parties = new IssueLineUpPartyData[] { new("Republican", 3), new("Democrat", 1) };
        var with = await RenderAsync(Data(new IssueLineUpData(119, 5, parties, 1)));
        var without = await RenderAsync(Data(new IssueLineUpData(119, 4, parties, 0)));

        Assert.Contains("5 bills and resolutions tagged Firearms in the 119th Congress", with.QuerySelector("#parties")!.TextContent);
        Assert.Equal(3, with.QuerySelectorAll("#parties .party-bar-legend li").Length);
        Assert.Equal(2, without.QuerySelectorAll("#parties .party-bar-legend li").Length);
        Assert.Equal("1 Sponsor party not known", Compact(with.QuerySelectorAll("#parties .party-bar-legend li")[2].TextContent));
    }

    [Fact]
    public async Task TheMembersSlotExistsOnlyWhenABrowserApiIsConfiguredAndTheHomePromptStaysForEveryReader()
    {
        var withApi = await RenderAsync(Data(), "https://api.civic-lens.test");
        var withoutApi = await RenderAsync(Data());

        Assert.Equal("firearms", withApi.QuerySelector("[data-issue-members]")!.GetAttribute("data-issue-members"));
        Assert.Equal(["7", "119"], [withApi.QuerySelector("[data-issue-members]")!.GetAttribute("data-release")!, withApi.QuerySelector("[data-issue-members]")!.GetAttribute("data-congress")!]);
        Assert.Null(withoutApi.QuerySelector("[data-issue-members]"));
        Assert.Equal(Root + "index.html#zip-results", withoutApi.QuerySelector("[data-issue-members-prompt] a")!.GetAttribute("href"));
    }

    [Fact]
    public async Task TheHeroNamesTheKindAboveTheTitleAsTheMockupDoes()
    {
        var page = await RenderAsync(Data());

        Assert.Equal("Issue", page.QuerySelector(".issue-hero > .issue-eyebrow")!.TextContent);
        Assert.Equal("Firearms", page.QuerySelector(".issue-eyebrow + h1")!.TextContent);
    }

    [Fact]
    public async Task TheLineUpIsOnePartyBarWhoseSegmentsAddUpToTheBillCount()
    {
        var lineUp = new IssueLineUpData(119, 6, [new("Republican", 3), new("Democrat", 2)], 1);
        var page = await RenderAsync(Data(lineUp: lineUp));

        var bar = Assert.Single(page.QuerySelectorAll("#parties .party-bar"));
        Assert.Equal(["democrat", "republican", "quiet"], bar.QuerySelectorAll("svg.party-bar-chart rect.party-bar-fill").Select(rect => rect.GetAttribute("data-tone")));
        Assert.Equal(["solid", "stripes", "open"], bar.QuerySelectorAll("svg.party-bar-chart rect.party-bar-fill").Select(rect => rect.GetAttribute("data-fill")));
    }

    [Fact]
    public async Task TheBreadcrumbTrailRunsHomeIssuesThenTheIssueName()
    {
        var page = await RenderAsync(Data());

        Assert.Equal("Firearms", page.QuerySelector(".public-breadcrumbs [aria-current]")!.TextContent.Trim());
        Assert.Contains("Issues", page.QuerySelector(".public-breadcrumbs")!.TextContent);
    }

    [Fact]
    public async Task TheIssuePagePassagesReadAtOrBelowTheSharedGradeLimit()
    {
        var page = await RenderAsync(Data(new IssueLineUpData(119, 5, [new("Republican", 3), new("Democrat", 1)], 1)));

        foreach (var selector in new[] { "[data-issue-counts]", ".issue-hero .small", "#votes .issue-note", "#parties > p" })
        {
            var passage = page.QuerySelector(selector)!;
            var grade = PassageGrade(passage);
            Assert.True(grade <= AiTextRules.MaximumGrade, $"{selector} reads at grade {ReadingGrade.Format(grade)}.");
        }
    }

    private static double PassageGrade(IElement passage) => ReadingGrade.Of(passage.TextContent);

    private static Task<IDocument> RenderAsync(IssuePageData data, string? browserApiUrl = null) =>
        ListPageRender.RenderPageAsync<IssuePage>(new Dictionary<string, object?>
        {
            [nameof(IssuePage.Data)] = data,
            [nameof(IssuePage.RootPath)] = Root,
            [nameof(IssuePage.BrowserApiUrl)] = browserApiUrl
        });

}
