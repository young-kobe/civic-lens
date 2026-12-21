using System.Text.Json;
using CivicLens.Application.Publication;
using CivicLens.Core.Review;
using CivicLens.Host.Publication;
using CivicLens.Tests.Application.Publication;

namespace CivicLens.Tests.Host;

public sealed class RetiredReleaseRowsCommandTests
{
    [Fact]
    public async Task TheCommandAsksTheStoreForTheGivenLimitAndPrintsTheCountsAsJson()
    {
        var scenario = new PublicationScenario();
        var output = new StringWriter();

        var exit = await RetiredReleaseRowsCommand.ExecuteAsync(["releases", "retired", "prune", "7"], Prune(scenario), PublicationScenario.Owner,
            output, TextWriter.Null, CancellationToken.None);

        using var json = JsonDocument.Parse(output.ToString());
        Assert.Equal(0, exit);
        Assert.Equal([7], scenario.Publications.RowPruneLimits);
        Assert.Equal(0, json.RootElement.GetProperty("rowsDeleted").GetInt64());
        Assert.False(json.RootElement.GetProperty("moreRemain").GetBoolean());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("x")]
    public async Task ABadLimitPrintsTheUsageAndDeletesNothing(string limit)
    {
        var scenario = new PublicationScenario();
        var error = new StringWriter();

        var exit = await RetiredReleaseRowsCommand.ExecuteAsync(["releases", "retired", "prune", limit], Prune(scenario), PublicationScenario.Owner,
            TextWriter.Null, error, CancellationToken.None);

        Assert.Equal(2, exit);
        Assert.Empty(scenario.Publications.RowPruneLimits);
        Assert.Contains("releases retired prune <limit>", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyTheOwnerMayDeleteRowsSoAReviewerGetsAnErrorAndNoDelete()
    {
        var scenario = new PublicationScenario();
        var error = new StringWriter();

        var exit = await RetiredReleaseRowsCommand.ExecuteAsync(["releases", "retired", "prune", "1"], Prune(scenario), new ReviewActor("auth0|reviewer", ReviewRole.Reviewer),
            TextWriter.Null, error, CancellationToken.None);

        Assert.Equal(2, exit);
        Assert.Empty(scenario.Publications.RowPruneLimits);
    }

    private static PruneRetiredReleaseRows Prune(PublicationScenario scenario) => new(scenario.Publications, scenario.Releases);
}
