using CivicLens.Application.Issues;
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
public sealed class PostgresRetiredReleaseRowsTests(PostgresCollection postgres) : IAsyncLifetime
{
    // Releases 1 to 4 left retention. Releases 5 to 34 are the newest thirty.
    private const int Releases = ReleaseRetention.NewestKept + 4;

    private static readonly string[] DeletedTables =
    [
        "release_issue_party_counts", "release_issue_party_lineups", "release_issue_includes", "release_issue_excludes", "release_issues",
        "release_official_bill_counts", "release_official_record_counts", "release_official_terms", "release_official_coverage", "release_officials",
        "release_bill_fate_counts", "release_bill_counts", "release_policy_areas", "release_vote_bills",
        "release_bill_statuses", "release_bill_histories", "release_correction_histories"
    ];

    // The first read of the selection ends when the fourth candidate file check ends. AfterSelection runs once, after the last candidate check.
    private sealed class TestReleaseDirectory(string? served, HashSet<string> folders) : IReleaseDirectory
    {
        private int reads;
        public string? Served { get; set; } = served;
        public HashSet<string> Folders { get; } = folders;
        public Func<Task>? AfterSelection { get; set; }
        public int CandidateChecks { get; } = 4;

        public async Task<byte[]> ReadFileAsync(string directoryName, string relativePath, int maximumBytes, CancellationToken cancellationToken)
        {
            var exists = Folders.Contains(directoryName);
            if (++reads == CandidateChecks && AfterSelection is not null) await AfterSelection();
            return exists ? [1] : throw new FileNotFoundException("The folder is gone.");
        }

        public Task<string?> GetActiveAsync(CancellationToken cancellationToken) => Task.FromResult(Served);
        public Task<IReleaseStaging> BeginAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<string>> ListFilesAsync(string directoryName, string folder, int maximumFiles, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteAsync(string directoryName, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RetireAsync(ReleaseRetentionPlan plan, IReadOnlyCollection<string> keepDirectoryNames, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task DeleteRetiredAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task ActivateAsync(string directoryName, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private string connectionString = null!;
    private PostgresPublicationStore publications = null!;
    private string[] directories = null!;

    public async Task InitializeAsync()
    {
        connectionString = await postgres.CreateMigratedDatabaseAsync();
        publications = new PostgresPublicationStore(new PooledDbContextFactory<CollectionAttemptDbContext>(
            new DbContextOptionsBuilder<CollectionAttemptDbContext>().UseNpgsql(connectionString).Options), TestCodeVersion.Current);
        for (var number = 1; number <= Releases; number++) await CommitAsync(number, number == 1 ? null : number - 1);
        await SeedRowsOfEveryDeletedTableAsync();
        directories = [.. (await publications.ListAllAsync(default)).OrderBy(release => release.ReleaseNumber).Select(release => release.DirectoryName)];
    }

    public Task DisposeAsync() => postgres.DropDatabaseAsync(connectionString);

    [Fact]
    public async Task OnlyTheReleaseListAndTheDeletedTablesKeyARowToAReleaseNumberSoANewPerReleaseTableMustJoinThePruneOrExplainWhyNot()
    {
        var keyed = await ReadAsync("""
            SELECT table_name FROM information_schema.columns
             WHERE table_schema = 'public' AND column_name = 'release_number' ORDER BY table_name COLLATE "C"
            """);

        Assert.Equal([.. DeletedTables.Append("publication_releases").Order(StringComparer.Ordinal)], keyed);
    }

    [Fact]
    public async Task ARetiredReleaseLosesItsRowsInEveryDeletedTableAndNoOtherReleaseChanges()
    {
        var before = await CountsAsync();

        var result = await publications.PruneRetiredReleaseRowsAsync(100, ReleaseFolders(), default);

        var after = await CountsAsync();
        Assert.Equal(new RetiredReleaseRowsPruned(4, 4, result.RowsDeleted, false), result);
        Assert.True(result.RowsDeleted > 0);
        foreach (var table in DeletedTables)
        {
            Assert.All(Enumerable.Range(1, 4), number => Assert.Equal(0, after[(table, number)]));
            Assert.All(Enumerable.Range(5, Releases - 4), number => Assert.Equal(before[(table, number)], after[(table, number)]));
        }
        Assert.Equal(Releases, await CountAsync("publication_releases"));
    }

    [Fact]
    public async Task AnActiveReleaseAndAServedReleaseKeepTheirRowsEvenWhenTheyLeftRetentionBecauseARollbackAndTheServedSiteNeedThem()
    {
        await publications.ActivateAsync(1, (_, _) => Task.CompletedTask, default);
        var before = await CountsAsync();

        var result = await publications.PruneRetiredReleaseRowsAsync(100, ReleaseFolders(served: 2), default);

        var after = await CountsAsync();
        Assert.Equal((2, 2), (result.Examined, result.Pruned));
        foreach (var table in DeletedTables)
        {
            Assert.Equal(before[(table, 1)], after[(table, 1)]);
            Assert.Equal(before[(table, 2)], after[(table, 2)]);
            Assert.All([3, 4], number => Assert.Equal(0, after[(table, number)]));
        }
    }

    [Fact]
    public async Task AReleaseThatIsServedAfterTheSelectionKeepsItsRowsBecauseTheDeleteChecksAgainUnderTheLock()
    {
        var before = await CountsAsync();
        var releases = ReleaseFolders();
        releases.AfterSelection = () => { releases.Served = directories[0]; return Task.CompletedTask; };

        var result = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        await AssertOnlyReleaseOneKeptAsync(before, result);
    }

    [Fact]
    public async Task AReleaseThatBecomesActiveAfterTheSelectionKeepsItsRowsBecauseTheDeleteChecksAgainUnderTheLock()
    {
        var before = await CountsAsync();
        var releases = ReleaseFolders();
        releases.AfterSelection = () => publications.ActivateAsync(1, (_, _) => Task.CompletedTask, default);

        var result = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        await AssertOnlyReleaseOneKeptAsync(before, result);
    }

    [Fact]
    public async Task AReleaseThatTheRetentionPlanKeepsAfterTheSelectionKeepsItsRowsBecauseTheDeleteReadsThePlanAgainUnderTheLock()
    {
        var before = await CountsAsync();
        var releases = ReleaseFolders();
        releases.AfterSelection = () => ExecuteAsync("UPDATE publication_releases SET published_at_utc_ticks = published_at_utc_ticks - 864000000000 WHERE release_number = 1");

        var result = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        await AssertOnlyReleaseOneKeptAsync(before, result);
    }

    [Fact]
    public async Task AReleaseWhoseFolderStillExistsKeepsItsRowsUntilTheFolderIsGoneBecauseActivateAndTheVerifiersNeedTheRowsOfAReleaseWithFiles()
    {
        var before = await CountsAsync();
        var releases = ReleaseFolders(null, 1);

        var first = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        Assert.Equal((3, 3, false), (first.Examined, first.Pruned, first.MoreRemain));
        Assert.Equal(before[("release_correction_histories", 1)], (await CountsAsync())[("release_correction_histories", 1)]);
        releases.Folders.Clear();

        var second = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        Assert.Equal((1, 1), (second.Examined, second.Pruned));
        var after = await CountsAsync();
        Assert.All(DeletedTables, table => Assert.Equal(0, after[(table, 1)]));
    }

    [Fact]
    public async Task AFolderThatAppearsAfterTheSelectionKeepsTheRowsBecauseTheDeleteChecksTheFilesAgainUnderTheLock()
    {
        var before = await CountsAsync();
        var releases = ReleaseFolders();
        releases.AfterSelection = () => { releases.Folders.Add(directories[0]); return Task.CompletedTask; };

        var result = await publications.PruneRetiredReleaseRowsAsync(100, releases, default);

        await AssertOnlyReleaseOneKeptAsync(before, result);
    }

    [Fact]
    public async Task ReleasesWithFoldersDoNotUseUpTheLimitSoTheOldestOfThemCannotStarveTheBoundedRun()
    {
        var result = await publications.PruneRetiredReleaseRowsAsync(2, ReleaseFolders(null, 1, 2), default);

        Assert.Equal((2, 2, false), (result.Examined, result.Pruned, result.MoreRemain));
        Assert.Equal(0, (await CountsAsync())[("release_bill_statuses", 3)]);
    }

    private async Task AssertOnlyReleaseOneKeptAsync(Dictionary<(string Table, int Release), int> before, RetiredReleaseRowsPruned result)
    {
        var after = await CountsAsync();
        Assert.Equal((4, 3), (result.Examined, result.Pruned));
        Assert.All(DeletedTables, table => Assert.Equal(before[(table, 1)], after[(table, 1)]));
        Assert.All(DeletedTables, table => Assert.Equal(0, after[(table, 2)]));
    }

    [Fact]
    public async Task ASecondRunDeletesNothingBecauseTheFirstRunLeftNoRetiredReleaseWithRows()
    {
        await publications.PruneRetiredReleaseRowsAsync(100, ReleaseFolders(), default);
        var before = await CountsAsync();

        var second = await publications.PruneRetiredReleaseRowsAsync(100, ReleaseFolders(), default);

        Assert.Equal(new RetiredReleaseRowsPruned(0, 0, 0, false), second);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task TheLimitBoundsTheWorkToTheOldestReleasesAndTheNextRunFinishesTheRest()
    {
        var first = await publications.PruneRetiredReleaseRowsAsync(2, ReleaseFolders(), default);

        var afterFirst = await CountsAsync();
        Assert.Equal((2, 2, true), (first.Examined, first.Pruned, first.MoreRemain));
        Assert.All(DeletedTables, table => Assert.Equal([0, 0, 1, 1], new[] { 1, 2, 3, 4 }.Select(number => Math.Min(afterFirst[(table, number)], 1))));

        var second = await publications.PruneRetiredReleaseRowsAsync(2, ReleaseFolders(), default);

        Assert.Equal((2, 2, false), (second.Examined, second.Pruned, second.MoreRemain));
    }

    private TestReleaseDirectory ReleaseFolders(int? served = null, params int[] withFiles) =>
        new(served is null ? null : directories[served.Value - 1], [.. withFiles.Select(number => directories[number - 1])]);

    private Task CommitAsync(int number, int? baseNumber) =>
        publications.CommitAsync("auth0|owner", new PublicationCommit(number, baseNumber, $"{number:D6}-{Guid.NewGuid():N}", [], [])
        {
            Withdrawals = [],
            Names = Names()
        }, $"key-{number}", Convert.ToHexStringLower(BitConverter.GetBytes(number)).PadLeft(64, '0'), default);

    private static ReleaseNames Names()
    {
        PublishedOfficialProfile official = new()
        {
            Id = "mayor",
            Name = "Mayor Example",
            Terms = [new() { Office = "Mayor", Kind = PublishedOfficeKind.Executive, Start = new(2024, 1, 1) }]
        };
        var issue = new ReleaseFacet("housing", "Housing costs", new IssueDefinition("Rent and home prices.", ["Rent caps"], ["Zoning votes"]));
        var area = new ReleaseFacet("land-use", "Land use", null);
        return new ReleaseNames([official], new ReleaseFacets([issue], [area]), new Dictionary<string, string> { ["mayor"] = "Example" });
    }

    // The commit writes the name tables. This adds one row of each other table to every release and checks that no table is empty.
    private async Task SeedRowsOfEveryDeletedTableAsync()
    {
        var one = new string('a', 64);
        var two = new string('b', 64);
        await ExecuteAsync($"""
            SET session_replication_role = replica;
            INSERT INTO release_bill_counts (release_number, congress, bills, expected_member_row_count) SELECT n, 119, 2, 2 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_bill_fate_counts (release_number, congress, origin_chamber, bills, passed_chamber, unknown_stage) SELECT n, 119, 'House', 2, 1, 1 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_official_bill_counts (release_number, congress, official_id, sponsored, cosponsored) SELECT n, 119, 'mayor', 1, 0 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_official_record_counts (release_number, official_id, records, votes, bills, statements, executive_actions) SELECT n, 'mayor', 1, 0, 1, 0, 0 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_official_coverage (release_number, official_id, status, source_count, last_captured_on, published_statements) SELECT n, 'mayor', 'Active', 1, DATE '2026-01-01', 1 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_issue_party_counts (release_number, issue_id, party, bills) SELECT n, 'housing', 'Democratic', 1 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_vote_bills (release_number, vote_record_id, bill_record_id) SELECT n, '{one}', '{two}' FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_bill_statuses (release_number, record_id, latest_action_text, latest_action_date, read_at_utc_ticks) SELECT n, '{one}', 'Introduced.', DATE '2026-01-01', 1 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_bill_histories (release_number, record_id, detail_job_id, projection_version) SELECT n, '{one}', 'job', 0 FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            INSERT INTO release_correction_histories (release_number, kind, record_id, revision_number, history_id) SELECT n, 'action', '{one}', 1, '{two}' FROM generate_series(1, {Releases}) n ON CONFLICT DO NOTHING;
            """);
        var counts = await CountsAsync();
        Assert.All(DeletedTables, table => Assert.All(Enumerable.Range(1, Releases), number => Assert.True(counts[(table, number)] > 0, $"{table} holds no row of release {number}.")));
    }

    private async Task<Dictionary<(string Table, int Release), int>> CountsAsync()
    {
        Dictionary<(string, int), int> counts = [];
        foreach (var table in DeletedTables)
        {
            var rows = await ReadAsync($"SELECT release_number || ':' || count(*) FROM {table} GROUP BY release_number");
            for (var number = 1; number <= Releases; number++) counts[(table, number)] = 0;
            foreach (var row in rows)
            {
                var parts = row.Split(':');
                counts[(table, int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture))] = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        return counts;
    }

    private async Task<int> CountAsync(string table) => int.Parse((await ReadAsync($"SELECT count(*) FROM {table}"))[0], System.Globalization.CultureInfo.InvariantCulture);

    private async Task<string[]> ReadAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(Convert.ToString(reader.GetValue(0))!);
        return [.. rows];
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}
