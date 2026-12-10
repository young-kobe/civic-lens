using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The fixed cases and the dated documents they search. The order of editions and votes is the insertion order of the index, which breaks score and id ties.</summary>
public sealed record RetrievalCaseSet(ImmutableArray<RetrievalCase> Cases, ImmutableArray<DatedDocument> Editions, ImmutableArray<DatedDocument> Votes)
{
    public IEnumerable<string> DocumentFiles => Editions.Concat(Votes).Select(document => $"{document.Key}.xml");
}

/// <summary>A bill edition or a vote with the date it became public. <paramref name="Key"/> is the file name without <c>.xml</c>.</summary>
public sealed record DatedDocument(string Key, DateOnly Date);
