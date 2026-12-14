using System.Text.RegularExpressions;

namespace CivicLens.Publication.Contracts;

/// <summary>
/// The one owner of the rules that read the action history of a bill: the passage in each chamber, the agreement to the changes of the other chamber, the
/// presentation to the President, a veto, and the furthest stage. Each rule reads one whole known shape of an action text from its start. A later action
/// never lowers the furthest stage, so a referral after a passage keeps the stage.
/// </summary>
public static partial class BillHistoryRules
{
    private const string ResolvingDifferences = "ResolvingDifferences";

    public static BillFurthestStage FurthestStage(IEnumerable<BillHistoryAction> actions)
    {
        var history = actions.ToArray();
        if (history.Any(action => BillStatusMeaning.PublicLawNumberOf(action.Text) is not null)) return BillFurthestStage.BecameLaw;
        var passed = history.Select(action => PassedIn(action) ?? ResolutionAgreedIn(action.Text)).OfType<PublishedChamber>().Distinct().Count();
        if (passed == 2 || history.Any(action => AgreedIn(action.Text) is not null || IsPresented(action.Text))) return BillFurthestStage.PassedBothChambers;
        return passed == 1 ? BillFurthestStage.PassedOneChamber : BillFurthestStage.Introduced;
    }

    /// <summary>The chamber that the action shows as passing the bill, or null. A passage that resolves differences between the chambers does not count.</summary>
    public static PublishedChamber? PassedIn(BillHistoryAction action) =>
        action.Type != ResolvingDifferences && Passage().Match(action.Text) is { Success: true } match ? Chamber(match.Groups["chamber"].Value) : null;

    /// <summary>
    /// The chamber that agrees to a resolution in the text, or null. Only the furthest stage reads this rule. The bill steps keep <see cref="PassedIn"/> alone,
    /// because their wording for an agreed resolution is a separate decision. A simple resolution has one chamber, so an agreement there is its passage.
    /// A text that starts with "Failed of passage" or "not agreed to" never matches.
    /// </summary>
    private static PublishedChamber? ResolutionAgreedIn(string text) =>
        ResolutionAgreement().Match(text) is { Success: true } match ? Chamber(match.Groups["chamber"].Value) : null;

    /// <summary>The chamber that agrees to the changes of the other chamber in the text, or null. A text that says "disagree" or "not agreed" never counts.</summary>
    public static PublishedChamber? AgreedIn(string text) =>
        AgreedToChanges().Match(text) is { Success: true } match && AgreementHolds(text) ? Chamber(match.Groups["chamber"].Value) : null;

    public static bool IsPresented(string text) => PresentedText().IsMatch(text);

    public static bool IsVetoed(string text) => VetoedText().IsMatch(text);

    // The chamber group of each regex holds only "House" or "Senate".
    private static PublishedChamber Chamber(string name) => Enum.Parse<PublishedChamber>(name);

    private static bool AgreementHolds(string text) =>
        text.Contains("greed to", StringComparison.Ordinal) && !text.Contains("isagree", StringComparison.Ordinal) && !text.Contains("ot agreed", StringComparison.Ordinal);

    [GeneratedRegex(@"^(?:Passed/agreed to in (?<chamber>House|Senate): On (?:passage|motion to suspend the rules and pass)|Passed (?<chamber>House|Senate)\b)",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Passage();

    [GeneratedRegex(@"^(?:Passed/agreed to in (?<chamber>House|Senate): On (?:agreeing to|motion to suspend the rules and agree to) the (?:concurrent |joint )?resolution\b|(?:Passed/agreed to in Senate: )?(?:Resolution agreed to in (?<chamber>Senate)|Submitted in the (?<chamber>Senate), considered, and agreed to)\b)",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ResolutionAgreement();

    [GeneratedRegex(@"^Resolving differences -- (?<chamber>House|Senate) actions: .*?(?:agree to|concur in) the (?:Senate|House) amendments?",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AgreedToChanges();

    [GeneratedRegex(@"\APresented to President\.?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PresentedText();

    [GeneratedRegex(@"\AVetoed by President\.?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VetoedText();
}
