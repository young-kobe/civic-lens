using System.Collections.Immutable;

namespace CivicLens.Application.Relationships;

/// <summary>The lexical retrieval of the Connected Records pilot in two stages. Stage 1 anchors a case to at most <see cref="BillAnchors.MaxAnchors"/> bills. Stage 2 ranks
/// by BM25 the passages of those bills dated on or before the cutoff, then joins the votes on the bill of the best section. A case with no anchor has no candidates.</summary>
public sealed class LexicalRetrieval(RetrievalCorpus corpus, RetrievalCaseSet cases)
{
    /// <summary>Names the tokenizer, the stemmer, the scorer, the section windows, the anchoring and the join. Change it when any of them changes.
    /// Version v3 replaced the flat ranking of all passages by anchoring on bill numbers and bill titles.</summary>
    public const string RetrievalMethodVersion = "lexical-bm25-anchored-v3";

    private const int SectionsBeforeVotes = 2;

    private readonly BillAnchors anchors = new(corpus);

    public ImmutableArray<RetrievalResult> RetrieveAll() => [.. cases.Cases.Select(Retrieve)];

    public RetrievalResult Retrieve(RetrievalCase retrievalCase)
    {
        RequireEligibleGold(retrievalCase);
        var found = anchors.Find(retrievalCase);
        var ranked = RankWithinAnchors(retrievalCase, found);
        var sections = ranked.Where(IsSection).Take(SectionsBeforeVotes).ToList();
        var votes = sections.Count == 0 ? [] : VotesOnBillOf(sections[0], retrievalCase.Cutoff, ranked);
        return new RetrievalResult(retrievalCase, found, [.. ranked], [.. sections.Concat(votes).Concat(ranked).Distinct(StringComparer.Ordinal)]);
    }

    private static bool IsSection(string id) => id.Contains('/', StringComparison.Ordinal);

    private IReadOnlyList<string> RankWithinAnchors(RetrievalCase retrievalCase, ImmutableArray<BillAnchor> found)
    {
        var anchored = found.Select(anchor => anchor.Key).ToHashSet(StringComparer.Ordinal);
        if (anchored.Count == 0) return [];
        var searched = corpus.Passages.Where(passage => anchored.Contains(corpus.BillOf(passage.Id)) && corpus.TryGetDate(passage.Id, out var date) && date <= retrievalCase.Cutoff);
        return new Bm25Index(searched).Rank(LexicalTerms.OfQuery(retrievalCase.Quote));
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
