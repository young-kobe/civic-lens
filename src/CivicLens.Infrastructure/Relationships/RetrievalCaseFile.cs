using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using CivicLens.Application.Relationships;

namespace CivicLens.Infrastructure.Relationships;

/// <summary>Reads <c>cases.json</c>. Each retrieval case is an array: name, cutoff date, source file, label, quote, gold ids.</summary>
internal static class RetrievalCaseFile
{
    public static RetrievalCaseSet Parse(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return new RetrievalCaseSet([.. root.GetProperty("retrieval").EnumerateArray().Select(ReadCase)],
            ReadDocuments(root.GetProperty("editions")), ReadDocuments(root.GetProperty("votes")));
    }

    private static RetrievalCase ReadCase(JsonElement row) =>
        new(row[0].GetString()!, ReadDate(row[1]), row[2].GetString()!, row[3].GetString()!, row[4].GetString()!,
            [.. row[5].EnumerateArray().Select(gold => gold.GetString()!)]);

    private static ImmutableArray<DatedDocument> ReadDocuments(JsonElement dates) =>
        [.. dates.EnumerateObject().Select(entry => new DatedDocument(entry.Name, ReadDate(entry.Value)))];

    private static DateOnly ReadDate(JsonElement value) => DateOnly.ParseExact(value.GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
