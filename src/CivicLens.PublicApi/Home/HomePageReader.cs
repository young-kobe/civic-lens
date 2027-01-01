using CivicLens.PublicWeb.Components.Ui;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;

namespace CivicLens.PublicApi.Home;

/// <summary>Maps the current public home answer to the server page.</summary>
public sealed class HomePageReader(HomeStore home, PublicBaseUrl? browserApiUrl)
{
    public string? BrowserApiRoot => browserApiUrl?.Join(string.Empty).TrimEnd('/');

    public async Task<HomePageData?> ReadAsync(CancellationToken cancellationToken)
    {
        if (await home.ReadAsync(includeExecutiveActions: false, cancellationToken) is not { } answer) return null;
        var featured = answer.FeaturedVote is { } vote
            ? new HomeFeaturedVoteData(vote.RecordId, vote.VotedOn, vote.Chamber, vote.Headline, vote.Label, vote.Summary,
                vote.TextOrigin, vote.ResultWords, vote.Yea, vote.Nay, vote.BillLine, vote.BillLineSource)
            : null;
        var votes = answer.Votes.Select(vote => new HomeVoteData(vote.RecordId, vote.VotedOn, vote.Chamber, vote.Headline, vote.Label,
            vote.TextOrigin, vote.ResultWords, TotalsOf(vote), vote.BillLine)
        { Alignment = vote.Alignment }).ToArray();
        var brief = answer.Brief is { } item ? new HomeBriefData(item.RecordId, item.Headline, item.Label, item.TextOrigin) : null;
        var issues = answer.Issues.Select(issue => new IssuesIndexItemData(
            issue.IssueId, issue.Name, issue.Congress, issue.SubstantiveVotes, issue.Bills)).ToArray();
        return new HomePageData(answer.Release, featured, votes, brief) { Issues = issues };
    }

    /// <summary>The chamber bar of a recent vote, as the bill page draws it: no half line, and no bar without all four counts.</summary>
    private static PartyBarData? TotalsOf(HomeVote vote) => vote is { Present: { } present, NotVoting: { } notVoting }
        ? VotePageView.ChamberBar(vote.Chamber, vote.Yea, vote.Nay, present, notVoting, VoteThreshold.None)
        : null;
}
