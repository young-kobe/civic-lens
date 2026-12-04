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

    /// <summary>Returns enabled non-API watched sources covering each configured person on the given UTC day, using <see cref="CollectionConfiguration.CoveredPersonIdsOf"/>.</summary>
    public static ImmutableDictionary<string, ImmutableArray<OfficialStatementSource>> StatementSourcesOf(CollectionConfiguration configuration, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var byOfficial = new Dictionary<string, Dictionary<string, OfficialStatementSource>>(StringComparer.Ordinal);
        foreach (var source in configuration.Sources)
        {
            if (!source.Enabled || source.ApiParser is not null) continue;
            var target = new OfficialStatementSource(source.Id, source.Url);
            foreach (var personId in configuration.CoveredPersonIdsOf(source, asOf))
            {
                if (!byOfficial.TryGetValue(personId, out var sources))
                    byOfficial[personId] = sources = new Dictionary<string, OfficialStatementSource>(StringComparer.Ordinal);
                sources[source.Id] = target;
            }
        }
        return byOfficial.ToImmutableDictionary(
            pair => pair.Key,
            pair => pair.Value.Values.OrderBy(item => item.SourceId, StringComparer.Ordinal).ToImmutableArray(),
            StringComparer.Ordinal);
    }
}
