using System.Collections.Immutable;
using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Publication;
using CivicLens.Publication.Contracts;
using CivicLens.Tests.Fixtures;
using CivicLens.Tests.Infrastructure.Collection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace CivicLens.Tests.Infrastructure.Publication;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Postgres")]
public sealed class PostgresReleaseOfficialCoverageTests(PostgresCollection postgres) : IAsyncLifetime
{
    private string connectionString = null!;
    private PostgresPublicationStore publications = null!;

    public async Task InitializeAsync()
    {
        connectionString = await postgres.CreateMigratedDatabaseAsync();
        publications = new PostgresPublicationStore(new PooledDbContextFactory<CollectionAttemptDbContext>(
            new DbContextOptionsBuilder<CollectionAttemptDbContext>().UseNpgsql(connectionString).Options), TestCodeVersion.Current);
    }

    public Task DisposeAsync() => postgres.DropDatabaseAsync(connectionString);

    [Fact]
    public async Task ChildArticleCaptureAfterARootCheckFailureNeverClearsDegradedCoverage()
    {
        var now = DateTimeOffset.UtcNow;
        var rootSuccess = now.AddDays(-5);
        var rootUrl = "https://www.warren.senate.gov/rss";
        var childUrl = "https://www.warren.senate.gov/newsroom/press-releases/rent-cap";
        var sha = new string('a', 64);
        await ExecuteAsync($"""
            INSERT INTO collection_captures (sha256, byte_length) VALUES ('{sha}', 100);
            INSERT INTO collection_attempts (attempt_id, source_id, requested_url, final_url, observed_at_utc_ticks, outcome, has_response, response_status_code, response_content_encodings, has_sent_validators, capture_sha256, elapsed_milliseconds)
            VALUES
                ('root-ok', 'warren-rss', '{rootUrl}', '{rootUrl}', {rootSuccess.UtcTicks}, 'captured', true, 200, ARRAY[]::text[], false, '{sha}', 0),
                ('child-ok', 'warren-rss', '{childUrl}', '{childUrl}', {now.AddHours(-1).UtcTicks}, 'captured', true, 200, ARRAY[]::text[], false, '{sha}', 0);
            INSERT INTO collection_attempts (attempt_id, source_id, requested_url, final_url, observed_at_utc_ticks, outcome, has_response, has_sent_validators, failure_code, elapsed_milliseconds)
            VALUES ('root-fail', 'warren-rss', '{rootUrl}', '{rootUrl}', {now.AddDays(-1).UtcTicks}, 'failed', false, false, 'HttpError', 0);
            INSERT INTO collection_jobs (job_id, idempotency_key, definition_json, source_id, is_root, pacing_key, state, created_at,
                cancellation_requested, lease_fence)
            VALUES ('root-job', 'root-key', '{"{}"}', 'warren-rss', TRUE, 'warren-rss', 'Succeeded', 0, FALSE, 0),
                   ('child-job', 'child-key', '{"{}"}', 'warren-rss', FALSE, 'warren-rss', 'Succeeded', 0, FALSE, 0);
            {JobAttemptSql.Insert("'root-ok'", "'root-job'", "1", "0", completedAt: 1)};
            {JobAttemptSql.Insert("'root-fail'", "'root-job'", "2", "0", outcome: "PermanentFailure", completedAt: 1)};
            {JobAttemptSql.Insert("'child-ok'", "'child-job'", "1", "0", completedAt: 1)};
            """);

        var names = ReleaseNameFixtures.None with
        {
            Officials = [new PublishedOfficialProfile { Id = "warren", Name = "Elizabeth Warren", Terms = [] }]
        };
        var commit = new PublicationCommit(1, null, $"000001-{Guid.NewGuid():N}", [], [])
        {
            Withdrawals = [],
            Names = names,
            OfficialStatementSources = ImmutableDictionary<string, ImmutableArray<string>>.Empty
                .Add("warren", ["warren-rss"])
        };
        await publications.CommitAsync("auth0|owner", commit, "coverage-root-check", new string('1', 64), CancellationToken.None);

        var expectedDate = DateOnly.FromDateTime(rootSuccess.UtcDateTime).ToString("yyyy-MM-dd");
        var rows = await QueryAsync("SELECT status || '|' || source_count || '|' || last_captured_on FROM public_api.official_coverage WHERE official_id = 'warren'");
        Assert.Equal([$"{PublishedSourceCoverageStatus.Degraded}|1|{expectedDate}"], rows);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<string[]> QueryAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        return [.. rows];
    }
}
