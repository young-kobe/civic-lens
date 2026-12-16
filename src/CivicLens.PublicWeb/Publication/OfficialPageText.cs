using CivicLens.PublicWeb.Components.Ui;
using CivicLens.Publication.Contracts;

namespace CivicLens.PublicWeb.Publication;

/// <summary>The one owner of the words and plain rules of the server-rendered official and President pages. Fixed text comes from the Mosaic v2 official and President pages.</summary>
public static class OfficialPageText
{
    public const string LinkMeaning = "A link does not mean the vote or bill matches the statement.";

    public const string NoLinks = "No reviewed links between their statements and their bills or votes yet.";

    public const string StatementsHeading = "What they said and how they voted";

    public const string BillCountsUnavailable = "Bill counts for this Congress are not available in this release.";

    public const string NothingToShow = "This page has no votes, bills or linked statements to show yet.";

    /// <summary>The id of the method note that explains the stage counts and the fate rows.</summary>
    public const string BillFateAnchor = "bill-fate";

    public const string ExecutiveBoxTitle = "What these documents are";

    public const string ExecutiveBox = "The President signs these documents. The Federal Register prints them, and Civic Lens copies each title and date from there. A title alone does not show what a document does, so each page links to the full text.";

    /// <summary>The lede of the header: party, role and place, then the tenure, then the end of the current term. The rules are <see cref="OfficeLede"/> and
    /// <see cref="OfficeTenure"/>. No tenure or term end shows when the release date is unknown, and no term end shows for a former member.</summary>
    public static string Lede(OfficialPageData data)
    {
        var role = data.Kind switch
        {
            PublishedOfficeKind.Senator => "senator",
            PublishedOfficeKind.Representative => OfficialSeat.HouseRole(data.State).ToLowerInvariant(),
            _ => "official"
        };
        var place = OfficeLede.LedePlace(data.State, data.District);
        if (data.PublishedOn is not { } publishedOn) return OfficeLede.Of(false, data.Party, role, place, data.Caucus) + ".";
        var ended = OfficeLede.HasEnded(data.TermEndsOn, publishedOn);
        string?[] sentences =
        [
            OfficeLede.Of(ended, data.Party, role, place, data.Caucus) + ".",
            OfficeTenure.Of(data.Terms, publishedOn),
            !ended && data.TermEndsOn is { } day ? $"Current term ends {Moment.Day(day)}." : null
        ];
        return string.Join(' ', sentences.OfType<string>());
    }

    /// <summary>The party figure of the page. One figure covers the page, so a member with two party lines shows the newest.</summary>
    public static OfficialPartyLineData? MainPartyLine(OfficialPageData data) =>
        data.PartyLines.OrderByDescending(line => line.LastVotedOn).ThenBy(line => line.Chamber).FirstOrDefault();

    public static string VotedOn(OfficialAttendanceData figure) =>
        $"roll calls voted on, of {PublishedWording.Count(figure.Held)} {figure.Chamber} roll calls on this site in the {CongressCalendar.Ordinal(figure.Congress)} Congress. The count includes procedural votes.";

    public static string PartyLineScope(OfficialPartyLineData line) =>
        $"cast with most {PublishedPartyNames.PartyOf(line.Chamber, line.Party)}, in the {CongressCalendar.Ordinal(line.Congress)} Congress.";

    public static string BillsSponsored(OfficialPageData data) =>
        $"bills and resolutions sponsored in the {CongressCalendar.Ordinal(data.BillsCongress!.Value)} Congress, counted in this release";

    /// <summary>The count of sponsored bills at each furthest stage, in stage order, for the bill figure. It covers exactly the bills of <see cref="BillsSponsored"/>.
    /// It is empty when the page has no bill figure or no sponsored bill, when the stage of any counted bill is not known, or when the counts do not add up to the
    /// sponsored count. The page then shows no stage count at all, never a partial count and never a zero in place of an unknown stage. It never shows a rate.</summary>
    public static (BillFurthestStage Stage, int Bills)[] BillStages(OfficialPageData data)
    {
        if (data.BillsCongress is null || data.SponsoredBills == 0) return [];
        if (data.BillStages.Any(count => count.Stage is null)) return [];
        if (data.BillStages.Sum(count => count.Bills) != data.SponsoredBills) return [];
        return [.. Enum.GetValues<BillFurthestStage>().Select(stage => (stage, data.BillStages.Where(count => count.Stage == stage).Sum(count => count.Bills)))];
    }

    /// <summary>The base rate sentence: how many of the bills on this site from the Congress of the page began in the chamber of the official, and how many of those passed a chamber.
    /// It is null when the release holds no snapshot for them, when no such bill exists, or when the stage of any such bill is not known, so the page then shows nothing.
    /// It never names the official, so it is never a rate for the official.</summary>
    public static string? BillBaseRate(OfficialPageData data) =>
        data.BillsCongress is { } congress && data.BillBaseRate is { Bills: > 0, UnknownStage: 0 } rate
            ? $"Of the {PublishedWording.Count(rate.Bills)} bills and resolutions on this site from the {CongressCalendar.Ordinal(congress)} Congress that began in the {rate.OriginChamber}, " +
              $"{PublishedWording.Count(rate.PassedChamber)} passed a chamber. This site tracks only some bills, so this is not the rate for all of Congress."
            : null;

    /// <summary>True when the bills of the page belong to the Congress of the release day or a later one, so their stage can still change.
    /// A page with no release day counts as open, so it never implies that a stage is final.</summary>
    public static bool BillsCongressOpen(OfficialPageData data) =>
        data.BillsCongress is { } congress && (data.PublishedOn is not { } day || congress >= CongressCalendar.CongressOn(day));

    /// <summary>The fate line of a bill row on the official page, from <see cref="BillFateWords.Row"/>, with the open Congress qualifier when <paramref name="congressOpen"/> is true. Null when the row shows no fate.</summary>
    public static string? BillFate(OfficialBillData bill, bool congressOpen)
    {
        if (BillFateWords.Row(bill.FurthestStage, BillFateWords.LatestStage(bill.LatestAction, bill.BillType)) is not { } fate) return null;
        return congressOpen ? $"{fate} {BillFateWords.OpenCongress}" : fate;
    }

    /// <summary>The lede of the vote strip. It names whose roll calls the squares are, how many, the Congress, and their order.</summary>
    public static string StripLede(string name, int count, int congress) =>
        $"Each square is one of the latest {count} roll {(count == 1 ? "call" : "calls")} of {name} in the {CongressCalendar.Ordinal(congress)} Congress, oldest on the left. Select a square to open that vote.";

    /// <summary>The label of one square: the day, the roll call, and the cast, then the break from the party when the cast went against most of it.
    /// It never holds the vote title, because the title can be AI text and the square has no room for its label.</summary>
    public static string MarkLabel(OfficialMarkData mark) =>
        $"{Moment.Day(mark.VotedOn)}, {VoteWords.RollCall(mark.Chamber, mark.RollCall)}: {PlainVoteWords.Cast(mark.Cast)}" +
        (mark.BreaksParty ? $". {AgainstParty(mark)}" : "");

    /// <summary>The legend words of the ring around a square whose cast went against most of the party, and the end of the label of that square.</summary>
    public static string AgainstParty(OfficialMarkData mark) => mark.Party is { } party
        ? "Voted " + VoteBreakers.AgainstMost(PublishedPartyNames.PartyOf(mark.Chamber, party))
        : throw new InvalidDataException("A cast against the party names the party.");

    public static string ExecutivePlural(PublishedExecutiveActionKind kind, int count) => (kind, count) switch
    {
        (PublishedExecutiveActionKind.ExecutiveOrder, 1) => "executive order",
        (PublishedExecutiveActionKind.ExecutiveOrder, _) => "executive orders",
        (PublishedExecutiveActionKind.Proclamation, 1) => "proclamation",
        (PublishedExecutiveActionKind.Proclamation, _) => "proclamations",
        (PublishedExecutiveActionKind.Notice, 1) => "presidential notice",
        (PublishedExecutiveActionKind.Notice, _) => "presidential notices",
        (PublishedExecutiveActionKind.Memorandum, 1) => "memorandum",
        (PublishedExecutiveActionKind.Memorandum, _) => "memorandums",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Executive action kind has no plural.")
    };

    public static string ExecutiveAnchor(PublishedExecutiveActionKind kind) => "type-" + kind.ToString().ToLowerInvariant();

    public static string ExecutiveHeading(PublishedExecutiveActionKind kind, int count) =>
        $"{char.ToUpperInvariant(ExecutivePlural(kind, 2)[0])}{ExecutivePlural(kind, 2)[1..]} ({count})";

    /// <summary>The meta parts of a bill row on the official page and on the record page: the introduced date when the bill record has one, then the latest official action when the release holds one.</summary>
    public static string[] BillMeta(OfficialBillData bill) => new[]
    {
        BillIntroducedWords.RowMeta(bill.IntroducedOn),
        BillLatestActionWords.Line(bill.LatestAction, bill.LatestActionOn, bill.BillType)
    }.OfType<string>().ToArray();

    /// <summary>The meta parts of an executive action row on the President page and on the record page: the type, then the signed date.</summary>
    public static string[] ExecutiveMeta(PublishedExecutiveActionKind kind, DateOnly signedOn) => [PublishedRecordLabels.ExecutiveActionKind(kind), $"Signed {Moment.Day(signedOn)}"];
}
