using System.Collections.Immutable;
using CivicLens.Application.Relationships;

namespace CivicLens.Tests.Application.Relationships;

public sealed class RetrievalCoverageTests
{
    private static readonly DateOnly Cutoff = new(2025, 1, 20);

    [Fact]
    public void EveryCaseStaysInExactlyOneOfAnswerableOrInsufficient()
    {
        RetrievalCaseReport[] cases =
        [
            Case(["roll7"], covered: true),
            Case(["roll7", "roll3"], covered: false),
            Case(["roll3"], covered: false),
            Case([], covered: false),
            Case([], covered: false)
        ];

        var coverage = RetrievalCoverage.Of(cases);

        Assert.Equal(3, coverage.Answerable);
        Assert.Equal(2, coverage.Insufficient);
        Assert.Equal(cases.Length, coverage.Answerable + coverage.Insufficient);
    }

    [Fact]
    public void AnAnswerableCaseThatIsNotCoveredStillCountsAsAnswerable()
    {
        var noAnchorNoCandidates = Case(["roll7"], covered: false);

        var coverage = RetrievalCoverage.Of([noAnchorNoCandidates]);

        Assert.Equal(new RetrievalCoverage(Answerable: 1, Covered: 0, Insufficient: 0), coverage);
    }

    [Fact]
    public void CoveredNeverExceedsAnswerableBecauseAnInsufficientCaseIsNeverCovered()
    {
        RetrievalCaseReport[] cases = [Case(["roll7"], covered: true), Case(["roll3"], covered: true), Case([], covered: false)];

        var coverage = RetrievalCoverage.Of(cases);

        Assert.Equal(2, coverage.Covered);
        Assert.True(coverage.Covered <= coverage.Answerable);
    }

    [Fact]
    public void AnEmptyCaseListGivesZeros()
    {
        Assert.Equal(new RetrievalCoverage(0, 0, 0), RetrievalCoverage.Of([]));
    }

    private static RetrievalCaseReport Case(string[] gold, bool covered) =>
        new("case", Cutoff, "quote", [], [.. gold], [], [], covered, new string('a', 64));
}
