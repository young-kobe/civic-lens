using System.Globalization;
using System.Text;
using CivicLens.Application.Collection.Bills;

namespace CivicLens.Application.Relationships;

/// <summary>Reads the bill metadata file of a bundle. A line holds <c>congress|type|number|date|title|policy area|summary</c>. Stage 1 uses the key, the date and the title only.</summary>
public static class BillMetadataFile
{
    public const string Name = "release-1533-bill-texts.tsv";

    private const int FieldCount = 7;

    public static IReadOnlyList<BillRecord> Read(byte[] content)
    {
        try
        {
            var lines = new UTF8Encoding(false, true).GetString(content).Split('\n');
            return [.. lines.Select((line, index) => (Line: line.TrimEnd('\r'), Number: index + 1)).Where(item => item.Line.Length > 0)
                .Select(item => ReadLine(item.Line, item.Number))];
        }
        catch (DecoderFallbackException)
        {
            throw new RetrievalBundleException($"{Name} is not valid UTF-8.");
        }
    }

    private static BillRecord ReadLine(string line, int lineNumber)
    {
        var fields = line.Split('|');
        if (fields.Length != FieldCount || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var congress)
            || CongressBillListItem.NormalizeType(fields[1]) is not { } type || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || !DateOnly.TryParseExact(fields[3], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new RetrievalBundleException($"Line {lineNumber} of {Name} is not a bill record.");
        return new BillRecord($"{congress}{type}{number}", date, fields[4]);
    }
}
