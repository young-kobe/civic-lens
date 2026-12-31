namespace CivicLens.Application.Publication;

/// <summary>The outcome of one bounded delete of the per-release rows of releases that left retention.</summary>
public sealed record RetiredReleaseRowsPruned(int Examined, int Pruned, long RowsDeleted, bool MoreRemain);
