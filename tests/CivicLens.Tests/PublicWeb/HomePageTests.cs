using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;
using CivicLens.Tests.Fixtures;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CivicLens.Tests.PublicWeb;

public sealed class HomePageTests
{
    private const string Root = "https://civic-lens.test/";
    private static readonly HomeFeaturedVoteData Featured = new(new string('a', 64), new(2026, 3, 3),
        PublishedChamber.House, "Published headline", null, "Published summary", PublishedTextOrigin.Model,
        "Passed", 216, 214, "Current bill line.", PublishedWording.BillLineSource);

    [Fact]
    public async Task TheSkipLinkReachesTheMainLandmarkContainingTheHeadingAndLookup()
    {
        var page = await RenderAsync(new(7, Featured, [], null), "https://api.civic-lens.test");
        var main = Assert.Single(page.QuerySelectorAll("main"));

        Assert.Equal("#" + main.Id, page.QuerySelector("a.skip")!.GetAttribute("href"));
        Assert.Equal("-1", main.GetAttribute("tabindex"));
        Assert.NotNull(main.QuerySelector("h1"));
        Assert.NotNull(main.QuerySelector("input[name=zip]"));
    }

    [Fact]
    public async Task TheHeroHasNoCompareLinkBecauseTheZipResultsCompareTheMembersWhileZipLookupUsesTheApiOrigin()
    {
        var page = await RenderAsync(new(7, Featured, [], null), "https://api.civic-lens.test");

        Assert.DoesNotContain(page.QuerySelectorAll("a"), link => link.GetAttribute("href")!.Contains("compare", StringComparison.Ordinal));
        Assert.Equal("https://api.civic-lens.test", page.QuerySelector("[data-zip-api]")!.GetAttribute("data-zip-api"));
    }

    [Fact]
    public async Task UnknownTotalsStayAbsentButThePublishedResultRemainsVisible()
    {
        var page = await RenderAsync(new(7, Featured with { Yea = null, Nay = null }, [], null));

        Assert.Null(page.QuerySelector(".home-featured .record-counts"));
        Assert.Equal("Passed", page.QuerySelector(".home-featured-result")!.TextContent);
        Assert.Contains("Current bill line. " + PublishedWording.BillLineSource, page.QuerySelector(".home-featured")!.TextContent);
    }

    [Theory]
    [InlineData(PublishedTextOrigin.Model, AiLabelWords.ModelWording)]
    [InlineData(PublishedTextOrigin.Code, AiLabelWords.CodeWording)]
    [InlineData(PublishedTextOrigin.Person, null)]
    public async Task TheSummaryKeepsItsPublishedOriginAndEscapesStoredText(PublishedTextOrigin origin, string? wording)
    {
        const string text = "A bill changed the bill. <script>private()</script>";
        const string billLine = "The committee considered the proposal.";
        const string headline = "Cloture vote";
        var page = await RenderAsync(new(7, Featured with { TextOrigin = origin, Headline = headline, Label = wording, Summary = text, BillLine = billLine }, [], null));
        var summary = page.QuerySelector(".home-featured-summary, .home-featured .ai-summary")!;
        var paragraph = summary.QuerySelector("p");

        Assert.Null(summary.QuerySelector("script"));
        // Code text repeats the headline, so the card shows only its label.
        Assert.Equal(origin == PublishedTextOrigin.Code ? null : text, paragraph?.ShownText());
        Assert.Equal(origin == PublishedTextOrigin.Model ? "bill" : null, paragraph?.QuerySelector("button.term")?.TextContent);
        Assert.Equal(origin == PublishedTextOrigin.Model ? 1 : 0, summary.QuerySelectorAll("[popover]").Length);
        var about = summary.NextElementSibling!;
        Assert.Equal(billLine + " " + PublishedWording.BillLineSource, about.TextContent.Trim());
        Assert.Empty(about.QuerySelectorAll("button.term, [popover]"));
        var label = summary.QuerySelector(".ai-label");
        Assert.Equal(wording, label is null ? null : AiLabelAssert.FullText(label));
        if (label is not null)
            AiLabelAssert.IsChip(label, origin == PublishedTextOrigin.Code ? AiLabelWords.CodeChip : AiLabelWords.ModelChip, wording!);
        Assert.Equal(origin == PublishedTextOrigin.Model, summary.ClassList.Contains("ai-summary-ai"));
        var heading = page.QuerySelector(".home-featured h2")!;
        Assert.Equal(headline, heading.QuerySelector("a")!.TextContent);
        Assert.Equal(origin == PublishedTextOrigin.Model ? "Explain Cloture" : null, page.QuerySelector("#home-featured-title + button.term-control")?.TextContent);
        var descriptionId = heading.GetAttribute("aria-describedby");
        if (wording is null)
            Assert.Null(descriptionId);
        else
            Assert.Same(label, Assert.Single(page.QuerySelectorAll("#" + descriptionId)));
    }

    [Fact]
    public async Task TheFeaturedModelSummaryExplainsSubstantiveVoteBeforeTheRecentHeading()
    {
        const string text = "A substantive vote changed the bill.";
        var page = await RenderAsync(new(7, Featured with { Summary = text }, RecentVotes(PublishedVoteAlignment.Split), null));
        var summary = page.QuerySelector(".home-featured .ai-summary p")!;
        var heading = page.QuerySelector("#home-recent-title")!;

        Assert.Equal(text, summary.ShownText());
        Assert.Equal("substantive vote", summary.QuerySelector("button[popovertarget=term-substantive-vote]")?.TextContent);
        Assert.Single(page.QuerySelectorAll("#term-substantive-vote"));
        Assert.Equal("Four recent substantive votes", heading.ShownText());
        Assert.Empty(heading.QuerySelectorAll("button.term, [popover]"));
    }

    [Theory]
    [InlineData(PublishedTextOrigin.Model)]
    [InlineData(PublishedTextOrigin.Person)]
    public async Task LinkedHeadlinesKeepTheirExactTextAndShareFirstUseWithTheSummaryAndManualTerms(PublishedTextOrigin briefOrigin)
    {
        const string featuredHeadline = "Café & <i>Substantive vote</i>";
        const string briefHeadline = "Cloture & <i>éRelease</i>";
        const string recentHeadline = "A bill, cloture & <i>Amendment</i>";
        var brief = new HomeBriefData(new string('f', 64), briefHeadline, null, briefOrigin);
        var featured = Featured with { Headline = featuredHeadline, Summary = "A substantive vote changed the bill." };
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        votes[0] = votes[0] with { Headline = "Amendment", TextOrigin = PublishedTextOrigin.Code };
        votes[1] = votes[1] with { Headline = "Amendment", TextOrigin = PublishedTextOrigin.Person };
        votes[2] = votes[2] with { Headline = recentHeadline, TextOrigin = PublishedTextOrigin.Model };

        var page = await RenderAsync(new(7, featured, votes, brief));

        var heading = page.QuerySelector("#home-featured-title")!;
        var briefLine = page.QuerySelector(".home-brief-line")!;
        var rows = page.QuerySelectorAll(".home-votes .record-row");
        foreach (var (link, text, recordId) in new[]
        {
            (heading.QuerySelector("a")!, featuredHeadline, featured.RecordId),
            (briefLine.QuerySelector("a")!, briefHeadline, brief.RecordId),
            (rows[2].QuerySelector("a")!, recentHeadline, votes[2].RecordId)
        })
        {
            Assert.Equal(text, link.QuerySelector("span")?.TextContent ?? link.TextContent);
            Assert.Equal(Root + PublicationProtocol.RecordPagePath(recordId), link.GetAttribute("href"));
            Assert.Empty(link.QuerySelectorAll("button, [popover], i"));
        }

        Assert.Equal("Explain Substantive vote", page.QuerySelector("#home-featured-title + button.term-control")!.TextContent);
        Assert.Single(page.QuerySelectorAll("button[popovertarget=term-substantive-vote]"));
        Assert.Equal("bill", page.QuerySelector(".home-featured .ai-summary p button[popovertarget=term-bill]")!.TextContent);
        Assert.Single(page.QuerySelectorAll("button[popovertarget=term-bill]"));
        Assert.Empty(page.QuerySelectorAll("#home-recent-title button"));
        Assert.Equal("Four recent substantive votes", page.QuerySelector("#home-recent-title")!.TextContent);
        Assert.Empty(rows[0].QuerySelectorAll("button.term"));
        Assert.Empty(rows[1].QuerySelectorAll("button.term"));
        Assert.Equal("Explain Amendment", rows[2].QuerySelector("button[popovertarget=term-amendment]")!.TextContent);
        Assert.Single(page.QuerySelectorAll("button[popovertarget=term-cloture]"));
        Assert.Equal(briefOrigin == PublishedTextOrigin.Model, briefLine.QuerySelector("a + button[popovertarget=term-cloture]") is not null);
        Assert.Equal(briefOrigin == PublishedTextOrigin.Person, rows[2].QuerySelector("button[popovertarget=term-cloture]") is not null);
        Assert.Null(page.QuerySelector("button[popovertarget=term-release]"));
    }

    [Fact]
    public async Task EmptyOptionalSectionsAreOmittedAndABriefIsOneLinkedLine()
    {
        var empty = await RenderAsync(new(7, null, [], null));
        Assert.Null(empty.QuerySelector(".home-featured"));
        Assert.Null(empty.QuerySelector(".home-votes"));
        Assert.Null(empty.QuerySelector(".home-brief-line"));

        var id = new string('b', 64);
        var brief = await RenderAsync(new(7, null, [], new(id, "Published brief", null, PublishedTextOrigin.Person)));
        var line = brief.QuerySelector(".home-brief-line")!;
        Assert.Contains("This week:", line.TextContent);
        Assert.Equal(Root + PublicationProtocol.RecordPagePath(id), line.QuerySelector("a")!.GetAttribute("href"));
    }

    [Theory]
    [InlineData(12, 7, "12 substantive votes", "7 bills")]
    [InlineData(1, 1, "1 substantive vote", "1 bill")]
    [InlineData(1234, 12345, "1,234 substantive votes", "12,345 bills")]
    public async Task IssueTilesKeepTheCountsAndCongressOfTheRelease(int substantiveVotes, int bills, string voteCount, string billCount)
    {
        var issue = new IssuesIndexItemData("health", "Health", 119, substantiveVotes, bills);
        var page = await RenderAsync(new(7, null, [], null) { Issues = [issue] });

        var issueCard = Assert.Single(page.QuerySelectorAll(".home-issue-list li"));
        var issueLink = Assert.Single(issueCard.QuerySelectorAll("a.home-issue-tile"));
        Assert.Equal(Root + PublicationProtocol.IssuePagePath("health", 1), issueLink.GetAttribute("href"));
        Assert.Contains(voteCount, issueLink.TextContent);
        Assert.Contains(billCount, issueLink.TextContent);
        Assert.DoesNotContain("Congress", issueLink.TextContent);
        Assert.Equal("Each tile counts the substantive votes and the bills tagged with the issue in the 119th Congress.", page.QuerySelector(".home-issues .home-section-lede")!.TextContent);
    }

    [Fact]
    public async Task IssueTilesOfDifferentCongressesNameTheirOwnCongressAndTheListNamesNone()
    {
        var page = await RenderAsync(new(7, null, [], null)
        {
            Issues = [new("health", "Health", 119, 0, 3), new("tax", "Taxes", 118, 2, 4), new("guns", "Firearms", null, null, null)]
        });

        Assert.Equal(["119th Congress", "118th Congress"], page.QuerySelectorAll(".home-issue-congress").Select(item => item.TextContent));
        Assert.Null(page.QuerySelector(".home-issues .home-section-lede"));
    }

    [Fact]
    public async Task TheRememberedMembersLinkTargetsTheLookupHeadingInSharedMarkup()
    {
        var page = await RenderAsync(new(7, Featured, [], null), "https://api.civic-lens.test");
        var chip = page.QuerySelector("[data-your-members]")!;
        var heading = page.QuerySelector("[data-zip-results] h2")!;
        var link = chip.QuerySelector("a")!;

        Assert.NotEmpty(heading.Id!);
        Assert.Equal("#" + heading.Id, new Uri(link.GetAttribute("href")!).Fragment);
        Assert.Single(page.QuerySelectorAll("#" + heading.Id));
        Assert.True(chip.HasAttribute("hidden"));
        Assert.Empty(page.QuerySelector("[data-zip-body]")!.Children);
        Assert.Null(page.QuerySelector("input[name=zip]")!.GetAttribute("value"));
        Assert.True(page.QuerySelector("[data-zip-results]")!.ClassList.Contains("zip-member-results"));
        Assert.Equal("District lookup source: U.S. Census Bureau", page.QuerySelector("[data-zip-notes] p")!.TextContent);
    }

    [Fact]
    public async Task TheBriefLeadsTheRecentVotesAndASplitCaptionNamesOnlyThoseFourVotes()
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        var page = await RenderAsync(new(7, Featured, votes, new(new string('f', 64), "Published brief", PublishedWording.ModelBrief, PublishedTextOrigin.Model)));
        var recent = page.QuerySelector(".home-votes")!;
        var caption = Assert.Single(recent.QuerySelectorAll(".home-vote-caption"));

        Assert.Contains("All four votes shown", caption.TextContent);
        Assert.Contains("Among members voting Yes or No", caption.TextContent);
        Assert.Contains("most Democrats and most Republicans chose opposite sides", caption.TextContent);
        Assert.Equal(4, recent.QuerySelectorAll(".record-rows > li").Length);
        Assert.Same(recent, page.QuerySelector(".home-brief-line")!.NextElementSibling);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(PublishedVoteAlignment.Mixed)]
    [InlineData(PublishedVoteAlignment.PartiesAgree)]
    public async Task MissingOrDifferentAlignmentCannotBecomeAnAllSplitClaim(PublishedVoteAlignment? alignment)
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        votes[0] = votes[0] with { Alignment = alignment };
        var page = await RenderAsync(new(7, Featured, votes, null));

        Assert.Null(page.QuerySelector(".home-vote-caption"));
        Assert.Equal(4, page.QuerySelectorAll(".record-rows > li").Length);
    }

    [Fact]
    public async Task ThreeRecentVotesAndTheFeaturedVoteCannotMakeAFourVoteCaption()
    {
        var page = await RenderAsync(new(7, Featured, RecentVotes(PublishedVoteAlignment.Split)[..3], null));

        Assert.Null(page.QuerySelector(".home-vote-caption"));
        Assert.Equal(3, page.QuerySelectorAll(".record-rows > li").Length);
    }

    [Fact]
    public async Task ARecentVoteRowShowsItsLinkMetaCountsResultAndTheBillLineWithItsSource()
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        votes[0] = votes[0] with { Label = "AI label", BillLine = "Current bill line." };
        var rows = (await RenderAsync(new(7, Featured, votes, null))).QuerySelectorAll(".record-rows > li");
        var row = rows[0];

        Assert.Equal("Published vote", row.QuerySelector("a > span")!.TextContent);
        Assert.Null(row.QuerySelector("a .ai-label"));
        AiLabelAssert.IsChip(row.QuerySelector(".ai-label")!, AiLabelWords.ModelChip, "AI label");
        Assert.Contains("House, 2 Mar 2026", row.QuerySelector("a")!.TextContent);
        Assert.Equal("Passed", row.QuerySelector(".record-counts")!.TextContent.Trim());
        Assert.Equal("House members", row.QuerySelector(".party-bar figcaption")!.TextContent);
        Assert.Equal(["216 Yes", "214 No", "5 Not voting"], row.QuerySelectorAll(".party-bar-legend li").Select(item => item.TextContent.Trim()));
        Assert.Null(row.QuerySelector(".party-bar-mark"));
        Assert.Equal(VoteWords.SplitBadge, row.QuerySelector(".badge")!.TextContent);
        Assert.Equal("Current bill line.", row.QuerySelector(".bill-line")!.TextContent);
        Assert.Contains(PublishedWording.BillLineSource, row.TextContent);
        var billParagraph = row.QuerySelector(".bill-line")!.ParentElement!;
        Assert.Equal("Current bill line. " + PublishedWording.BillLineSource, billParagraph.TextContent.Trim());
        Assert.Single(row.QuerySelectorAll("p.small"));
        Assert.Null(rows[1].QuerySelector(".bill-line"));
        Assert.DoesNotContain(PublishedWording.BillLineSource, rows[1].TextContent);
    }

    [Fact]
    public async Task EachBarSentenceShowsOnlyWhenEveryRecentVoteRowDrawsItsBar()
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        var withBars = await RenderAsync(new(7, Featured, votes, null));
        Assert.Equal(4, withBars.QuerySelectorAll(".record-rows .party-bar").Length);
        Assert.Contains("Each bar counts the members", withBars.QuerySelector(".home-votes .home-section-lede")!.TextContent);

        votes[3] = votes[3] with { Totals = null };
        var oneWithout = await RenderAsync(new(7, Featured, votes, null));
        Assert.Equal(3, oneWithout.QuerySelectorAll(".record-rows .party-bar").Length);
        Assert.Null(oneWithout.QuerySelector(".home-votes .home-section-lede"));
    }

    [Fact]
    public async Task ARecentVoteRowShowsTheBadgeOfItsAlignmentAndNoneForAMixedVote()
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        votes[1] = votes[1] with { Alignment = PublishedVoteAlignment.PartiesAgree };
        votes[2] = votes[2] with { Alignment = PublishedVoteAlignment.Mixed };
        var rows = (await RenderAsync(new(7, Featured, votes, null))).QuerySelectorAll(".record-rows > li");

        Assert.Equal([VoteWords.SplitBadge, VoteWords.PartiesAgreedBadge, null, VoteWords.SplitBadge], rows.Select(row => row.QuerySelector(".badge")?.TextContent));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://api.civic-lens.test")]
    public async Task TopicSearchWorksWithoutALocationOrIssueTagAndKeepsZipSeparate(string? browserApiUrl)
    {
        var page = await RenderAsync(new(7, null, [], null), browserApiUrl);

        var search = Assert.Single(page.QuerySelectorAll("form[role=search]"));
        Assert.Equal(Root + PublicationProtocol.SearchPagePath, search.GetAttribute("action"));
        Assert.Equal("get", search.GetAttribute("method"));
        Assert.Equal("q", Assert.Single(search.QuerySelectorAll("[name]")).GetAttribute("name"));
        Assert.NotNull(search.QuerySelector("button[type=submit]"));
        if (browserApiUrl is not null)
            Assert.True(ListPageRender.Precedes(search, page.QuerySelector("input[name=zip]")!));
    }

    [Fact]
    public async Task ReadersCanBrowseIssuesAndOfficialsAndFollowTheFeaturedVoteToItsRecord()
    {
        var page = await RenderAsync(new(7, Featured, RecentVotes(PublishedVoteAlignment.Split), null)
        {
            Issues = [new("health", "Health", 119, 3, 12)]
        });

        var browse = page.QuerySelectorAll(".home-browse a");
        Assert.Equal([Root + PublicationProtocol.FacetsPath, Root + PublicationProtocol.OfficialsPagePath], browse.Select(link => link.GetAttribute("href")));
        Assert.True(ListPageRender.Precedes(page.QuerySelector(".home-issues")!, page.QuerySelector(".home-votes")!));
        Assert.Equal(Root + PublicationProtocol.RecordPagePath(Featured.RecordId), page.QuerySelector(".home-featured h2 a")!.GetAttribute("href"));
        Assert.Null(page.QuerySelector(".home-featured .party-bar, .vote-map, .home-breakers, .home-executive"));
    }

    [Fact]
    public async Task TheFeaturedVoteNamesItsFixedRuleAndPointsToTheZipLookupOnlyWhenTheLookupIsOnThePage()
    {
        var page = await RenderAsync(new(7, Featured, [], null), "https://api.civic-lens.test");
        var featured = page.QuerySelector(".home-featured")!;

        Assert.Equal("Civic Lens picks this vote by a fixed rule: the latest passage vote on a bill.", featured.QuerySelector(".home-featured-rule")!.TextContent);
        var prompt = featured.QuerySelector(".home-featured-zip")!;
        Assert.Equal("Enter your ZIP code to see how your members voted on this.", prompt.TextContent);
        Assert.Equal("#" + page.QuerySelector("input[name=zip]")!.Id, prompt.QuerySelector("a")!.GetAttribute("href"));

        var noLookup = await RenderAsync(new(7, Featured, [], null));
        Assert.NotNull(noLookup.QuerySelector(".home-featured .home-featured-rule"));
        Assert.Null(noLookup.QuerySelector(".home-featured-zip"));
    }

    [Fact]
    public async Task TheFeaturedZipPromptHidesOnceALookupAnswersAndReturnsWhenTheZipIsCleared()
    {
        var page = await RenderAsync(new(7, Featured, [], null), "https://api.civic-lens.test");
        var script = File.ReadAllText(Path.Combine(RepositoryRoot.FullName, "src", "CivicLens.PublicWeb", "wwwroot", "js", "public.js"));
        var start = script.IndexOf("const initZipLookup", StringComparison.Ordinal);
        var lookup = script[start..script.IndexOf("\n    };", start, StringComparison.Ordinal)];

        Assert.True(page.QuerySelector(".home-featured-zip")!.HasAttribute("data-featured-zip-prompt"));
        Assert.Contains("const featuredPrompt = document.querySelector(\"[data-featured-zip-prompt]\");", lookup, StringComparison.Ordinal);
        Assert.Contains("""
                    if (!remembered.complete(call.zip, Number(fragment.dataset.release), call.startingState, call.persist)) return false;
                    if (featuredPrompt) featuredPrompt.hidden = true;
""", lookup, StringComparison.Ordinal);
        var clear = lookup[lookup.IndexOf("const clearLookup", StringComparison.Ordinal)..];
        Assert.Contains("if (featuredPrompt) featuredPrompt.hidden = false;", clear[..clear.IndexOf("};", StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    [Fact]
    public void TheHomePageUsesTheSharedFrameGutterSoItsContentLinesUpWithTheTrailTheHeaderAndTheFooter()
    {
        var css = WebStyleSheets.Read("public.css");
        var rule = System.Text.RegularExpressions.Regex.Match(css, @"(?m)^\.public-main:has\(> \.content > \.home-grid\) \{ padding: (\S+) (\S+) (\S+); \}");

        var hero = System.Text.RegularExpressions.Regex.Match(css, @"(?m)^\.public-hero:has\(> \.home-hero\) \{ padding: (\S+) (\S+) (\S+);");

        Assert.True(rule.Success, "The home page frame rule sets one padding shorthand with top, inline and bottom values.");
        Assert.Equal("var(--frame-pad)", rule.Groups[2].Value);
        Assert.True(hero.Success, "The home hero frame rule sets one padding shorthand with top, inline and bottom values.");
        Assert.Equal("var(--frame-pad)", hero.Groups[2].Value);
    }

    [Fact]
    public async Task TheRecentVotesHeadingExplainsSubstantiveInAPopoverAndCountsTheVotesOnlyWhenThereAreFour()
    {
        var four = await RenderAsync(new(7, Featured, RecentVotes(PublishedVoteAlignment.Split), null));
        var heading = four.QuerySelector("#home-recent-title")!;
        Assert.StartsWith("Four recent substantive", heading.TextContent);
        Assert.EndsWith("votes", heading.TextContent.Trim());
        Assert.Equal("substantive", heading.QuerySelector("button.term")!.TextContent);
        Assert.Equal(Glossary.Term("substantive-vote").Means, heading.QuerySelector(".term-means")!.TextContent);
        Assert.StartsWith("Two House votes and two Senate votes", four.QuerySelector(".home-votes .home-section-lede")!.TextContent);

        var three = await RenderAsync(new(7, Featured, RecentVotes(PublishedVoteAlignment.Split)[..3], null));
        Assert.StartsWith("Recent substantive", three.QuerySelector("#home-recent-title")!.TextContent);
        Assert.Null(three.QuerySelector(".home-votes .home-section-lede"));
    }

    [Fact]
    public async Task EachRecentVoteRowShowsItsResultMarkInPlaceOfTheVoteIcon()
    {
        var votes = RecentVotes(PublishedVoteAlignment.Split);
        votes[1] = votes[1] with { ResultWords = "Failed" };

        var page = await RenderAsync(new(7, null, votes, null));

        Assert.Equal(["yes", "no", "yes", "yes"], page.QuerySelectorAll(".home-votes .record-row-icon").Select(square => square.QuerySelector(".vote-result-mark")?.GetAttribute("data-mark")));
        Assert.Null(page.QuerySelector(".home-votes .record-row-icon svg"));
    }

    private static HomeVoteData[] RecentVotes(PublishedVoteAlignment alignment) =>
        [.. Enumerable.Range(0, 4).Select(index => new HomeVoteData(new string((char)('b' + index), 64), new(2026, 3, 2),
            index < 2 ? PublishedChamber.House : PublishedChamber.Senate, "Published vote", null, PublishedTextOrigin.Person, "Passed",
            VotePageView.ChamberBar(index < 2 ? PublishedChamber.House : PublishedChamber.Senate, 216, 214, 0, 5, VoteThreshold.None), null)
        { Alignment = alignment })];

    [Theory]
    [InlineData(PublishedTextOrigin.Model, AiLabelWords.ModelWording)]
    [InlineData(PublishedTextOrigin.Code, AiLabelWords.CodeWording)]
    public async Task TheFeaturedVoteLabelTheBriefLabelAndEachVoteRowLabelAreDrawnByAiLabel(PublishedTextOrigin origin, string featuredLabel)
    {
        const string briefLabel = "Drafted by an AI model from reviewed records.";
        var page = await RenderAsync(new(7, Featured with { TextOrigin = origin, Label = featuredLabel },
            [.. RecentVotes(PublishedVoteAlignment.Split).Select(vote => vote with { Label = AiLabelWords.ModelWording, TextOrigin = PublishedTextOrigin.Model })],
            new(new string('b', 64), "This week in Congress", briefLabel, PublishedTextOrigin.Model)));

        AiLabelAssert.DrawnByAiLabel(page, featuredLabel);
        AiLabelAssert.DrawnByAiLabel(page, briefLabel);
        AiLabelAssert.DrawnByAiLabel(page.QuerySelector(".home-votes")!, AiLabelWords.ModelWording);
    }

    private static Task<IDocument> RenderAsync(HomePageData data, string? browserApiUrl = null) =>
        ListPageRender.RenderPageAsync<HomePage>(new Dictionary<string, object?>
        {
            [nameof(HomePage.Data)] = data,
            [nameof(HomePage.RootPath)] = Root,
            [nameof(HomePage.BrowserApiUrl)] = browserApiUrl
        });

}
