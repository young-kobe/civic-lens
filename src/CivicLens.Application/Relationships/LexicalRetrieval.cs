using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The lexical baseline of the Connected Records pilot, ported from <c>retrieval()</c> in <c>text-trials.py</c>. It ranks passages dated on or before the
/// cutoff of a case by BM25, then joins the votes on the bill of the best section.</summary>
public sealed class LexicalRetrieval(RetrievalCorpus corpus, RetrievalCaseSet cases)
{
    /// <summary>Names the tokenizer, the stemmer, the scorer, the section windows and the join. Change it when any of them changes.</summary>
    public const string RetrievalMethodVersion = "lexical-bm25-fts5-porter-v1";

    private const int SectionsBeforeVotes = 2;

    private readonly Dictionary<DateOnly, Bm25Index> indexes = [];

    public ImmutableArray<RetrievalResult> RetrieveAll() => [.. cases.Cases.Select(Retrieve)];

    public RetrievalResult Retrieve(RetrievalCase retrievalCase)
    {
        RequireEligibleGold(retrievalCase);
        var ranked = IndexAsOf(retrievalCase.Cutoff).Rank(LexicalTerms.OfQuery(retrievalCase.Quote));
        var sections = ranked.Where(IsSection).Take(SectionsBeforeVotes).ToList();
        var votes = sections.Count == 0 ? [] : VotesOnBillOf(sections[0], retrievalCase.Cutoff, ranked);
        return new RetrievalResult(retrievalCase, [.. ranked], [.. sections.Concat(votes).Concat(ranked).Distinct(StringComparer.Ordinal)]);
    }

    private static bool IsSection(string id) => id.Contains('/', StringComparison.Ordinal);

    private Bm25Index IndexAsOf(DateOnly cutoff)
    {
        if (indexes.TryGetValue(cutoff, out var index)) return index;
        index = new Bm25Index(corpus.Passages.Where(passage => corpus.TryGetDate(passage.Id, out var date) && date <= cutoff));
        indexes[cutoff] = index;
        return index;
    }

    private void RequireEligibleGold(RetrievalCase retrievalCase)
    {
        if (retrievalCase.Gold.Any(id => !corpus.TryGetDate(id, out var date) || date > retrievalCase.Cutoff))
            throw new InvalidDataException($"Ineligible gold reference in {retrievalCase.Name}.");
    }

    private List<string> VotesOnBillOf(string anchor, DateOnly cutoff, IReadOnlyList<string> ranked)
    {
        var bill = corpus.BillOf(anchor);
        var rankOf = ranked.Select((id, position) => (id, position)).ToDictionary(item => item.id, item => item.position, StringComparer.Ordinal);
        return [.. cases.Votes.Where(vote => vote.Date <= cutoff && corpus.BillOf(vote.Key) == bill).Select(vote => vote.Key)
            .OrderBy(id => rankOf.GetValueOrDefault(id, ranked.Count)).ThenBy(id => id, StringComparer.Ordinal)];
    }
}
