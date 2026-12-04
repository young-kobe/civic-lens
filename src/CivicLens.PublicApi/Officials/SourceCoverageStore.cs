using System.Data;
using CivicLens.Publication.Contracts;
using CivicLens.PublicApi.Http;
using CivicLens.PublicWeb.Publication;
using Npgsql;

namespace CivicLens.PublicApi.Officials;

/// <summary>Reads the active release's per-official statement source coverage snapshot from <c>public_api.official_coverage</c>.</summary>
public sealed class SourceCoverageStore(NpgsqlDataSource views)
{
    private const string ReleaseSql = "SELECT release_number, published_at_utc_ticks FROM public_api.active_release LIMIT 1";

    private const string RowsSql = """
        SELECT o.official_id, o.name, o.kind, o.state, o.district, o.party,
               c.status, c.source_count, c.last_captured_on, c.published_statements
          FROM public_api.official_coverage c
          JOIN public_api.officials o ON o.official_id = c.official_id
         ORDER BY o.sort_name, o.name, o.official_id
        """;

    public async Task<SourcesCoveragePageData?> ReadAsync(CancellationToken cancellationToken)
    {
        await using var connection = await views.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        int release;
        long? publishedTicks;
        await using (var releaseCommand = new NpgsqlCommand(ReleaseSql, connection, transaction))
        await using (var reader = await releaseCommand.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken)) return null;
            release = reader.GetInt32(0);
            publishedTicks = reader.IsDBNull(1) ? null : reader.GetInt64(1);
        }

        var rows = new List<SourcesCoverageRowData>();
        int active = 0, degraded = 0, unavailable = 0, noSource = 0;
        await using (var rowsCommand = new NpgsqlCommand(RowsSql, connection, transaction))
        await using (var reader = await rowsCommand.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
            {
                if (!Enum.TryParse<PublishedSourceCoverageStatus>(reader.GetString(6), ignoreCase: false, out var status))
                    throw new InvalidDataException("The official coverage view holds an unknown status.");
                switch (status)
                {
                    case PublishedSourceCoverageStatus.Active: active++; break;
                    case PublishedSourceCoverageStatus.Degraded: degraded++; break;
                    case PublishedSourceCoverageStatus.Unavailable: unavailable++; break;
                    case PublishedSourceCoverageStatus.NoSource: noSource++; break;
                }
                rows.Add(new(
                    reader.GetString(0),
                    reader.GetString(1),
                    ViewColumns.NullableEnum<PublishedOfficeKind>(reader, 2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetInt32(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    status,
                    reader.GetInt32(7),
                    ViewColumns.Date(reader, 8),
                    reader.GetInt32(9)));
            }

        var publishedOn = publishedTicks is { } ticks ? DateOnly.FromDateTime(new DateTime(ticks, DateTimeKind.Utc)) : (DateOnly?)null;
        return new(release, publishedOn, active, degraded, unavailable, noSource, [.. rows]);
    }
}
