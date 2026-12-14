namespace CivicLens.Application.Relationships;

/// <summary>Every searchable passage of a bundle, with the date and the bill of each id, and the bills of the metadata file. A bill section becomes windows of 120 words at a stride of 100.
/// A vote becomes one passage.</summary>
public sealed class RetrievalCorpus
{
    public const int WindowWords = 120;
    public const int WindowStride = 100;

    private readonly Dictionary<string, DateOnly> dates = [];
    private readonly Dictionary<string, string> bills = [];
    private readonly List<RetrievalPassage> passages = [];

    private RetrievalCorpus()
    {
    }

    public IReadOnlyList<RetrievalPassage> Passages => passages;

    public IReadOnlyList<BillRecord> Bills { get; private init; } = [];

    public bool TryGetDate(string id, out DateOnly date) => dates.TryGetValue(id, out date);

    public string BillOf(string id) => bills[id];

    public static RetrievalCorpus Build(RetrievalBundle bundle)
    {
        var metadata = bundle.Documents.TryGetValue(BillMetadataFile.Name, out var content) ? content
            : throw new RetrievalBundleException($"The bundle has no {BillMetadataFile.Name}.");
        var corpus = new RetrievalCorpus { Bills = BillMetadataFile.Read(metadata) };
        foreach (var edition in bundle.Cases.Editions) corpus.AddEdition(edition, bundle.Documents[$"{edition.Key}.xml"]);
        foreach (var vote in bundle.Cases.Votes) corpus.AddVote(vote, bundle.Documents[$"{vote.Key}.xml"]);
        return corpus;
    }

    private void AddEdition(DatedDocument edition, byte[] xml)
    {
        var bill = BillOfEdition.Read(edition.Key);
        foreach (var (number, words) in BillProvisions.Read(xml))
        {
            var id = $"{edition.Key}/{number}";
            bills[id] = bill;
            dates[id] = edition.Date;
            for (var start = 0; start < words.Length; start += WindowStride)
                passages.Add(new RetrievalPassage(id, string.Join(' ', words.Skip(start).Take(WindowWords))));
        }
    }

    private void AddVote(DatedDocument vote, byte[] xml)
    {
        var document = VoteDocument.Read(xml);
        bills[vote.Key] = document.Bill;
        dates[vote.Key] = vote.Date;
        passages.Add(new RetrievalPassage(vote.Key, document.Text));
    }
}
