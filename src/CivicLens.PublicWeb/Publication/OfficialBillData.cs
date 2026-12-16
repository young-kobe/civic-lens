using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>One bill the official sponsored. <c>IntroducedOn</c> is the introduced date of the Congress.gov bill record, null until the backfill reaches the revision. <c>LatestAction</c> is the latest official action text, when the release pins one.</summary>
public sealed record OfficialBillData(string RecordId, string BillType, string? BillLine, string BillTitle, DateOnly? IntroducedOn, string? LatestAction, DateOnly? LatestActionOn)
{
    /// <summary>How far the bill got, from <c>public_api.bills.furthest_stage</c>. The official page reads it. It is null when the release pins no history or the backfill has not reached it.</summary>
    public BillFurthestStage? FurthestStage { get; init; }
}
