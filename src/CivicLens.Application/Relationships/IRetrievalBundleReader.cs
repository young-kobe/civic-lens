namespace CivicLens.Application.Relationships;

/// <summary>The external boundary of a retrieval run: a folder of pinned input files. An implementation checks every file against its pinned digest
/// and throws <see cref="RetrievalBundleException"/> on a missing file or a digest mismatch.</summary>
public interface IRetrievalBundleReader
{
    Task<RetrievalBundle> ReadAsync(string directory, CancellationToken cancellationToken);
}
