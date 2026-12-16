using CivicLens.Publication.Contracts;

namespace CivicLens.Tests.Publication.Contracts;

public sealed class BillFateWordsTests
{
    [Theory]
    [InlineData(BillFurthestStage.Introduced, "Introduced. No chamber has passed it.")]
    [InlineData(BillFurthestStage.PassedOneChamber, "Passed one chamber.")]
    [InlineData(BillFurthestStage.PassedBothChambers, "Passed both chambers.")]
    [InlineData(BillFurthestStage.BecameLaw, "Became law.")]
    public void EachStageHasTheExactWordsThatTheOwnerChose(BillFurthestStage stage, string expected)
    {
        Assert.Equal(expected, BillFateWords.Of(stage));
    }

    [Fact]
    public void NoFateWordCallsABillASuccessOrAFailure()
    {
        var words = Enum.GetValues<BillFurthestStage>().Select(BillFateWords.Of).Append(BillFateWords.OpenCongress).ToArray();

        foreach (var judgment in new[] { "died", "fail", "dead", "success" })
            Assert.DoesNotContain(words, text => text.Contains(judgment, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(BillFurthestStage.Introduced, BillStatusStage.InCommittee)]
    [InlineData(BillFurthestStage.Introduced, BillStatusStage.Other)]
    [InlineData(BillFurthestStage.PassedOneChamber, BillStatusStage.PassedHouse)]
    [InlineData(BillFurthestStage.PassedOneChamber, BillStatusStage.PassedSenate)]
    [InlineData(BillFurthestStage.BecameLaw, BillStatusStage.BecameLaw)]
    public void ARowWhoseLatestActionAlreadyShowsItsFurthestStageShowsNothingNew(BillFurthestStage furthest, BillStatusStage latest)
    {
        Assert.Null(BillFateWords.Row(furthest, latest));
    }

    [Theory]
    [InlineData(BillFurthestStage.PassedOneChamber, BillStatusStage.InCommittee, "Passed one chamber.")]
    [InlineData(BillFurthestStage.PassedOneChamber, BillStatusStage.Other, "Passed one chamber.")]
    [InlineData(BillFurthestStage.PassedBothChambers, BillStatusStage.PassedHouse, "Passed both chambers.")]
    [InlineData(BillFurthestStage.BecameLaw, BillStatusStage.Other, "Became law.")]
    public void ARowShowsItsFateWhenTheFurthestStageGoesPastItsLatestAction(BillFurthestStage furthest, BillStatusStage latest, string expected)
    {
        Assert.Equal(expected, BillFateWords.Row(furthest, latest));
    }

    [Fact]
    public void ABillThatPassedTheHouseAndWentBackToCommitteeShowsPassedOneChamberFromItsOwnStatusText()
    {
        var latest = BillStatusMeaning.StageOf("Referred to the House Committee on the Judiciary.", "hr");

        Assert.Equal("Passed one chamber.", BillFateWords.Row(BillFurthestStage.PassedOneChamber, latest));
    }

    [Fact]
    public void AnUnknownStageShowsNoFateText()
    {
        Assert.Null(BillFateWords.Row(null, BillStatusStage.InCommittee));
        Assert.Null(BillFateWords.Row(null, BillStatusStage.Other));
    }

    [Theory]
    [InlineData(BillFurthestStage.Introduced, BillStatusStage.InCommittee, BillFurthestStage.Introduced)]
    [InlineData(BillFurthestStage.PassedOneChamber, BillStatusStage.PassedHouse, BillFurthestStage.PassedOneChamber)]
    [InlineData(BillFurthestStage.PassedBothChambers, BillStatusStage.PassedSenate, BillFurthestStage.PassedBothChambers)]
    [InlineData(BillFurthestStage.BecameLaw, BillStatusStage.BecameLaw, BillFurthestStage.BecameLaw)]
    [InlineData(BillFurthestStage.Introduced, BillStatusStage.PassedHouse, null)]
    [InlineData(BillFurthestStage.PassedBothChambers, BillStatusStage.BecameLaw, null)]
    [InlineData(null, BillStatusStage.Other, null)]
    public void AStoredStageThatTheStatusGoesPastIsNotKnown(BillFurthestStage? furthest, BillStatusStage latest, BillFurthestStage? expected)
    {
        Assert.Equal(expected, BillFateWords.ConsistentStage(furthest, latest));
    }

    /// <summary>The base rate counts a bill as passed when its stage is past one chamber. The numerator and the stage rule must agree, so a later stage never drops out of it.</summary>
    [Theory]
    [InlineData(BillFurthestStage.Introduced, false)]
    [InlineData(BillFurthestStage.PassedOneChamber, true)]
    [InlineData(BillFurthestStage.PassedBothChambers, true)]
    [InlineData(BillFurthestStage.BecameLaw, true)]
    public void AStagePastOneChamberCountsAsPassedAChamber(BillFurthestStage stage, bool expected)
    {
        Assert.Equal(expected, BillFateWords.PassedChamber(stage));
    }

    [Fact]
    public void AMissingLatestActionRanksAsOtherAndAnActionReadsItsOwnStage()
    {
        Assert.Equal(BillStatusStage.Other, BillFateWords.LatestStage(null, "hr"));
        Assert.Equal(BillStatusMeaning.StageOf("Became Public Law No: 119-5.", "hr"), BillFateWords.LatestStage("Became Public Law No: 119-5.", "hr"));
    }
}
