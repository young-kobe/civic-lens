using System.Net;
using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;
using CivicLens.Tests.Fixtures;
using CivicLens.Tests.Infrastructure.Collection;
using CivicLens.Tests.PublicApi.Bills;
using CivicLens.Tests.PublicApi.Home;
using CivicLens.Tests.PublicApi.Statements;
using CivicLens.Tests.PublicApi.Votes;
using CivicLens.Tests.PublicWeb;

namespace CivicLens.Tests.PublicApi.Officials;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Postgres")]
public sealed class OfficialPageEndpointsTests(PostgresCollection postgres)
{
    private static readonly PublicBaseUrl BaseUrl = PublicBaseUrl.Parse("https://civic-lens.test", "test")!;
    private static readonly string Linked = new('5', 64);
    private static readonly string Unlinked = new('6', 64);

    private static readonly SeededOfficial[] Officials =
    [
        new("p0", "Ann Able", new SeededTerm("Representative", "Representative", "2025-01-03") { State = "MA", District = 7, Party = "Democrat", EndsOn = "2027-01-03" }),
        new("p1", "Ben Baker", new SeededTerm("Representative", "Representative", "2025-01-03") { State = "TX", District = 3, Party = "Republican" }),
        new("p2", "Cy Cole", new SeededTerm("Representative", "Representative", "2025-01-03") { State = "MA", District = 1, Party = "Democrat" }),
        new("president", "Eve East", new SeededTerm("President", "Executive", "2025-01-20") { Party = "Republican" }),
        new("justice", "Jo Judge", new SeededTerm("Associate Justice", "Judicial", "2020-10-27"))
    ];

    // p0 votes against the Democratic majority on a (split), misses b, votes with the party on c (split), and breaks on d, which is not a split vote.
    private static readonly SeededVote[] Votes =
    [
        new('a', "2026-02-01") { Casts = ["Nay", "Nay", "Yea"], PersonIds = ["p0", "p1", "p2"], RollCall = 1 },
        new('b', "2026-02-03") { Casts = ["Not Voting", "Nay", "Yea"], PersonIds = ["p0", "p1", "p2"], RollCall = 2 },
        new('c', "2026-02-05") { Casts = ["Yea", "Nay", "Yea"], PersonIds = ["p0", "p1", "p2"], RollCall = 3 },
        new('d', "2026-02-06") { Casts = ["Nay", "Nay", "Yea"], PersonIds = ["p0", "p1", "p2"], RollCall = 4 }
    ];

    private async Task<ApiHost> StartAsync(bool storeBillCounts = true, bool withBrowserApi = false)
    {
        var host = await ApiHost.StartAsync(postgres, options => options with
        {
            PublicBaseUrl = BaseUrl,
            BrowserApiUrl = withBrowserApi ? PublicBaseUrl.Parse("https://api.civic-lens.test", "test") : null
        });
        var database = host.OperationalDatabase;
        await ViewsSeed.ActivateReleaseAsync(database, 1, new DateTimeOffset(2026, 6, 2, 0, 0, 0, TimeSpan.Zero));
        await OfficialsSeed.AddOfficialsAsync(database, Officials);
        await ViewsSeed.AddVotesAsync(database, Votes);
        await ViewsSeed.ExecuteAsync(database, $"""
            SET session_replication_role = replica;
            UPDATE vote_member_list_entries SET party = CASE person_id WHEN 'p0' THEN 'Democrat' WHEN 'p1' THEN 'Republican' WHEN 'p2' THEN 'Democrat' END;
            UPDATE vote_revisions SET columns_written = true, alignment = 'Split', democrat_majority = 'Yea', republican_majority = 'Nay'
              WHERE record_id IN ('{new string('a', 64)}', '{new string('b', 64)}', '{new string('c', 64)}');
            UPDATE vote_revisions SET columns_written = true, alignment = 'PartiesAgree', democrat_majority = 'Yea', republican_majority = 'Yea'
              WHERE record_id = '{new string('d', 64)}';
            """);
        await StatementsSeed.AddAsync(database, new SeededStatement('5', "2026-02-10", ["p0"], [], "Analysis", "Code"),
            new SeededStatement('6', "2026-02-11", ["p0"], [], "Person", "Person"));
        await ViewsSeed.ExecuteAsync(database, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.Link(new string('7', 64), Linked, new string('c', 64), "vote", "StatementAboutVote", "2026-02-10")}
            {PublicRecordPageRows.RelationshipRevision(new string('7', 64), 1, Linked, new string('c', 64), "vote", "StatementAboutVote", "The statement names this vote.")}
            """);
        await BillsSeed.AddBillsAsync(database,
            new SeededBill('1', "2026-03-02") { BillNumber = 1, Sponsorships = [new("p0", "Sponsor", "2026-01-10")] },
            new SeededBill('2', "2026-03-03") { BillNumber = 2, BillLine = "Pays landlords.", Sponsorships = [new("p0", "Sponsor", "2026-03-03"), new("p1", "Cosponsor", "2026-03-03")] },
            new SeededBill('3', "2026-03-04") { BillNumber = 3, Sponsorships = [new("p1", "Sponsor", "2026-03-04")] });
        if (storeBillCounts) await StoredBillCounts.FillAsync(database, 1, 119);
        return host;
    }

    private static async Task<IDocument> GetPageAsync(ApiHost host, string path, HttpStatusCode expected = HttpStatusCode.OK)
    {
        // The publish stores the record counts of each official. The tests seed rows after the release, so they write the counts again before each read.
        await StoredBillCounts.RefreshRecordCountsAsync(host.OperationalDatabase, 1);
        using var response = await host.Client.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{path} gave {(int)response.StatusCode}: {body}");
        return await new HtmlParser().ParseDocumentAsync(body);
    }

    [Fact]
    public async Task TheOwnWebsiteOfTheOfficialShowsAsALinkNamedByItsHostAndIsAbsentWhenTheReleaseHoldsNone()
    {
        await using var host = await StartAsync();
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, "SET session_replication_role = replica; UPDATE release_officials SET website = 'https://able.house.gov/about' WHERE official_id = 'p0';");

        var withSite = await GetPageAsync(host, "/officials/p0.html");
        var withoutSite = await GetPageAsync(host, "/officials/p1.html");

        var link = withSite.QuerySelector(".official-head a[href='https://able.house.gov/about']")!;
        Assert.Equal("able.house.gov", link.TextContent);
        Assert.Equal("Official site: able.house.gov.", link.ParentElement!.TextContent);
        Assert.Equal("noopener noreferrer", link.GetAttribute("rel"));
        var header = withoutSite.QuerySelector(".official-head")!;
        Assert.Null(header.QuerySelector("a[href^='https://']"));
        Assert.DoesNotContain("Official site:", header.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoredWebsiteThatIsNotAValidHttpsAddressFailsThePageInsteadOfBecomingALink()
    {
        await using var host = await StartAsync();
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, "SET session_replication_role = replica; UPDATE release_officials SET website = 'javascript:alert(1)' WHERE official_id = 'p0';");

        using var response = await host.Client.GetAsync("/officials/p0.html");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task TheTenureSentenceFollowsTheRoleAndComesBeforeTheTermEndAndAnOfficialWithNoHouseOrSenateTermHasNone()
    {
        await using var host = await StartAsync();

        var member = await GetPageAsync(host, "/officials/p0.html");
        var justice = await GetPageAsync(host, "/officials/justice.html");

        Assert.Equal("Democratic representative for Massachusetts, district 7. In the House since January 2025. Current term ends 3 Jan 2027.",
            member.QuerySelector(".official-lede")!.TextContent);
        Assert.DoesNotContain("since", justice.QuerySelector(".official-lede")!.TextContent);
    }

    [Fact]
    public async Task TheCompareSectionIsAHiddenSlotForTheRememberedZipAndOnlyWhenTheBrowserApiOriginIsConfigured()
    {
        await using var host = await StartAsync(withBrowserApi: true);
        await using var withoutApi = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p0.html");
        var plain = await GetPageAsync(withoutApi, "/officials/p0.html");

        var section = page.QuerySelector("section#your-members")!;
        Assert.True(section.HasAttribute("hidden"));
        Assert.Equal("Compare with your other members", section.QuerySelector("h2")!.TextContent);
        var slot = section.QuerySelector("[data-official-members]")!;
        Assert.Equal("p0", slot.GetAttribute("data-official-members"));
        Assert.Equal("https://api.civic-lens.test", slot.GetAttribute("data-members-api"));
        Assert.Equal(0, slot.ChildElementCount);
        Assert.Null(plain.QuerySelector("#your-members"));
    }

    [Fact]
    public async Task TheStripShowsEveryLatestRollCallOldestFirstWithItsCastAndRingsOnlyTheSplitVoteBreakThatTheFiguresCount()
    {
        await using var host = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p0.html");

        var marks = page.QuerySelectorAll(".official-strip a").ToArray();
        Assert.Equal(new[] { 'a', 'b', 'c', 'd' }.Select(id => BaseUrl.Join($"records/{new string(id, 64)}.html")), marks.Select(link => link.GetAttribute("href")!));
        Assert.Equal(["no", "not-voting", "yes", "no"], marks.Select(link => link.GetAttribute("data-mark")));
        Assert.Equal(["party", null, null, null], marks.Select(link => link.GetAttribute("data-breaks")));
        var figures = string.Join('|', page.QuerySelectorAll(".official-figs li").Select(item => item.TextContent));
        Assert.Contains("3roll calls voted on, of 4 House roll calls", figures);
        Assert.Contains("1of 2 split votes", figures);
        Assert.Equal(["Yes", "No", "Not voting", "Voted against most House Democrats"], page.QuerySelectorAll(".official-legend li").Select(item => item.TextContent));
    }

    [Fact]
    public async Task TheStripShowsOnlyTheTenLatestRollCallsOfTheCongress()
    {
        await using var host = await StartAsync();
        await ViewsSeed.AddVotesAsync(host.OperationalDatabase,
            [.. "01489ef".Select((id, day) => new SeededVote(id, $"2026-03-{10 + day}") { Casts = ["Yea"], PersonIds = ["p0"], RollCall = 10 + day })]);

        var page = await GetPageAsync(host, "/officials/p0.html");

        var marks = page.QuerySelectorAll(".official-strip a").Select(link => link.GetAttribute("href")).ToArray();
        Assert.Equal(10, marks.Length);
        Assert.Equal(BaseUrl.Join($"records/{new string('b', 64)}.html"), marks[0]);
        Assert.Equal(BaseUrl.Join($"records/{new string('f', 64)}.html"), marks[^1]);
        Assert.StartsWith("Each square is one of the latest 10 roll calls of Ann Able in the 119th Congress", page.QuerySelector("#votes .official-lede")!.TextContent);
    }

    [Fact]
    public async Task NoStripSquareTextNamesAVoteHeadlineBecauseTheHeadlineIsAiText()
    {
        await using var host = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p0.html");

        var headlines = page.QuerySelectorAll("#votes .shared-vote-row h3 a").Select(link => link.TextContent).ToArray();
        Assert.NotEmpty(headlines);
        var strip = page.QuerySelector(".official-strip")!;
        Assert.All(headlines, headline => Assert.DoesNotContain(headline, strip.TextContent));
        Assert.All(strip.QuerySelectorAll("a"), mark => Assert.Equal(mark.GetAttribute("title"), mark.QuerySelector(".visually-hidden")!.TextContent));
    }

    [Fact]
    public async Task TheStripAndTheFigureCountTheSameVotesWhenAMemberHasAThirdPartyATieOrAPresentCast()
    {
        await using var host = await StartAsync();
        var database = host.OperationalDatabase;
        await ViewsSeed.AddVotesAsync(database,
            new SeededVote('e', "2026-02-07") { Casts = ["Nay"], PersonIds = ["p0"], RollCall = 5 },
            new SeededVote('f', "2026-02-08") { Casts = ["Nay"], PersonIds = ["p0"], RollCall = 6 },
            new SeededVote('9', "2026-02-09") { Casts = ["Present"], PersonIds = ["p0"], RollCall = 7 });
        await ViewsSeed.ExecuteAsync(database, $"""
            SET session_replication_role = replica;
            UPDATE vote_member_list_entries SET party = 'Independent' WHERE person_id = 'p0' AND list_id = (SELECT member_list_id FROM vote_revisions WHERE record_id = '{new string('e', 64)}');
            UPDATE vote_member_list_entries SET party = 'Democrat' WHERE person_id = 'p0' AND list_id IN (SELECT member_list_id FROM vote_revisions WHERE record_id IN ('{new string('f', 64)}', '{new string('9', 64)}'));
            UPDATE vote_revisions SET columns_written = true, alignment = 'Split', democrat_majority = 'Yea', republican_majority = 'Nay'
              WHERE record_id IN ('{new string('e', 64)}', '{new string('9', 64)}');
            UPDATE vote_revisions SET columns_written = true, alignment = 'Split', democrat_majority = NULL, republican_majority = NULL
              WHERE record_id = '{new string('f', 64)}';
            """);

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Equal(7, page.QuerySelectorAll(".official-strip a").Length);
        Assert.Equal(BaseUrl.Join($"records/{new string('a', 64)}.html"), Assert.Single(page.QuerySelectorAll(".official-strip a[data-breaks]")).GetAttribute("href"));
        Assert.Contains("1of 2 split votes", string.Join('|', page.QuerySelectorAll(".official-figs li").Select(item => item.TextContent)));
        Assert.Contains("Voted against most House Democrats", page.QuerySelector(".official-legend")!.TextContent);
    }

    [Fact]
    public async Task RecentVotesShowTheCastOfTheOfficialAndOnlyLinkedStatementsAppearWithTheirVote()
    {
        await using var host = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Equal(4, page.QuerySelectorAll("#votes .shared-vote-row").Length);
        Assert.Contains("No (Nay)", page.QuerySelector("#votes .shared-vote-row")!.TextContent);
        var statements = Assert.Single(page.QuerySelectorAll("#statements .official-rows li"));
        Assert.Contains("Said on 10 Feb 2026", statements.TextContent);
        Assert.Contains("House roll call 3", statements.QuerySelector(".official-related a")!.TextContent);
        Assert.Contains("Yes (Yea)", statements.QuerySelector(".shared-vote-cast-value")!.TextContent);
        Assert.Contains(AiLabelWords.StatementModelWording, statements.TextContent);
        Assert.Equal(2, statements.QuerySelectorAll(".ai-label[data-origin=model]").Length);
        Assert.Equal(4, page.QuerySelectorAll("#votes .ai-label").Length);
        Assert.All(page.QuerySelectorAll("#votes .ai-label"), label => AiLabelAssert.IsChip(label, AiLabelWords.ModelChip, AiLabelWords.ModelWording));
        Assert.DoesNotContain(page.QuerySelectorAll("#statements a"), link => link.GetAttribute("href")!.Contains(Unlinked));
    }

    [Fact]
    public async Task ARecentVoteRowColorsItsLabelAsAiOnlyWhenTheViewSaysAModelWroteTheHeadline()
    {
        await using var host = await StartAsync();
        await ViewsSeed.AddVotesAsync(host.OperationalDatabase,
            new SeededVote('e', "2026-02-07") { Casts = ["Nay"], PersonIds = ["p0"], RollCall = 5, TextOrigin = "Code" });

        var labels = (await GetPageAsync(host, "/officials/p0.html")).QuerySelectorAll("#votes .shared-vote-meta .ai-label").ToArray();

        AiLabelAssert.IsChip(labels[0], AiLabelWords.CodeChip, AiLabelWords.CodeWording);
        Assert.Equal("code", labels[0].GetAttribute("data-origin"));
        Assert.NotEmpty(labels[1..]);
        Assert.All(labels[1..], label => Assert.Equal("model", label.GetAttribute("data-origin")));
    }

    [Theory]
    [InlineData("Code", "Code checked this link")]
    [InlineData("Person", "A reviewer checked this link")]
    [InlineData(null, null)]
    public async Task EachLinkedStatementNamesWhoCheckedItsLinkAndNoLabelShowsBeforeTheBackfill(string? approver, string? label)
    {
        await using var host = await StartAsync();
        if (approver is not null)
            await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
                SET session_replication_role = replica;
                UPDATE published_entries SET approved_by = '{approver}' WHERE kind = 'relationship' AND record_id = '{new string('7', 64)}';
                """);

        var page = await GetPageAsync(host, "/officials/p0.html");

        var row = Assert.Single(page.QuerySelectorAll("#statements .official-rows li"));
        Assert.Equal(label, row.QuerySelector(".link-checker")?.TextContent);
        Assert.DoesNotContain("A reviewer approved each link.", page.QuerySelector("#statements")!.TextContent);
        Assert.Contains("A link does not mean the vote or bill matches the statement.", page.QuerySelector("#statements")!.TextContent);
    }

    [Fact]
    public async Task BillRowsListOnlyBillsTheOfficialSponsoredNewestFirstWithIntroducedDatesAndTheBillLine()
    {
        await using var host = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p0.html");

        var rows = page.QuerySelectorAll("#bills .official-rows li");
        Assert.Equal(2, rows.Length);
        Assert.Equal("Pays landlords.", rows[0].QuerySelector(".bill-line")!.TextContent);
        Assert.Null(rows[1].QuerySelector(".bill-line"));
        Assert.Single(page.QuerySelectorAll("#bills > p.muted"));
        Assert.Contains("Introduced 3 Mar 2026", rows[0].QuerySelector(".official-meta")!.TextContent);
        Assert.Contains("Introduced 10 Jan 2026", rows[1].QuerySelector(".official-meta")!.TextContent);
        Assert.Null(page.QuerySelector("#bills .official-more"));
    }

    private static Task SeedStageAsync(ApiHost host, char bill, string stage) => ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
        SET session_replication_role = replica;
        INSERT INTO published_bill_histories (detail_job_id, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count, furthest_stage)
        VALUES ('history-{bill}', 'congress', 119, 'hr', {bill}, 1, 0, '{stage}');
        INSERT INTO release_bill_histories (release_number, record_id, detail_job_id) VALUES (1, '{new string(bill, 64)}', 'history-{bill}');
        RESET session_replication_role;
        """);

    private static IElement SponsoredFigure(IDocument page) =>
        page.QuerySelectorAll(".official-figs > li").Single(item => item.TextContent.Contains("bills and resolutions sponsored"));

    [Fact]
    public async Task TheStageCountsReadTheFurthestStageOfThePublicBillsViewAndCoverExactlyTheSponsoredBills()
    {
        await using var host = await StartAsync(storeBillCounts: false);
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('4', "2024-05-01") { Congress = 118, BillNumber = 4, Sponsorships = [new("p0", "Sponsor", "2024-05-01")] },
            new SeededBill('5', "2026-03-05") { BillType = "hres", BillNumber = 5, Sponsorships = [new("p0", "Sponsor", "2026-03-05")] },
            new SeededBill('6', "2026-03-06") { BillNumber = 6, Sponsorships = [new("p0", "Sponsor", "2026-03-06", WithdrawnOn: "2026-04-01")] });
        await StoredBillCounts.FillAsync(host.OperationalDatabase, 1, 119);
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', "Introduced");
        await SeedStageAsync(host, '3', "BecameLaw");
        await SeedStageAsync(host, '5', "Introduced");
        await SeedStageAsync(host, '6', "Introduced");

        var page = await GetPageAsync(host, "/officials/p0.html");

        var figure = SponsoredFigure(page);
        Assert.Equal(["3Introduced. No chamber has passed it.", "1Passed one chamber.", "0Passed both chambers.", "0Became law."],
            figure.QuerySelectorAll(".official-stages div").Select(item => item.TextContent));
        Assert.Equal("4", figure.QuerySelector("b")!.TextContent);
        Assert.Single(figure.QuerySelectorAll(".official-stage-note"), note => note.TextContent == BillFateWords.OpenCongress);
        var rows = page.QuerySelectorAll("#bills .official-rows li").ToArray();
        Assert.Null(rows[0].QuerySelector(".official-fate"));
        Assert.Equal("Passed one chamber. Congress still in session; this can change.", rows[3].QuerySelector(".official-fate")!.TextContent);
    }

    /// <summary>The stored stage can lag the pinned status. A count from a lagging stage would understate how far the bill got, so the page shows no count.</summary>
    [Theory]
    [InlineData("Received in the Senate.", "Introduced")]
    [InlineData("Became Public Law No: 119-5.", "PassedBothChambers")]
    public async Task AStoredStageThatLagsThePinnedStatusHidesEveryStageCount(string statusText, string storedStage)
    {
        await using var host = await StartAsync();
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', storedStage);
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.PinnedStatus(1, new string('2', 64), statusText, "2026-03-05", 1)}
            """);

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Null(page.QuerySelector(".official-stages"));
        Assert.Equal("2", SponsoredFigure(page).QuerySelector("b")!.TextContent);
    }

    /// <summary>The stage counts refuse a stored stage that lags the pinned status. The base rate must refuse it too, or its passed count leaves out a bill that the status says passed.</summary>
    [Fact]
    public async Task TheBaseRateIsAbsentWhenAStoredStageLagsThePinnedStatusAndTheStageCountsAreHidden()
    {
        await using var host = await StartAsync();
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', "Introduced");
        await SeedStageAsync(host, '3', "Introduced");
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.PinnedStatus(1, new string('2', 64), "Received in the Senate.", "2026-03-05", 1, "PassedHouse")}
            """);
        await StoredBillCounts.RefreshFateCountsAsync(host.OperationalDatabase, 1);

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Null(page.QuerySelector(".official-stages"));
        Assert.Empty(BaseRateNotes(page));
    }

    private const string TrackedOnlySome = "This site tracks only some bills, so this is not the rate for all of Congress.";

    private static IEnumerable<string> BaseRateNotes(IDocument page) =>
        page.QuerySelectorAll(".official-stage-note").Select(note => note.TextContent).Where(text => text.StartsWith("Of the ", StringComparison.Ordinal));

    /// <summary>The numerator reads the same stored stage as the stage counts, and the denominator holds only bills that began in the chamber of the official.</summary>
    [Fact]
    public async Task TheBaseRateCountsTheBillsOfTheCongressThatBeganInTheChamberOfTheOfficialByTheStoredStage()
    {
        await using var host = await StartAsync();
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('5', "2026-03-05") { BillType = "sres", BillNumber = 5, Sponsorships = [new("p1", "Sponsor", "2026-03-05")] });
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', "Introduced");
        await SeedStageAsync(host, '3', "BecameLaw");
        await SeedStageAsync(host, '5', "PassedBothChambers");
        await StoredBillCounts.RefreshFateCountsAsync(host.OperationalDatabase, 1);

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Equal([$"Of the 3 bills and resolutions on this site from the 119th Congress that began in the House, 2 passed a chamber. {TrackedOnlySome}"], BaseRateNotes(page));
    }

    /// <summary>A release written before the snapshot, or a bill with no stored stage, must show nothing. A guess would understate how many bills passed.</summary>
    [Fact]
    public async Task TheBaseRateIsAbsentWhenTheReleaseHoldsNoSnapshotOrABillHasNoStoredStage()
    {
        await using var host = await StartAsync();
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', "Introduced");
        await StoredBillCounts.RefreshFateCountsAsync(host.OperationalDatabase, 1);

        var unknownStage = await GetPageAsync(host, "/officials/p0.html");
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, "DELETE FROM release_bill_fate_counts");
        var noSnapshot = await GetPageAsync(host, "/officials/p0.html");

        Assert.Empty(BaseRateNotes(unknownStage));
        Assert.Empty(BaseRateNotes(noSnapshot));
        Assert.Equal("2", SponsoredFigure(noSnapshot).QuerySelector("b")!.TextContent);
    }

    /// <summary>The stored stage PassedOneChamber is consistent with a status that says the bill reached the other chamber, so the counts stay.</summary>
    [Fact]
    public async Task AStoredStageOfOneChamberStaysConsistentWithAStatusOfReceivedInTheSenateAndKeepsTheCounts()
    {
        await using var host = await StartAsync();
        await SeedStageAsync(host, '1', "PassedOneChamber");
        await SeedStageAsync(host, '2', "Introduced");
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.PinnedStatus(1, new string('1', 64), "Received in the Senate.", "2026-03-05", 1)}
            """);

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Equal(["1Introduced. No chamber has passed it.", "1Passed one chamber.", "0Passed both chambers.", "0Became law."],
            SponsoredFigure(page).QuerySelectorAll(".official-stages div").Select(item => item.TextContent));
    }

    [Fact]
    public async Task OneSponsoredBillWithNoStoredStageHidesEveryStageCount()
    {
        await using var host = await StartAsync();
        await SeedStageAsync(host, '1', "PassedOneChamber");

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Null(page.QuerySelector(".official-stages"));
        Assert.Contains("bills and resolutions sponsored", page.QuerySelector(".official-figs")!.TextContent);
    }

    /// <summary>The row date and its order come from the introduced date of the bill record, never from the sponsorship row, even when the two differ.</summary>
    [Fact]
    public async Task BillRowsPrintAndOrderByTheIntroducedDateOfTheBillRecordAndNotTheSponsorshipRow()
    {
        await using var host = await StartAsync();
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('8', "2026-04-01") { BillNumber = 8, IntroducedOn = "2026-02-14", Sponsorships = [new("p0", "Sponsor", "2026-04-01")] });

        var page = await GetPageAsync(host, "/officials/p0.html");

        var rows = page.QuerySelectorAll("#bills .official-rows li").ToArray();
        Assert.Equal(BaseUrl.Join($"records/{new string('8', 64)}.html"), rows[1].QuerySelector("a")!.GetAttribute("href"));
        Assert.Contains("Introduced 14 Feb 2026", rows[1].QuerySelector(".official-meta")!.TextContent);
        Assert.DoesNotContain("1 Apr 2026", rows[1].QuerySelector(".official-meta")!.TextContent);
    }

    /// <summary>A revision that the backfill has not reached has no introduced date. Its row stays, prints no introduction date, and sorts after every dated row.</summary>
    [Fact]
    public async Task ABillWithNoIntroducedDateKeepsItsRowWithNoIntroductionDateAndSortsLast()
    {
        await using var host = await StartAsync();
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('8', "2026-09-01") { BillNumber = 8, Undated = true, Sponsorships = [new("p0", "Sponsor", "2026-09-01")] });

        var page = await GetPageAsync(host, "/officials/p0.html");

        var last = page.QuerySelectorAll("#bills .official-rows li").Last();
        Assert.Equal(BaseUrl.Join($"records/{new string('8', 64)}.html"), last.QuerySelector("a")!.GetAttribute("href"));
        Assert.DoesNotContain("Introduced", last.TextContent);
        Assert.DoesNotContain("1 Sep 2026", last.TextContent);
        Assert.Null(last.QuerySelector(".official-meta"));
    }

    [Fact]
    public async Task BillRowsShowEachSponsoredBillOfTheCongressOnceWithItsOwnStatusAndSkipOtherCongressesAndOtherSponsors()
    {
        await using var host = await StartAsync();
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('4', "2024-05-01") { Congress = 118, BillNumber = 4, Sponsorships = [new("p0", "Sponsor", "2026-04-02")] },
            new SeededBill('8', "2026-04-01") { BillNumber = 8, Sponsorships = [new("p0", "Sponsor", "2026-04-01"), new("p2", "Cosponsor", "2026-04-01")] },
            new SeededBill('9', "2026-04-03") { BillNumber = 9, Sponsorships = [new("p2", "Sponsor", "2026-04-03"), new("p0", "Cosponsor", "2026-04-03")] });
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.PinnedStatus(1, new string('1', 64), "Referred to the House Committee on Energy and Commerce.", "2026-01-12", 1)}
            {PublicRecordPageRows.PinnedStatus(1, new string('4', 64), "Received in the Senate.", "2024-05-02", 1)}
            {PublicRecordPageRows.PinnedStatus(1, new string('9', 64), "Received in the Senate.", "2026-04-04", 1)}
            """);

        var page = await GetPageAsync(host, "/officials/p0.html");

        var rows = page.QuerySelectorAll("#bills .official-rows li").ToArray();
        Assert.Equal([.. "821".Select(id => BaseUrl.Join($"records/{new string(id, 64)}.html"))],
            rows.Select(row => row.QuerySelector("a")!.GetAttribute("href")!).ToArray());
        Assert.Equal(["", "", "In committee"], rows.Select(row => row.QuerySelector(".badge")?.TextContent.Trim() ?? "").ToArray());
        Assert.Contains("Latest official action 12 Jan 2026", rows[2].QuerySelector(".official-meta")!.TextContent);
        Assert.Equal("See all 4 bills", page.QuerySelector("#bills .official-more a")!.TextContent);
    }

    [Fact]
    public async Task TheSeeAllBillsLinkCountsEveryCongressOfTheReleaseAsTheBillsTabDoesAndNotTheBillFigureOfOneCongress()
    {
        await using var host = await StartAsync();
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('4', "2024-05-01") { Congress = 118, BillNumber = 4, Sponsorships = [new("p0", "Sponsor", "2024-05-01")] });

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Equal(2, page.QuerySelectorAll("#bills .official-rows li").Length);
        var link = page.QuerySelector("#bills .official-more a")!;
        Assert.Equal("See all 3 bills", link.TextContent);
        Assert.Equal(BaseUrl.Join("officials/p0/record.html?kind=bills"), link.GetAttribute("href"));
    }

    [Fact]
    public async Task KnownIssuesRemainVisibleWhenTheBillCountSnapshotIsUnavailable()
    {
        await using var host = await StartAsync(storeBillCounts: false);
        await BillsSeed.AddBillsAsync(host.OperationalDatabase,
            new SeededBill('4', "2026-03-05") { BillNumber = 4, Issues = ["housing"], Sponsorships = [new("p0", "Sponsor", "2026-03-05")] });
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase,
            "INSERT INTO release_issues (release_number, issue_id, name, definition) VALUES (1, 'housing', 'Housing', 'Housing policy');");
        using var detailResponse = await host.Client.GetAsync("/v1/officials/p0");
        detailResponse.EnsureSuccessStatusCode();
        using var detail = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, detail.RootElement.GetProperty("bills").ValueKind);
        Assert.NotEmpty(detail.RootElement.GetProperty("issues").GetProperty("issues").EnumerateArray());

        var page = await GetPageAsync(host, "/officials/p0.html");

        var issues = page.QuerySelector("#issues");
        Assert.NotNull(issues);
        Assert.Contains("119th Congress", issues.TextContent);
        Assert.Equal("Housing 1", Assert.Single(issues.QuerySelectorAll(".official-chips a")).TextContent);
        Assert.Empty(page.QuerySelectorAll("a[href='#bills']"));
        Assert.Contains(OfficialPageText.BillCountsUnavailable, page.QuerySelector(".official-figs")!.TextContent);
    }

    [Fact]
    public async Task AnOfficialWithNoCongressShowsNoBillCaptionEvenWhenTheReleaseHasNoBillCountSnapshot()
    {
        await using var host = await StartAsync(storeBillCounts: false);

        var page = await GetPageAsync(host, "/officials/justice.html");

        Assert.Equal("Jo Judge", page.QuerySelector("h1")!.TextContent);
        Assert.DoesNotContain(OfficialPageText.BillCountsUnavailable, page.Body!.TextContent);
    }

    [Fact]
    public async Task PersonApprovalGivesAModelWrittenStatementTheCheckedByPersonLabel()
    {
        await using var host = await StartAsync();
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase,
            $"UPDATE published_entries SET approved_by = 'Person' WHERE kind = 'statement' AND record_id = '{Linked}'");

        var page = await GetPageAsync(host, "/officials/p0.html");

        var labels = page.QuerySelectorAll("#statements .ai-label[data-origin=model]");
        Assert.Equal(2, labels.Length);
        Assert.Contains(labels, label => AiLabelAssert.FullText(label) == AiLabelWords.StatementCheckedByPersonWording);
        Assert.DoesNotContain(labels, label => AiLabelAssert.FullText(label) == AiLabelWords.StatementModelWording);
    }

    [Fact]
    public async Task LinkedCodeVoteKeepsItsCodeLabelWithoutAnAiBadge()
    {
        await using var host = await StartAsync();
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase,
            $"UPDATE vote_revisions SET text_origin = 'Code' WHERE record_id = '{new string('c', 64)}'");

        var page = await GetPageAsync(host, "/officials/p0.html");

        Assert.Single(page.QuerySelectorAll("#statements .ai-label[data-origin=model]"));
        AiLabelAssert.IsChip(Assert.Single(page.QuerySelectorAll("#statements .ai-label[data-origin=code]")), AiLabelWords.CodeChip, AiLabelWords.CodeWording);
    }

    [Fact]
    public async Task AnOfficialWithNoLinkedStatementsHidesThatSectionAndKeepsTheMessageInTheJumpRow()
    {
        await using var host = await StartAsync();

        var page = await GetPageAsync(host, "/officials/p2.html");

        Assert.Null(page.QuerySelector("#statements"));
        Assert.Equal(OfficialPageText.NoLinks, page.QuerySelector(".official-jump p")!.TextContent);
        Assert.Null(page.QuerySelector("#bills"));
    }

    [Fact]
    public async Task AStatementLinkedOnlyToABillKeepsTheNoLinksMessageHidden()
    {
        await using var host = await StartAsync();
        await StatementsSeed.AddAsync(host.OperationalDatabase, new SeededStatement('4', "2026-02-12", ["p2"], [], "Person", "Person"));
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, $"""
            SET session_replication_role = replica;
            {PublicRecordPageRows.Link(new string('8', 64), new string('4', 64), new string('1', 64), "action", "StatesPositionOn", "2026-02-12")}
            {PublicRecordPageRows.RelationshipRevision(new string('8', 64), 1, new string('4', 64), new string('1', 64), "action", "StatesPositionOn", "The statement names this bill.")}
            """);

        var page = await GetPageAsync(host, "/officials/p2.html");

        Assert.Null(page.QuerySelector("#statements"));
        Assert.Null(page.QuerySelector(".official-jump p"));
    }

    [Fact]
    public async Task ThePageCarriesTheReleaseETagTheMembersStripSlotAndTheSharedTrail()
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync("/officials/p0.html");
        var page = await new HtmlParser().ParseDocumentAsync(await response.Content.ReadAsStringAsync());

        Assert.Matches("^W/\"r1-", response.Headers.ETag!.ToString());
        Assert.Equal(["Home", "Officials"], page.QuerySelectorAll("nav[aria-label=Breadcrumb] a").Select(link => link.TextContent).ToArray());
        Assert.Equal("officials/p0.html", new Uri(page.QuerySelector("link[rel=canonical]")!.GetAttribute("href")!).AbsolutePath.TrimStart('/'));
    }

    [Fact]
    public async Task APresidentGetsPerTypeSectionsWithCountsAndNewestFirstRowsAndNoSpeeches()
    {
        await using var host = await StartAsync();
        await HomeSeed.AddExecutiveActionsAsync(host.OperationalDatabase,
            new SeededExecutiveAction('e', "ExecutiveOrder", "2026-05-20", "2026-05-21") { Title = "Newer order" },
            new SeededExecutiveAction('f', "ExecutiveOrder", "2026-05-01", "2026-05-02") { Title = "Older order" },
            new SeededExecutiveAction('9', "Proclamation", "2026-05-18", "2026-05-19") { Title = "A proclamation" });
        await ViewsSeed.ExecuteAsync(host.OperationalDatabase, string.Join('\n', new[] { ('e', "ExecutiveOrder"), ('f', "ExecutiveOrder"), ('9', "Proclamation") }.Select(action => $"""
            SET session_replication_role = replica;
            INSERT INTO published_entries (kind, record_id, revision_number, executive_action_record_id, executive_action_revision_number, headline, document_type)
              VALUES ('executiveAction', '{new string(action.Item1, 64)}', 1, '{new string(action.Item1, 64)}', 1, 'H', '{action.Item2}');
            INSERT INTO published_entry_officials (kind, record_id, revision_number, "position", official_id)
              VALUES ('executiveAction', '{new string(action.Item1, 64)}', 1, 0, 'president');
            """)));

        var page = await GetPageAsync(host, "/officials/president.html");

        Assert.Equal("President Eve East", page.QuerySelector("h1")!.TextContent);
        Assert.Contains("3 executive actions", page.QuerySelector(".official-lede")!.TextContent);
        Assert.Contains("signed from 1 May 2026 to 20 May 2026", page.QuerySelector(".official-lede")!.TextContent);
        Assert.Equal(["Executive orders (2)", "Proclamations (1)"], page.QuerySelectorAll(".official-exec h2").Select(heading => heading.TextContent).ToArray());
        Assert.Equal(["Newer order", "Older order"], page.QuerySelectorAll("#type-executiveorder .official-row-title").Select(link => link.TextContent).ToArray());
        Assert.Null(page.QuerySelector("#votes"));
        Assert.DoesNotContain("What the President said", page.Body!.TextContent);
    }

    [Theory]
    [InlineData("/officials/nobody.html")]
    [InlineData("/officials/bad%20id.html")]
    public async Task AnUnknownOfficialAnswersWithTheNotFoundPage(string path)
    {
        await using var host = await StartAsync();

        using var response = await host.Client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
