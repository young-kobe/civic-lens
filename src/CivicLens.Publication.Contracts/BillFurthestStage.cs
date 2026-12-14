namespace CivicLens.Publication.Contracts;

/// <summary>The furthest point that the action history of a bill reached. A veto is a step of the history, not a stage. <see cref="BillHistoryRules"/> owns the rule that picks it.</summary>
public enum BillFurthestStage
{
    Introduced,
    PassedOneChamber,
    PassedBothChambers,
    BecameLaw
}
