using System.Collections.Immutable;
using CivicLens.Core.Statements;

namespace CivicLens.Application.Relationships;

/// <summary>Stage 1 of the pilot retrieval. It picks the bills that stage 2 searches: first the bills that the quote names, then the best matches of the quote to bill titles.
/// A bill dated after the cutoff of the case is never picked. Summaries are not searched.</summary>
public sealed class BillAnchors(RetrievalCorpus corpus)
{
    public const int MaxAnchors = 3;

    private readonly Dictionary<DateOnly, TitleIndex> indexes = [];

    private sealed record TitleIndex(HashSet<string> Keys, Bm25Index Index);

    public ImmutableArray<BillAnchor> Find(RetrievalCase retrievalCase)
    {
        var titles = TitlesAsOf(retrievalCase.Cutoff);
        var named = NamedBills(retrievalCase, titles.Keys).Select(key => new BillAnchor(key, BillAnchorSource.NamedBill));
        var matched = titles.Index.Rank(LexicalTerms.OfQuery(retrievalCase.Quote)).Select(key => new BillAnchor(key, BillAnchorSource.TitleMatch));
        return [.. named.Concat(matched).DistinctBy(anchor => anchor.Key, StringComparer.Ordinal).Take(MaxAnchors)];
    }

    private static IEnumerable<string> NamedBills(RetrievalCase retrievalCase, HashSet<string> eligible)
    {
        var congress = CongressOf(retrievalCase.Cutoff);
        return BillNumberFinder.FindWithSpans(retrievalCase.Quote)
            .Select(match => $"{congress}{RelationshipPairRule.BillTypeOf(match)}{match.Number}")
            .Where(eligible.Contains)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
    }

    /// <summary>A Congress starts on 3 January of an odd year. The two days of shift put 1 and 2 January of an odd year in the earlier Congress.</summary>
    private static int CongressOf(DateOnly date) => (date.AddDays(-2).Year - 1789) / 2 + 1;

    private TitleIndex TitlesAsOf(DateOnly cutoff)
    {
        if (indexes.TryGetValue(cutoff, out var titles)) return titles;
        var eligible = corpus.Bills.Where(bill => bill.Date <= cutoff).ToList();
        titles = new TitleIndex([.. eligible.Select(bill => bill.Key)], new Bm25Index(eligible.Select(bill => new RetrievalPassage(bill.Key, bill.Title))));
        indexes[cutoff] = titles;
        return titles;
    }
}
