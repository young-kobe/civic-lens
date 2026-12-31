using CivicLens.Application.Review;
using CivicLens.Core.Review;

namespace CivicLens.Application.Publication;

/// <summary>
/// Deletes the per-release rows of the oldest releases that left retention, hold no files, and still hold rows. The release row stays.
/// Each run is bounded, and a run with nothing left changes nothing, so the owner repeats it until no release remains.
/// </summary>
public sealed class PruneRetiredReleaseRows(IPublicationStore publications, IReleaseDirectory releases)
{
    public Task<RetiredReleaseRowsPruned> ExecuteAsync(ReviewActor actor, int limit, CancellationToken cancellationToken = default)
    {
        ReviewAuthorization.RequireOwner(actor);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        return publications.PruneRetiredReleaseRowsAsync(limit, releases, cancellationToken);
    }
}
