using CivicLens.Publication.Contracts;

namespace CivicLens.Application.Publication;

/// <summary>The key of a published bill history with no furthest stage, with the actions that <see cref="BillHistoryRules.FurthestStage"/> reads.</summary>
public sealed record BillHistoryStageGap(string DetailJobId, int ProjectionVersion, IReadOnlyList<BillHistoryAction> Actions)
{
    public BillFurthestStage Stage => BillHistoryRules.FurthestStage(Actions);
}
