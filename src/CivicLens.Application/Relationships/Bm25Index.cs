namespace CivicLens.Application.Relationships;

/// <summary>An in-memory BM25 index that ranks as SQLite FTS5 <c>bm25()</c> does with its defaults (k1 1.2, b 0.75) and the ordering
/// <c>ORDER BY bm25(p), id, rowid</c>. A query is an OR of its terms, and a repeated term counts once for each repeat.</summary>
public sealed class Bm25Index
{
    private const double K1 = 1.2;
    private const double B = 0.75;
    private const double MinimumInverseDocumentFrequency = 1e-6;

    private readonly record struct IndexedPassage(string Id, int Length, Dictionary<string, int> Frequencies);

    private readonly List<IndexedPassage> passages = [];
    private readonly Dictionary<string, int> documentFrequencies = [];
    private readonly double averageLength;

    public Bm25Index(IEnumerable<RetrievalPassage> source)
    {
        long totalLength = 0;
        foreach (var passage in source)
        {
            var frequencies = CountTerms(passage.Text, out var length);
            passages.Add(new IndexedPassage(passage.Id, length, frequencies));
            totalLength += length;
            foreach (var term in frequencies.Keys) documentFrequencies[term] = documentFrequencies.GetValueOrDefault(term) + 1;
        }
        averageLength = passages.Count == 0 ? 0 : (double)totalLength / passages.Count;
    }

    /// <summary>The ids of the matching passages, best first. An id appears once, at the rank of its best passage.</summary>
    public IReadOnlyList<string> Rank(IReadOnlyList<string> queryTerms)
    {
        var inverseFrequencies = queryTerms.Select(InverseDocumentFrequency).ToArray();
        var scored = new List<(double Score, string Id, int Row)>();
        for (var row = 0; row < passages.Count; row++)
        {
            var passage = passages[row];
            if (!queryTerms.Any(passage.Frequencies.ContainsKey)) continue;
            scored.Add((Score(passage, queryTerms, inverseFrequencies), passage.Id, row));
        }
        scored.Sort(CompareBestFirst);
        return [.. scored.Select(item => item.Id).Distinct(StringComparer.Ordinal)];
    }

    private double Score(IndexedPassage passage, IReadOnlyList<string> queryTerms, double[] inverseFrequencies)
    {
        var score = 0.0;
        for (var i = 0; i < queryTerms.Count; i++)
        {
            double frequency = passage.Frequencies.GetValueOrDefault(queryTerms[i]);
            score += inverseFrequencies[i] * (frequency * (K1 + 1.0) / (frequency + K1 * (1 - B + B * passage.Length / averageLength)));
        }
        return score;
    }

    private double InverseDocumentFrequency(string term)
    {
        var matching = documentFrequencies.GetValueOrDefault(term);
        var idf = Math.Log((passages.Count - matching + 0.5) / (matching + 0.5));
        return idf <= 0.0 ? MinimumInverseDocumentFrequency : idf;
    }

    private static int CompareBestFirst((double Score, string Id, int Row) left, (double Score, string Id, int Row) right)
    {
        var byScore = right.Score.CompareTo(left.Score);
        if (byScore != 0) return byScore;
        var byId = string.CompareOrdinal(left.Id, right.Id);
        return byId != 0 ? byId : left.Row.CompareTo(right.Row);
    }

    private static Dictionary<string, int> CountTerms(string text, out int length)
    {
        var frequencies = new Dictionary<string, int>(StringComparer.Ordinal);
        length = 0;
        foreach (var term in LexicalTerms.OfText(text))
        {
            frequencies[term] = frequencies.GetValueOrDefault(term) + 1;
            length++;
        }
        return frequencies;
    }
}
