using CivicLens.Publication.Contracts;

namespace CivicLens.Tests.Publication.Contracts;

public sealed class BillHistoryRulesTests
{
    private const string ResolvingDifferences = "ResolvingDifferences";
    private const string HousePassed = "Passed/agreed to in House: On passage Passed by the Yeas and Nays: 262 - 159 (Roll no. 308).";
    private const string SenatePassed = "Passed Senate with an amendment by Unanimous Consent.";
    private const string Referral = "Referred to the Committee on Finance.";

    private static BillHistoryAction Action(string text, string? type = null) => new(text, type);

    [Fact]
    public void ABillWithOnlyItsIntroductionAndAReferralStaysIntroduced()
    {
        Assert.Equal(BillFurthestStage.Introduced, BillHistoryRules.FurthestStage([]));
        Assert.Equal(BillFurthestStage.Introduced, BillHistoryRules.FurthestStage([Action("Introduced in House"), Action(Referral)]));
    }

    [Theory]
    [InlineData(HousePassed)]
    [InlineData("Passed/agreed to in House: On motion to suspend the rules and pass Passed by voice vote.")]
    [InlineData(SenatePassed)]
    public void AKnownPassageInOneChamberGivesPassedOneChamber(string text) =>
        Assert.Equal(BillFurthestStage.PassedOneChamber, BillHistoryRules.FurthestStage([Action(text)]));

    [Fact]
    public void AReferralAfterAPassageNeverLowersTheStageBecauseTheLatestActionHidesTheProgressOfMostBillsThatMoved()
    {
        Assert.Equal(BillFurthestStage.PassedOneChamber, BillHistoryRules.FurthestStage([Action(HousePassed), Action(Referral)]));
        Assert.Equal(BillFurthestStage.PassedBothChambers, BillHistoryRules.FurthestStage([Action(HousePassed), Action(SenatePassed), Action(Referral)]));
    }

    [Fact]
    public void APassageThatResolvesDifferencesDoesNotCountAsAPassage()
    {
        var resolving = Action("Passed/agreed to in House: On passage Passed by the Yeas and Nays: 220 - 210 (Roll no. 99).", ResolvingDifferences);

        Assert.Equal(BillFurthestStage.Introduced, BillHistoryRules.FurthestStage([resolving]));
        Assert.Equal(BillFurthestStage.PassedOneChamber, BillHistoryRules.FurthestStage([Action(SenatePassed), resolving]));
    }

    [Fact]
    public void TwoPassagesInTheSameChamberStayAtOneChamber() =>
        Assert.Equal(BillFurthestStage.PassedOneChamber, BillHistoryRules.FurthestStage([Action(HousePassed), Action("Passed/agreed to in House: On motion to suspend the rules and pass Passed by voice vote.")]));

    [Theory]
    [InlineData("Resolving differences -- House actions: On motion that the House agree to the Senate amendments Agreed to by voice vote.")]
    [InlineData("Presented to President.")]
    public void AnAgreementToTheOtherChambersChangesOrAPresentationToThePresidentGivesPassedBothChambers(string text) =>
        Assert.Equal(BillFurthestStage.PassedBothChambers, BillHistoryRules.FurthestStage([Action(text, ResolvingDifferences)]));

    [Fact]
    public void ADisagreementWithTheOtherChambersChangesNeverGivesPassedBothChambers() =>
        Assert.Equal(BillFurthestStage.Introduced, BillHistoryRules.FurthestStage(
            [Action("Resolving differences -- House actions: On motion that the House disagree to the Senate amendments Agreed to by voice vote.", ResolvingDifferences)]));

    [Fact]
    public void AVetoIsAStepAndNotAStage() =>
        Assert.Equal(BillFurthestStage.PassedBothChambers, BillHistoryRules.FurthestStage([Action(HousePassed), Action(SenatePassed), Action("Presented to President."), Action("Vetoed by President.")]));

    [Fact]
    public void AnActionThatStatesAPublicLawNumberGivesBecameLawEvenWhenAReferralComesLater()
    {
        Assert.Equal(BillFurthestStage.BecameLaw, BillHistoryRules.FurthestStage([Action("Presented to President."), Action("Became Public Law No: 119-111."), Action(Referral)]));
        Assert.Equal(BillFurthestStage.PassedBothChambers, BillHistoryRules.FurthestStage([Action("Presented to President."), Action("Became Public Law No: 119-111 after the veto.")]));
    }

    [Theory]
    [InlineData("Passed/agreed to in House: On agreeing to the resolution Agreed to by voice vote.")]
    [InlineData("Passed/agreed to in House: On agreeing to the resolution, as amended Agreed to by the Yeas and Nays: 220 - 210 (Roll no. 99).")]
    [InlineData("Passed/agreed to in House: On motion to suspend the rules and agree to the resolution Agreed to by voice vote.")]
    [InlineData("Resolution agreed to in Senate without amendment by Unanimous Consent. (consideration: CR S1234)")]
    [InlineData("Passed/agreed to in Senate: Resolution agreed to in Senate without amendment by Unanimous Consent. (consideration: CR S1234)")]
    [InlineData("Passed/agreed to in Senate: Submitted in the Senate, considered, and agreed to without amendment by Unanimous Consent.")]
    [InlineData("Submitted in the Senate, considered, and agreed to without amendment by Unanimous Consent.")]
    public void AnAgreedSimpleResolutionReadsPassedOneChamberAndNeverIntroduced(string text) =>
        Assert.Equal(BillFurthestStage.PassedOneChamber, BillHistoryRules.FurthestStage([Action(text)]));

    [Fact]
    public void AConcurrentResolutionAgreedInBothChambersReadsPassedBothChambers() =>
        Assert.Equal(BillFurthestStage.PassedBothChambers, BillHistoryRules.FurthestStage([
            Action("Passed/agreed to in House: On agreeing to the resolution Agreed to by voice vote."), Action("Resolution agreed to in Senate without amendment by Unanimous Consent.")]));

    [Theory]
    [InlineData("Failed of passage/not agreed to in House: On agreeing to the resolution Failed by the Yeas and Nays: 200 - 210 (Roll no. 99).")]
    [InlineData("Passed/agreed to in House: On agreeing to the Smith amendment Agreed to by voice vote.")]
    [InlineData("Failed of passage/not agreed to in Senate: Failed of passage in Senate by Yea-Nay Vote. 40 - 50 (Record Vote No. 9).")]
    [InlineData("Motion to proceed to consideration of resolution agreed to in Senate.")]
    public void AFailedResolutionOrAnAmendmentNeverCountsAsAPassage(string text) =>
        Assert.Equal(BillFurthestStage.Introduced, BillHistoryRules.FurthestStage([Action(text)]));

    [Fact]
    public void TheStepRuleStaysUnchangedForResolutionsBecauseTheirStepWordingIsAnotherDecision() =>
        Assert.Null(BillHistoryRules.PassedIn(Action("Passed/agreed to in House: On agreeing to the resolution Agreed to by voice vote.")));
}
