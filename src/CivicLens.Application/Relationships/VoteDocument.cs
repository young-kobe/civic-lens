using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace CivicLens.Application.Relationships;

/// <summary>A roll-call vote reduced to the bill it concerns and the text that describes it. It reads a Senate <c>roll_call_vote</c> file and a House vote file.</summary>
public sealed partial record VoteDocument(string Bill, string Text)
{
    private static readonly string[] SenateFields = ["vote_question_text", "vote_document_text", "vote_result_text"];
    private static readonly string[] HouseFields = ["legis-num", "vote-question", "vote-desc", "vote-result"];

    [GeneratedRegex("[^a-z0-9]")]
    private static partial Regex NonAlphanumeric();

    public static VoteDocument Read(byte[] voteXml)
    {
        var root = LegislativeXml.Parse(voteXml);
        return root.Name.LocalName == "roll_call_vote" ? FromSenate(root) : FromHouse(root.Element("vote-metadata") ?? throw Missing("vote-metadata"));
    }

    private static VoteDocument FromSenate(XElement root)
    {
        var measure = FirstNonEmpty(LegislativeXml.DirectText(root.Elements("amendment").Elements("amendment_to_document_number").FirstOrDefault()),
            LegislativeXml.DirectText(root.Elements("document").Elements("document_name").FirstOrDefault()));
        return Create(root, "congress", measure, SenateFields);
    }

    private static VoteDocument FromHouse(XElement metadata) => Create(metadata, "congress", LegislativeXml.DirectText(metadata.Element("legis-num")), HouseFields);

    private static VoteDocument Create(XElement root, string congressField, string measure, string[] fields)
    {
        var congress = root.Element(congressField) is { } element ? LegislativeXml.DirectText(element) : throw Missing(congressField);
        var bill = congress + NonAlphanumeric().Replace(measure.ToLowerInvariant(), "");
        return new VoteDocument(bill, string.Join(' ', fields.Select(field => LegislativeXml.DirectText(root.Element(field)))));
    }

    private static string FirstNonEmpty(string first, string second) => first.Length > 0 ? first : second;

    private static InvalidDataException Missing(string name) => new($"The vote file has no {name} element.");
}
