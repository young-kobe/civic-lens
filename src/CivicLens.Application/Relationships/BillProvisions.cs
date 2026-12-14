using System.Xml.Linq;

namespace CivicLens.Application.Relationships;

/// <summary>The top-level sections of one bill edition and their words. A section quoted inside an amendment belongs to its enclosing section.</summary>
public static class BillProvisions
{
    public static IReadOnlyList<(string Number, string[] Words)> Read(byte[] editionXml)
    {
        var sections = TopLevelSections(LegislativeXml.Parse(editionXml)).ToList();
        var numbers = sections.Select(section => LegislativeXml.DirectText(section.Element("enum")).Trim().TrimEnd('.')).ToList();
        var counts = numbers.GroupBy(number => number, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        return [.. sections.Select((section, index) => (UniqueNumber(numbers[index], counts[numbers[index]], index + 1), TextWords.Of(LegislativeXml.JoinedText(section))))];
    }

    private static string UniqueNumber(string number, int occurrences, int position) =>
        number.Length == 0 || occurrences > 1 ? $"{number}@{position}" : number;

    private static IEnumerable<XElement> TopLevelSections(XElement element)
    {
        if (element.Name.LocalName == "section") return [element];
        if (element.Name.LocalName == "quoted-block") return [];
        return element.Elements().SelectMany(TopLevelSections);
    }
}
