using CivicLens.Application.Collection;
using CivicLens.Application.Statements;
using CivicLens.Core.Analysis;
using CivicLens.Tests.Application.Analysis;
using CivicLens.Tests.Fixtures;
using static CivicLens.Tests.Fixtures.StatementDraftFixtures;

namespace CivicLens.Tests.Application.Statements;

public sealed class StatementCodeApprovalTests
{
    private static readonly DateTimeOffset BothCovered = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    private static CollectionConfigurationRevision OwnOfficeOf(string personId) => CollectionConfigurationRevision.Create(OwnOffice(personId));

    [Fact]
    public async Task ADraftOfTheOwnOfficeSourceThatPassesEveryCheckIsApprovedByCode()
    {
        var store = await DraftAsync(DraftEvidence(configuration: OwnOfficeOf(Warren)), Output());

        Assert.Equal([store.Evidence.Article.CandidateId], store.CodeApproved);
    }

    [Fact]
    public async Task AShortReleaseOfTheOwnOfficeIsApprovedByCodeFromItsCheckedSourceWithNoGradeCheckBecauseNoModelWroteIt()
    {
        const string hardText = "Bipartisan appropriations reauthorization notwithstanding\nSenator Warren characterized intergovernmental administrative " +
            "accountability considerations. Senator Warren said, \"Comprehensive infrastructure revitalization necessitates extraordinary interdepartmental collaboration.\"\n";
        var store = await DraftAsync(DraftEvidence(configuration: OwnOfficeOf(Warren)), "{}", hardText);

        Assert.Equal("civic-lens:code", Assert.Single(store.Revisions).AuthorSubject);
        Assert.Equal([store.Evidence.Article.CandidateId], store.CodeApproved);
    }

    [Fact]
    public async Task AShortReleaseOfTheOwnOfficeThatQuotesAnotherPersonWaitsForAPersonLikeAModelDraftWithOtherSpeakers()
    {
        var quotesOwner = await DraftAsync(DraftEvidence(configuration: OwnOfficeOf(Warren)), "{}", ShortRelease);
        var quotesOther = await DraftAsync(DraftEvidence(configuration: OwnOfficeOf(Warren)), "{}", ShortRelease.Replace("said Senator Warren", "said Jo Rivera"));

        Assert.Equal([quotesOwner.Evidence.Article.CandidateId], quotesOwner.CodeApproved);
        Assert.Equal("civic-lens:code", Assert.Single(quotesOther.Revisions).AuthorSubject);
        Assert.Empty(quotesOther.Revisions.Single().SpeakerOfficialIds);
        Assert.Empty(quotesOther.CodeApproved);
    }

    [Fact]
    public async Task AShortReleaseFromASourceWithoutOfficeOfWaitsForAPersonLikeAModelDraft()
    {
        var store = await DraftAsync(DraftEvidence(configuration: SpeakerRevision()), "{}", ShortRelease);

        Assert.Equal("civic-lens:code", Assert.Single(store.Revisions).AuthorSubject);
        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public async Task ARedraftOfAStaleModelDraftRunsTheCodeApprovalChecksAgainSoAPassingRevisionIsApprovedByCode()
    {
        var store = await DraftAsync(DraftEvidence(existingDraft: new(1, IsStaleModelDraft: true), configuration: OwnOfficeOf(Warren)), Output());

        Assert.Equal(2, Assert.Single(store.Revisions).RevisionNumber);
        Assert.Equal([store.Evidence.Article.CandidateId], store.CodeApproved);
    }

    [Fact]
    public async Task ARedraftThatFailsTheCodeApprovalChecksWaitsForAPersonLikeANewDraft()
    {
        var store = await DraftAsync(DraftEvidence(existingDraft: new(1, IsStaleModelDraft: true), configuration: OwnOfficeOf(Warren)),
            Output(otherSpeakers: ["Jo Rivera"]));

        Assert.Equal(2, Assert.Single(store.Revisions).RevisionNumber);
        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public async Task ADraftFromASourceWithoutOfficeOfWaitsForAPersonBecauseCoverageIsNotAuthorship()
    {
        var store = await DraftAsync(DraftEvidence(configuration: SpeakerRevision()), Output());

        Assert.Empty(store.CodeApproved);
        Assert.Single(store.Revisions);
    }

    [Fact]
    public async Task ADraftFromTheOfficeOfAnotherPersonWaitsForAPersonBecauseTheSpeakerIsNotTheOwner()
    {
        var shared = Configuration();
        var markeysOffice = CollectionConfigurationRevision.Create(shared with { Sources = [shared.Sources[0] with { OfficeOf = Markey }] });

        var store = await DraftAsync(DraftEvidence(configuration: markeysOffice), Output());

        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public async Task ADraftWithANamedOtherSpeakerWaitsForAPerson()
    {
        var store = await DraftAsync(DraftEvidence(configuration: OwnOfficeOf(Warren)), Output(otherSpeakers: ["Jo Rivera"]));

        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public async Task ADraftThatNamesAnotherCoveredOfficialAsSpeakerWaitsForAPerson()
    {
        var evidence = DraftEvidence(observed: BothCovered, configuration: OwnOfficeOf(Warren));

        var store = await DraftAsync(evidence, Output(speakers: [Warren, Markey]));

        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public async Task ADraftWhoseDateIsOnTheCaptureDayIsApprovedByCodeBecauseTheQuoteStatesIt()
    {
        var store = await DraftAsync(DatedEvidence(), Output(date: ("2026-10-03", "WASHINGTON, October 3, 2026")));

        Assert.Equal([store.Evidence.Article.CandidateId], store.CodeApproved);
        Assert.NotNull(Assert.Single(store.Revisions).StatementDate);
    }

    [Fact]
    public async Task ADraftWhoseDateIsSevenDaysBeforeCaptureIsApprovedByCode()
    {
        var store = await DraftAsync(DatedEvidence(), Output(date: ("2026-09-26", "September 26, 2026"), quotes: ["a rent cap for tenants"]),
            Article.Replace("October 3, 2026", "September 26, 2026", StringComparison.Ordinal));

        Assert.Single(store.CodeApproved);
    }

    [Fact]
    public async Task ADraftWhoseDateIsMoreThanSevenDaysBeforeCaptureWaitsForAPerson()
    {
        var store = await DraftAsync(DatedEvidence(), Output(date: ("2026-09-25", "September 25, 2026")),
            Article.Replace("October 3, 2026", "September 25, 2026", StringComparison.Ordinal));

        Assert.Empty(store.CodeApproved);
        Assert.Single(store.Revisions);
    }

    [Theory]
    [InlineData("Warren backs rent cap\nSeptember 17, 2026\nPress Release", "2026-09-17", "September 17, 2026")]
    [InlineData("Warren backs rent cap\nWashington, September 15, 2026 | Press Office", "2026-09-15", "Washington, September 15, 2026")]
    [InlineData("Warren backs rent cap\nWednesday, September 2, 2026", "2026-09-02", "Wednesday, September 2, 2026")]
    public async Task AnOlderDraftWithAStandaloneHeaderDatelineIsApprovedByCode(string header, string date, string cited)
    {
        var fullText = header + "\n" + Article;
        var store = await DraftAsync(DatedEvidence(), Output(date: (date, cited)), fullText);

        Assert.Equal([store.Evidence.Article.CandidateId], store.CodeApproved);
        Assert.Equal(DateOnly.Parse(date), Assert.Single(store.Revisions).StatementDate);
    }

    [Theory]
    [InlineData("Warren backs rent cap\nThe program began on September 17, 2020.\n", "2020-09-17", "The program began on September 17, 2020.")]
    [InlineData("Warren backs rent cap\nPassed on September 17, 2020\n", "2020-09-17", "Passed on September 17, 2020")]
    [InlineData("Warren backs rent cap\nWhen Congress passed the housing act on July 30, 1965, it set limits.\n", "1965-07-30", "July 30, 1965")]
    public async Task AnOlderHistoricalDateInsideBodyProseOrAFullSentenceCitationStillWaitsForAPerson(string header, string date, string cited)
    {
        var store = await DraftAsync(DatedEvidence(), Output(date: (date, cited)), header + Article);

        Assert.Empty(store.CodeApproved);
        Assert.Single(store.Revisions);
    }

    [Fact]
    public async Task AnOlderStandaloneDatePastTheHeaderZoneStillWaitsForAPerson()
    {
        var lateDateArticle = Article + "\n" + new string('x', StatementHeaderDate.MaximumHeaderOffset) + "\nSeptember 17, 2026\n";
        var store = await DraftAsync(DatedEvidence(), Output(date: ("2026-09-17", "September 17, 2026")), lateDateArticle);

        Assert.Empty(store.CodeApproved);
        Assert.Single(store.Revisions);
    }

    [Fact]
    public void MatchesUrlDateAcceptsMatchingYearMonthDayPathSegmentsAndRejectsMismatches()
    {
        Assert.True(StatementHeaderDate.MatchesUrlDate(new(2026, 9, 17), "https://office.house.gov/2026/09/17/rent-cap-release/"));
        Assert.True(StatementHeaderDate.MatchesUrlDate(new(2026, 9, 7), "https://office.house.gov/2026/9/7/rent-cap-release/"));
        Assert.False(StatementHeaderDate.MatchesUrlDate(new(2026, 9, 17), "https://office.house.gov/2026/09/18/rent-cap-release/"));
        Assert.False(StatementHeaderDate.MatchesUrlDate(new(2026, 9, 17), "https://office.house.gov/media/press-releases/rent-cap"));
    }

    [Fact]
    public async Task ADraftWhoseDateIsAfterTheCaptureDayWaitsForAPerson()
    {
        var store = await DraftAsync(DatedEvidence(), Output(date: ("2026-10-05", "October 5, 2026")),
            Article.Replace("October 3, 2026", "October 5, 2026", StringComparison.Ordinal));

        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public void ThePersonPathStillRefusesAnAiDateBecauseOnlyCodeMayAcceptADateItRead()
    {
        var evidence = DatedEvidence();
        var revision = StatementDraftResolver.Resolve(Output(date: ("2026-10-03", "WASHINGTON, October 3, 2026")), evidence,
            Officials(Warren), DateTimeOffset.UnixEpoch).Revision!;

        Assert.Throws<ArgumentException>(() => Allowed().RequireApprovable(revision, evidence.Article.Extraction));
    }

    [Fact]
    public async Task ADraftFromABillOrVotePassWithNoTrackedIssueIsApprovedByCode()
    {
        var carryOver = new StatementGateCarryOver([], [StatementGateFixtures.HousingArea], GatePassed: true);

        var store = await DraftAsync(DraftEvidence(carryOver: carryOver, configuration: OwnOfficeOf(Warren)), Output());

        Assert.Single(store.CodeApproved);
        Assert.Empty(Assert.Single(store.Revisions).IssueIds);
    }

    [Theory]
    [InlineData(StatementGateReasons.FailedOpen)]
    [InlineData(StatementGateReasons.OverByteCap)]
    public async Task ADraftQueuedAfterAGateThatVerifiedNothingWaitsForAPerson(string reason)
    {
        var carryOver = StatementGateCarryOver.From(GateRunOf(reason));

        var store = await DraftAsync(DraftEvidence(carryOver: carryOver, configuration: OwnOfficeOf(Warren)), Output());

        Assert.Empty(store.CodeApproved);
    }

    [Fact]
    public void ADraftIssueWithoutAVerifiedGateQuoteIsNotApprovedByCode()
    {
        var evidence = DraftEvidence(carryOver: new([], [StatementGateFixtures.HousingArea], GatePassed: true), configuration: OwnOfficeOf(Warren));
        var revision = StatementDraftResolver.Resolve(Output(), evidence, Officials(Warren), DateTimeOffset.UnixEpoch).Revision! with
        {
            IssueIds = [StatementGateFixtures.RentIssue]
        };

        Assert.Equal(StatementCodeApproval.IssueNotInGate, StatementCodeApproval.Check(evidence, Allowed(), Warren, revision).Failure);
    }

    [Fact]
    public void AGateThatDidNotPassGivesItsOwnReasonSoAPersonSeesWhyCodeHeldTheDraft()
    {
        var evidence = DraftEvidence(carryOver: StatementGateCarryOver.None, configuration: OwnOfficeOf(Warren));
        var revision = StatementDraftResolver.Resolve(Output(), evidence, Officials(Warren), DateTimeOffset.UnixEpoch).Revision!;

        Assert.Equal(StatementCodeApproval.GateNotPassed, StatementCodeApproval.Check(evidence, Allowed(), Warren, revision).Failure);
    }

    [Fact]
    public void ASourceWithoutAnOfficeOwnerGivesTheSpeakerReasonSoAPersonSeesWhyCodeHeldTheDraft()
    {
        var evidence = DraftEvidence(configuration: OwnOfficeOf(Warren));
        var revision = StatementDraftResolver.Resolve(Output(), evidence, Officials(Warren), DateTimeOffset.UnixEpoch).Revision!;

        Assert.Equal(StatementCodeApproval.SpeakerIsNotOfficeOwner, StatementCodeApproval.Check(evidence, Allowed(), null, revision).Failure);
    }

    [Fact]
    public void ARuleThatAPersonApprovalEnforcesAlsoBlocksCodeApproval()
    {
        var evidence = DraftEvidence(configuration: OwnOfficeOf(Warren));
        var revision = StatementDraftResolver.Resolve(Output(), evidence, Officials(Warren), DateTimeOffset.UnixEpoch).Revision!;
        var narrower = new StatementAllowedSelections([], [StatementGateFixtures.RentIssue], [StatementGateFixtures.HousingArea]);

        Assert.False(StatementCodeApproval.Check(evidence, narrower, Warren, revision).Passed);
    }

    [Fact]
    public void CodeApprovesAStatementAtThirteenPointFiveAndHoldsOneAtFourteenPointOneWithTheOneApprovalMessage()
    {
        var evidence = DraftEvidence(configuration: OwnOfficeOf(Warren));
        var revision = StatementDraftResolver.Resolve(Output(), evidence, Officials(Warren), DateTimeOffset.UnixEpoch).Revision! with
        {
            Summary = GradePassages.Summary
        };

        Assert.True(StatementCodeApproval.Check(evidence, Allowed(), Warren, revision with { Headline = GradePassages.PassingHeadline }).Passed);
        Assert.Equal(GradePassages.ApprovalMessage,
            StatementCodeApproval.Check(evidence, Allowed(), Warren, revision with { Headline = GradePassages.FailingHeadline }).Failure);
    }

    private static StatementAllowedSelections Allowed() => new([Warren], [StatementGateFixtures.RentIssue], [StatementGateFixtures.HousingArea]);

    private static StatementDraftEvidence DatedEvidence() =>
        DraftEvidence(observed: new DateTimeOffset(2026, 10, 3, 12, 0, 0, TimeSpan.Zero), configuration: OwnOfficeOf(Warren));

    private static async Task<FakeStatementDraftStore> DraftAsync(StatementDraftEvidence evidence, string output, string? text = null)
    {
        if (text is not null) evidence = DraftEvidence(text, evidence.CarryOver, observed: evidence.Article.Extraction.SourceAttempt.ObservedAt,
            configuration: evidence.ConfigurationRevision);
        var store = new FakeStatementDraftStore(evidence);
        var model = new FakeStatementDraftModel().Draft(output);
        await AnalysisWorkers.StatementDrafting(store, new FakeAnalysisStatusStore(), model, new StatementDraftSettings(10_000_000, concurrency: 1),
            new FakeClock(DateTimeOffset.UnixEpoch)).ExecuteAsync(once: true);
        return store;
    }

    private static StatementGateRun GateRunOf(string reason)
    {
        var article = StatementGateFixtures.Evidence(Article);
        var run = new AnalysisRun(new string('a', 32), article.CandidateId, StatementGateTask.Task, StatementGateTask.TaskVersion,
            StatementGateTask.Model, StatementGateTask.PromptVersion, StatementGateTask.SchemaVersion, article.Extraction.TextSha256, null,
            AnalysisRunOutcome.Classified, AnalysisTokenUsage.None, 0, "end_turn", null, StatementGateFixtures.Output([StatementGateFixtures.HousingArea], 0.8, (StatementGateFixtures.RentIssue, "a rent cap")), [],
            "{}", DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        return new(run, StatementGateFixtures.Revision().Id, reason, [new(StatementGateFixtures.RentIssue, article.Extraction.ExtractionId, 0, 3)]);
    }
}
