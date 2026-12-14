using System.Text.RegularExpressions;
using CivicLens.PublicWeb.Components.Ui;
using CivicLens.PublicWeb.Publication;
using CivicLens.Publication.Contracts;

namespace CivicLens.PublicApi.Bills;

/// <summary>
/// The one owner of the steps of the bill page. Each rule reads one whole known shape of an official action text from its start. The step titles
/// are the approved phrases of the Mosaic v2 bill page and the owner approved phrases for the presentation to the President and a veto. Each of those two
/// steps shows the Congress.gov action date. The introduction step shows <see cref="BillIntroducedWords.Step"/>.
/// </summary>
public static partial class BillSteps
{
    public static BillStepData[] Of(BillRow bill, DateOnly? introducedOn, BillSponsorData? sponsor, IReadOnlyList<BillActionRow> actions)
    {
        var chamber = BillNumbers.ChamberOf(bill.BillType);
        var introduced = BillIntroducedWords.Step(introducedOn, sponsor?.Name);
        var steps = new List<BillStepData> { new($"Introduced in the {chamber}", introduced) { Chamber = chamber } };
        var ordered = actions.OrderBy(action => action.ActionDate).ThenBy(action => action.ActionTime).ThenBy(action => action.Position).ToArray();
        steps.AddRange(Passages(ordered));
        steps.AddRange(AgreedChanges(ordered));
        steps.AddRange(PresidentSteps(ordered));
        if (Law(ordered) is { } law) steps.Add(law);
        return [.. steps];
    }

    /// <summary>True when a step after the introduction happened in the Senate: a passage, an agreement to changes, or another floor step.
    /// The first step is always the introduction, so a bill that was only introduced in the Senate gives false.</summary>
    public static bool SenateActedAfterIntroduction(IEnumerable<BillStepData> steps) => steps.Skip(1).Any(step => step.Chamber == PublishedChamber.Senate);

    private static IEnumerable<BillStepData> Passages(BillActionRow[] ordered) => ordered
        .Select(action => (action, chamber: BillHistoryRules.PassedIn(Read(action))))
        .Where(item => item.chamber is not null)
        .DistinctBy(item => item.chamber)
        .Select(item => new BillStepData($"Passed the {item.chamber}", Detail(item.action)) { Chamber = item.chamber });

    private static IEnumerable<BillStepData> AgreedChanges(BillActionRow[] ordered) => ordered
        .Select(action => (action, chamber: BillHistoryRules.AgreedIn(action.Text)))
        .Where(item => item.chamber is not null)
        .DistinctBy(item => item.chamber)
        .Select(item => new BillStepData($"{item.chamber} agreed to the {(item.chamber == PublishedChamber.House ? "Senate" : "House")} changes", Detail(item.action))
        { Chamber = item.chamber });

    private static BillHistoryAction Read(BillActionRow action) => new(action.Text, action.Type);

    // Each step takes the first action whose complete text has the known shape, and shows the Congress.gov action date.
    private static IEnumerable<BillStepData> PresidentSteps(BillActionRow[] ordered)
    {
        if (ordered.FirstOrDefault(action => BillHistoryRules.IsPresented(action.Text)) is { } presented)
            yield return new("Presented to the President", Moment.Day(presented.ActionDate));
        if (ordered.FirstOrDefault(action => BillHistoryRules.IsVetoed(action.Text)) is { } vetoed)
            yield return new("Vetoed by the President", Moment.Day(vetoed.ActionDate));
    }

    /// <summary>The action whose complete text states the public law number, or null.</summary>
    public static BillActionRow? LawAction(IEnumerable<BillActionRow> actions) =>
        actions.FirstOrDefault(action => BillStatusMeaning.PublicLawNumberOf(action.Text) is not null);

    private static BillStepData? Law(BillActionRow[] ordered) => LawAction(ordered) is { } action
        ? new("Became law", $"{Moment.Day(action.ActionDate)}, Public Law {BillStatusMeaning.PublicLawNumberOf(action.Text)}")
        : null;

    private static string Detail(BillActionRow action)
    {
        var day = Moment.Day(action.ActionDate);
        if (VoteCount().Match(action.Text) is { Success: true } count)
            return $"{day}, vote of {count.Groups["yes"].Value} to {count.Groups["no"].Value}";
        if (VoiceVote().IsMatch(action.Text))
            return $"{day}, voice vote (no recorded member votes)";
        if (UnanimousConsent().IsMatch(action.Text))
            return $"{day}, unanimous consent (no recorded member votes)";
        if (WithoutObjection().IsMatch(action.Text))
            return $"{day}, without objection (no recorded member votes)";
        return day;
    }

    [GeneratedRegex(@"(?<![\d,])(?<yes>\d{1,3}) - (?<no>\d{1,3})(?!\d|,\d)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VoteCount();

    [GeneratedRegex(@"\bby voice vote\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex VoiceVote();

    [GeneratedRegex(@"\bby unanimous consent\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UnanimousConsent();

    [GeneratedRegex(@"\bwithout objection\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex WithoutObjection();
}
