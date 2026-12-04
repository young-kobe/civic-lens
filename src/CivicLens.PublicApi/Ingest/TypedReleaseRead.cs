using CivicLens.Publication.Contracts;
using CivicLens.PublicApi.Records;
using Npgsql;

namespace CivicLens.PublicApi.Ingest;

/// <summary>
/// One read of the active release inside one REPEATABLE READ snapshot. The release, its list, the entries and the texts all come from that snapshot.
/// One statement reads the release and its list. The batch read runs one query for each view, for each part of the revisions that the ingest asks for.
/// </summary>
public sealed class TypedReleaseRead : IAsyncDisposable
{
    private readonly NpgsqlConnection connection;
    private readonly NpgsqlTransaction snapshot;

    private TypedReleaseRead(NpgsqlConnection connection, NpgsqlTransaction snapshot)
    {
        this.connection = connection;
        this.snapshot = snapshot;
    }

    public SourceRelease Release { get; private set; } = null!;

    /// <summary>Opens the snapshot and reads the release and its list. Null means that no release is active. The snapshot closes when the read returns null or fails.</summary>
    public static async Task<TypedReleaseRead?> OpenAsync(RecordSnapshot snapshots, CancellationToken cancellationToken)
    {
        var (connection, transaction) = await snapshots.OpenAsync(cancellationToken);
        var read = new TypedReleaseRead(connection, transaction);
        try
        {
            if (await read.ReadReleaseAsync(cancellationToken) is { } release)
            {
                read.Release = release;
                return read;
            }
        }
        catch
        {
            await read.DisposeAsync();
            throw;
        }
        await read.DisposeAsync();
        return null;
    }

    private async Task<SourceRelease?> ReadReleaseAsync(CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT r.release_number, r.published_at_utc_ticks, a.kind, a.record_id, a.revision_number
              FROM public_api.active_release r
              LEFT JOIN public_api.active_records a ON a.release_number = r.release_number
             ORDER BY a.kind, a.record_id
            """, connection, snapshot);
        var records = new List<ListedRecord>();
        int? number = null;
        var published = default(DateTimeOffset);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
            {
                number = reader.GetInt32(0);
                published = new DateTimeOffset(reader.GetInt64(1), TimeSpan.Zero);
                if (reader.IsDBNull(2)) continue;
                if (!RecordKinds.TryParse(reader.GetString(2), out var kind)) throw new InvalidDataException("The active records hold an unknown kind.");
                records.Add(new(kind, reader.GetString(3), reader.GetInt32(4)));
            }
        if (number is not { } release) return null;
        var withdrawals = await ReadWithdrawalsAsync(cancellationToken);
        return new(release, published, records) { Withdrawals = withdrawals };
    }

    private async Task<IReadOnlyList<WithdrawnRevision>> ReadWithdrawalsAsync(CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT kind, record_id, withdrawn_revision_number
              FROM public_api.withdrawal_tombstones
             ORDER BY kind, record_id, withdrawn_revision_number
            """, connection, snapshot);
        var withdrawals = new List<WithdrawnRevision>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!RecordKinds.TryParse(reader.GetString(0), out var kind)) throw new InvalidDataException("The withdrawal tombstones view holds an unknown kind.");
            withdrawals.Add(new(kind, reader.GetString(1), reader.GetInt32(2)));
        }
        return withdrawals;
    }

    /// <summary>
    /// Reads the index documents of the given revisions of the release. Each part of at most <see cref="RevisionKeys.MaxCount"/> revisions has its own queries.
    /// All parts read the one snapshot, so the result is the same as one read of all revisions.
    /// </summary>
    public async Task<RecordBatch> ReadRecordsAsync(IReadOnlyCollection<ListedRecord> wanted, CancellationToken cancellationToken)
    {
        var records = new List<IndexedRecord>();
        var failures = new List<RecordFailure>();
        foreach (var part in wanted.Chunk(RevisionKeys.MaxCount))
            await ReadPartAsync(part, records, failures, cancellationToken);
        return new(records, failures);
    }

    private async Task ReadPartAsync(ListedRecord[] part, List<IndexedRecord> records, List<RecordFailure> failures, CancellationToken cancellationToken)
    {
        var found = await new TypedEntryReader(snapshot).ReadAsync(new RevisionKeys(part), Release.ReleaseNumber, cancellationToken);
        var texts = new TypedTextReader(snapshot);
        var byKind = new Dictionary<PublishedRecordKind, Dictionary<string, RecordTexts>>();
        foreach (var kind in part.Select(record => record.Kind).Distinct())
            byKind[kind] = await texts.ReadAsync(kind, new RevisionKeys([.. part.Where(record => record.Kind == kind)]), cancellationToken);

        foreach (var record in part)
            try
            {
                records.Add(Build(record, found, byKind[record.Kind]));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add(new(record.RecordId, exception.Message));
            }
    }

    public async ValueTask DisposeAsync()
    {
        await snapshot.DisposeAsync();
        await connection.DisposeAsync();
    }

    private static IndexedRecord Build(ListedRecord listed, Dictionary<(string, int), PublishedRecordEntry> entries, Dictionary<string, RecordTexts> texts)
    {
        if (!entries.TryGetValue((listed.RecordId, listed.RevisionNumber), out var entry) || entry.Kind != listed.Kind || !texts.TryGetValue(listed.RecordId, out var found))
            throw new InvalidDataException("The record is not in the typed views.");
        if (found.Problem is not null) throw new InvalidDataException(found.Problem);
        entry.Validate();
        var indexed = RecordReader.Create(entry, found.Summary, found.Source, found.Snippet) with { TextOrigin = found.TextOrigin, Label = found.Label };
        return RecordReader.Finish(indexed, entry.BillLine);
    }
}
