using System.Collections.Immutable;
using CivicLens.Application.Collection;
using CivicLens.Publication.Contracts;

namespace CivicLens.Application.Publication;

/// <summary>Owns the mapping from configured statement sources to officials and the release-snapshot coverage classification.</summary>
public static class OfficialSourceCoveragePolicy
{
    public const int WindowDays = 30;

    public static PublishedSourceCoverageStatus Evaluate(int sourceCount, bool hasRecentSuccess, bool hasLatestFailure)
    {
        if (sourceCount <= 0) return PublishedSourceCoverageStatus.NoSource;
        if (!hasRecentSuccess) return PublishedSourceCoverageStatus.Unavailable;
        return hasLatestFailure ? PublishedSourceCoverageStatus.Degraded : PublishedSourceCoverageStatus.Active;
    }

    /// <summary>Returns enabled non-API watched sources covering each configured person on the given UTC day.</summary>
    public static ImmutableDictionary<string, ImmutableArray<string>> StatementSourcesOf(CollectionConfiguration configuration, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var byOfficial = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var source in configuration.Sources)
        {
            if (!source.Enabled || source.ApiParser is not null) continue;
            if (source.OfficeOf is { Length: > 0 } officeOf)
                Add(byOfficial, officeOf, source.Id);
            if (source.Coverage is null) continue;
            foreach (var interval in source.Coverage)
            {
                if ((interval.StartsOn is null || interval.StartsOn <= asOf) &&
                    (interval.EndsBefore is null || asOf < interval.EndsBefore))
                    Add(byOfficial, interval.PersonId, source.Id);
            }
        }
        return byOfficial.ToImmutableDictionary(
            pair => pair.Key,
            pair => pair.Value.Order(StringComparer.Ordinal).ToImmutableArray(),
            StringComparer.Ordinal);
    }

    private static void Add(Dictionary<string, HashSet<string>> byOfficial, string officialId, string sourceId)
    {
        if (!byOfficial.TryGetValue(officialId, out var sources))
            byOfficial[officialId] = sources = new HashSet<string>(StringComparer.Ordinal);
        sources.Add(sourceId);
    }
}
