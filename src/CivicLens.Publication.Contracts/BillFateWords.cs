namespace CivicLens.Publication.Contracts;

/// <summary>
/// The one owner of the fate words of a bill: how far it got, from the stored <see cref="BillFurthestStage"/>, and the rule for when a bill row shows it.
/// The words never call a bill a success or a failure. The precedent is <see cref="BillStatusMeaning"/>, which owns the words of the latest action.
/// </summary>
public static class BillFateWords
{
    /// <summary>The qualifier of a bill of the current Congress. A page prints it once beside the stage counts and once on each fate row.</summary>
    public const string OpenCongress = "Congress still in session; this can change.";

    public static string Of(BillFurthestStage stage) => stage switch
    {
        BillFurthestStage.Introduced => "Introduced. No chamber has passed it.",
        BillFurthestStage.PassedOneChamber => "Passed one chamber.",
        BillFurthestStage.PassedBothChambers => "Passed both chambers.",
        BillFurthestStage.BecameLaw => "Became law.",
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "The furthest stage of the bill is not known.")
    };

    /// <summary>The fate words of a bill row, or null when the row shows no fate. A row shows its fate only when the furthest stage goes past the stage of its
    /// latest action, for example a bill that passed the House and then went back to committee. A null stage shows nothing.</summary>
    public static string? Row(BillFurthestStage? furthest, BillStatusStage latest) =>
        furthest is { } stage && Rank(stage) > Rank(latest) ? Of(stage) : null;

    /// <summary>The stored stage, or null when it is not known or when the pinned status goes past it. A stage that lags the status cannot be trusted, so a page counts it as unknown.</summary>
    public static BillFurthestStage? ConsistentStage(BillFurthestStage? furthest, BillStatusStage latest) =>
        furthest is { } stage && Rank(stage) >= Rank(latest) ? stage : null;

    /// <summary>True when the stage is past one chamber: the bill passed a chamber or went further. The base rate numerator rule. The snapshot writer calls it.</summary>
    public static bool PassedChamber(BillFurthestStage stage) => Rank(stage) >= 1;

    /// <summary>The stage of the latest action. A missing action ranks as <see cref="BillStatusStage.Other"/>.</summary>
    public static BillStatusStage LatestStage(string? latestAction, string billType) =>
        latestAction is null ? BillStatusStage.Other : BillStatusMeaning.StageOf(latestAction, billType);

    private static int Rank(BillFurthestStage stage) => stage switch
    {
        BillFurthestStage.Introduced => 0,
        BillFurthestStage.PassedOneChamber => 1,
        BillFurthestStage.PassedBothChambers => 2,
        BillFurthestStage.BecameLaw => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "The furthest stage of the bill is not known.")
    };

    // A waiting, reported, or unmatched status names no passage, so it ranks with an introduced bill.
    private static int Rank(BillStatusStage stage) => stage switch
    {
        BillStatusStage.InCommittee or BillStatusStage.Other => 0,
        BillStatusStage.PassedHouse or BillStatusStage.PassedSenate => 1,
        BillStatusStage.BecameLaw => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(stage), stage, "The bill status stage is not known.")
    };
}
