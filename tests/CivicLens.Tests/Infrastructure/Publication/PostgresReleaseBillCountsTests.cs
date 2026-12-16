using CivicLens.Application.Publication;
using CivicLens.Core.Actions;
using CivicLens.Infrastructure.Collection;
using CivicLens.Infrastructure.Publication;
using CivicLens.Publication.Contracts;
using CivicLens.Tests.Fixtures;
using CivicLens.Tests.Infrastructure.Collection;
using CivicLens.Tests.PublicApi.Votes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;

namespace CivicLens.Tests.Infrastructure.Publication;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Postgres")]
public sealed class PostgresReleaseBillCountsTests(PostgresCollection postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Published = new(2026, 6, 2, 0, 0, 0, TimeSpan.Zero);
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
    public async Task FillUsesExactReleaseRangesAndCongressCoverageAndStoresOnlyNonzeroMemberRows()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseAsync(2, Published.AddDays(1));
        await AddReleaseAsync(3, Published.AddDays(2));
        await AddReleaseOfficialsAsync(1, "p1", "p2", "p3");
        await AddReleaseOfficialsAsync(2, "p1", "p2", "p3");
        await AddReleaseOfficialsAsync(3, "p1", "p2", "p3");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1"), Cosponsor("p1"), Cosponsor("p2"), Cosponsor("p3") with
            { WithdrawnOn = new DateOnly(2026, 2, 1) }]), 1);
        await AddActionRevisionAsync(Action('b', 118, [Sponsor("p1")]), 1, 1);
        await AddActionRevisionAsync(Action('c', 119, [Cosponsor("p2"), Sponsor("p4")]), 2);
        await AddActionRevisionAsync(Action('b', 118, [Sponsor("p2")], revision: 2), 3);
        await ViewsSeed.AddVotesAsync(connectionString,
            new SeededVote('d', "2026-05-05") { Congress = 118, FirstRelease = 2 },
            new SeededVote('e', "2026-05-06") { Congress = 120, FirstRelease = 2 });

        await FillAsync(1, 119);
        await FillAsync(2, 119);
        await FillAsync(3, 119);

        Assert.Equal(["118|1|1", "119|1|2"], await TotalsAsync(1));
        Assert.Equal(["118|0|0", "119|2|2", "120|0|0"], await TotalsAsync(2));
        Assert.Equal(["118|1|1", "119|2|2", "120|0|0"], await TotalsAsync(3));
        Assert.Equal(["118|p1|1|0", "119|p1|1|0", "119|p2|0|1"], await MembersAsync(1));
        Assert.Equal(["119|p1|1|0", "119|p2|0|2"], await MembersAsync(2));
        Assert.Equal(["118|p2|1|0", "119|p1|1|0", "119|p2|0|2"], await MembersAsync(3));
    }

    [Fact]
    public async Task EmptyFallbackCongressHasACompleteZeroSnapshot()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1", "p2");

        await FillAsync(1, 119);

        Assert.Equal(["119|0|0"], await TotalsAsync(1));
        Assert.Empty(await MembersAsync(1));
    }

    [Fact]
    public async Task RepeatedFillAcceptsExactRowsButRefusesAndPreservesChangedRows()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1")]), 1);
        await FillAsync(1, 119);
        await FillAsync(1, 119);

        await ExecuteAsync("UPDATE release_bill_counts SET bills = 0 WHERE release_number = 1 AND congress = 119");
        await Assert.ThrowsAsync<BillCountRefusedException>(() => FillAsync(1, 119));

        Assert.Equal(["119|0|1"], await TotalsAsync(1));
    }

    [Fact]
    public async Task RepeatedFillDoesNotRepairADeletedSparseChildRow()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1")]), 1);
        await FillAsync(1, 119);
        await ExecuteAsync("DELETE FROM release_official_bill_counts WHERE release_number = 1 AND official_id = 'p1'");

        await Assert.ThrowsAsync<BillCountRefusedException>(() => FillAsync(1, 119));

        Assert.Empty(await MembersAsync(1));
    }

    [Fact]
    public async Task SelectedActionBindingRequiresItsParentRevision()
    {
        await AddReleaseAsync(1, Published);
        var action = ActionRevisionFixtures.Model() with { Sponsorships = [ActionRevisionFixtures.Sponsorship() with { PersonId = "p1" }] };
        await ActionRevisionSeeder.AddAsync(connectionString, action);
        await ViewsSeed.ExecuteAsync(connectionString, $"SET session_replication_role = replica; INSERT INTO publication_record_states (kind, record_id, first_release, revision_number) VALUES ('action', '{action.RecordId}', 1, 1); DELETE FROM action_revisions WHERE record_id = '{action.RecordId}'");

        var refusal = await Assert.ThrowsAsync<BillCountRefusedException>(() => FillAsync(1, 119));

        Assert.Contains("selected action revision", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task SelectedVoteBindingRequiresItsParentRevision()
    {
        await AddReleaseAsync(1, Published);
        await ViewsSeed.AddVotesAsync(connectionString, new SeededVote('f', "2026-05-01"));
        await ViewsSeed.ExecuteAsync(connectionString, $"SET session_replication_role = replica; DELETE FROM vote_revisions WHERE record_id = '{new string('f', 64)}'");

        var refusal = await Assert.ThrowsAsync<BillCountRefusedException>(() => FillAsync(1, 119));

        Assert.Contains("selected vote revision", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task TheOwnerSourceReadRefusesAnActiveCosponsorProjectionMismatch()
    {
        await AddReleaseAsync(1, Published);
        var action = ActionRevisionFixtures.Model() with
        {
            Sponsorships = [ActionRevisionFixtures.Sponsorship() with { PersonId = "p1" }, ActionRevisionFixtures.Sponsorship() with
                { PersonId = "p2", Role = ActionSponsorshipRole.Cosponsor }]
        };
        await ActionRevisionSeeder.AddAsync(connectionString, action);
        await ExecuteAsync($"INSERT INTO publication_record_states (kind, record_id, first_release, revision_number) VALUES ('action', '{action.RecordId}', 1, 1); DELETE FROM action_revision_sponsorship_citations WHERE record_id = '{action.RecordId}' AND sponsorship_position = 1; DELETE FROM action_revision_sponsorships WHERE record_id = '{action.RecordId}' AND position = 1");

        var refusal = await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.ReadBillCountSourceAsync(1, default));

        Assert.Contains("mismatched bill count projection", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOwnerSourceReadRefusesAnActionWithAMissingSponsorshipCitation()
    {
        await AddReleaseAsync(1, Published);
        var action = Action('a', 119, [Sponsor("p1")]);
        await ActionRevisionSeeder.AddAsync(connectionString, action);
        await ExecuteAsync($"INSERT INTO publication_record_states (kind, record_id, first_release, revision_number) VALUES ('action', '{action.RecordId}', 1, 1); DELETE FROM action_revision_sponsorship_citations WHERE record_id = '{action.RecordId}'");

        var refusal = await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.ReadBillCountSourceAsync(1, default));

        Assert.Contains("cannot produce a valid bill count projection", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheOwnerSourceReadRefusesAnIncompleteActionProjection()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1")]), 1);
        await ExecuteAsync($"UPDATE action_revisions SET event_on = NULL, cosponsor_count = NULL WHERE record_id = '{new string('a', 64)}'");

        var refusal = await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.ReadBillCountSourceAsync(1, default));

        Assert.Contains("mismatched bill count projection", refusal.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACountSnapshotFailureRollsBackTheReleaseAndBothBillCountTables()
    {
        await ExecuteAsync("""
            CREATE FUNCTION fail_release_bill_count_write() RETURNS trigger LANGUAGE plpgsql AS $function$
            BEGIN
                RAISE EXCEPTION 'forced release bill count failure';
            END;
            $function$;
            CREATE TRIGGER fail_release_bill_count_write BEFORE INSERT ON release_bill_counts
                FOR EACH ROW EXECUTE FUNCTION fail_release_bill_count_write();
            """);
        var commit = new PublicationCommit(1, null, $"000001-{Guid.NewGuid():N}", [], [])
        {
            Withdrawals = [],
            Names = ReleaseNameFixtures.None
        };

        var failure = await Assert.ThrowsAsync<PostgresException>(() => publications.CommitAsync(
            "auth0|owner", commit, "bill-count-rollback", new string('a', 64), default));

        Assert.Equal("P0001", failure.SqlState);
        Assert.Empty(await ReadAsync("SELECT release_number::text FROM publication_releases"));
        Assert.Empty(await ReadAsync("SELECT release_number::text FROM release_officials"));
        Assert.Empty(await TotalsAsync(1));
        Assert.Empty(await MembersAsync(1));
    }

    [Fact]
    public async Task OwnerBackfillWritesTheRowsThatTheReadOnlyVerifierAcceptsAndReplayChangesNothing()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);

        var first = await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);
        var replay = await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);

        Assert.Equal(ReleaseSnapshotWrite.Added, first);
        Assert.Equal(ReleaseSnapshotWrite.AlreadyPresent, replay);
        Assert.Equal(["119|1|2"], await TotalsAsync(1));
        Assert.Equal(["119|p1|1|0", "119|p2|0|1"], await MembersAsync(1));
        Assert.Equal(BillCountStatus.Verified, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));
    }

    [Theory]
    [InlineData("UPDATE release_bill_counts SET bills = 0 WHERE release_number = 1", BillCountStatus.DifferentRows)]
    [InlineData("UPDATE release_bill_counts SET expected_member_row_count = 1 WHERE release_number = 1", BillCountStatus.DifferentRows)]
    [InlineData("UPDATE release_official_bill_counts SET sponsored = 2 WHERE official_id = 'p1'", BillCountStatus.DifferentRows)]
    [InlineData("DELETE FROM release_official_bill_counts WHERE official_id = 'p2'", BillCountStatus.DifferentRows)]
    [InlineData("INSERT INTO release_officials (release_number, official_id, name) VALUES (1, 'p3', 'p3'); INSERT INTO release_official_bill_counts (release_number, congress, official_id, sponsored, cosponsored) VALUES (1, 119, 'p3', 1, 0)", BillCountStatus.DifferentRows)]
    [InlineData("INSERT INTO release_bill_counts (release_number, congress, bills, expected_member_row_count) VALUES (1, 118, 0, 0)", BillCountStatus.DifferentRows)]
    [InlineData("DELETE FROM release_official_bill_counts; DELETE FROM release_bill_fate_counts; DELETE FROM release_bill_counts", BillCountStatus.MissingRows)]
    [InlineData("UPDATE release_official_record_counts SET bills = 2 WHERE official_id = 'p1'", BillCountStatus.DifferentRows)]
    [InlineData("DELETE FROM release_official_record_counts WHERE official_id = 'p2'", BillCountStatus.DifferentRows)]
    [InlineData("DELETE FROM release_official_record_counts", BillCountStatus.MissingRows)]
    [InlineData("UPDATE release_bill_fate_counts SET unknown_stage = 0 WHERE release_number = 1", BillCountStatus.DifferentRows)]
    [InlineData("INSERT INTO release_bill_fate_counts (release_number, congress, origin_chamber, bills, passed_chamber, unknown_stage) VALUES (1, 119, 'Senate', 0, 0, 0)", BillCountStatus.DifferentRows)]
    [InlineData("DELETE FROM release_bill_fate_counts", BillCountStatus.MissingRows)]
    public async Task VerifierFindsMissingExtraAndChangedRowsInBothDirectionsAndTreatsNoRowsAsAFailure(string mutation, BillCountStatus expected)
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);
        await ExecuteAsync(mutation);

        Assert.Equal(expected, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));
    }

    [Fact]
    public async Task OwnerBackfillAddsTheOfficialRecordCountsToAReleaseThatHasOnlyBillCountsAndRefusesAChangedRecordCount()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);
        await ExecuteAsync("DELETE FROM release_official_record_counts");

        Assert.Equal(BillCountStatus.MissingRows, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(ReleaseSnapshotWrite.Added, await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(["p1|0|0|1|0|0", "p2|0|0|0|0|0"], await RecordCountsAsync(1));
        Assert.Equal(BillCountStatus.Verified, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));

        await ExecuteAsync("UPDATE release_official_record_counts SET votes = 3 WHERE official_id = 'p2'");
        await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(["p1|0|0|1|0|0", "p2|0|3|0|0|0"], await RecordCountsAsync(1));
    }

    /// <summary>The base rate numerator counts the stored furthest stage past one chamber, the same stage that the official page counts. A bill with no stored stage is counted apart, so a page can refuse a partial rate.</summary>
    [Fact]
    public async Task FateCountsSplitTheBillsByChamberOfOriginAndCountOnlyStoredStagesPastOneChamber()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1")]) with { BillType = "hr" }, 1);
        await AddActionRevisionAsync(Action('b', 119, [Sponsor("p1")]) with { BillType = "hres" }, 1);
        await AddActionRevisionAsync(Action('c', 119, [Sponsor("p1")]) with { BillType = "sjres" }, 1);
        await AddActionRevisionAsync(Action('d', 119, [Sponsor("p1")]) with { BillType = "s" }, 1);
        await AddActionRevisionAsync(Action('e', 119, [Sponsor("p1")]) with { BillType = "s" }, 1);
        await AddStageAsync(1, 'a', "BecameLaw");
        await AddStageAsync(1, 'b', "Introduced");
        await AddStageAsync(1, 'c', "PassedBothChambers");
        await AddStageAsync(1, 'd', "PassedOneChamber");

        await FillAsync(1, 119);

        Assert.Equal(["119|House|2|1|0", "119|Senate|3|2|1"], await FatesAsync(1));
    }

    /// <summary>A stored stage that the pinned status goes past cannot be trusted, and the official page refuses its stage counts then. The snapshot must count such a bill apart, or the base rate leaves it out of the passed count.</summary>
    [Fact]
    public async Task FateCountsCountABillApartWhenItsPinnedStatusGoesPastTheStoredStageOrHasNoStageYet()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        foreach (var id in "abcd") await AddActionRevisionAsync(Action(id, 119, [Sponsor("p1")]) with { BillType = "hr" }, 1);
        await AddStageAsync(1, 'a', "Introduced");
        await AddStageAsync(1, 'b', "PassedOneChamber");
        await AddStageAsync(1, 'c', "Introduced");
        await AddStageAsync(1, 'd', "Introduced");
        await AddStatusAsync(1, 'a', "'PassedHouse'");
        await AddStatusAsync(1, 'b', "'PassedHouse'");
        await AddStatusAsync(1, 'c', "NULL");

        await FillAsync(1, 119);

        Assert.Equal(["119|House|4|1|2"], await FatesAsync(1));
    }

    [Fact]
    public async Task FateCountsRefuseABillTypeThatNoChamberOwns()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1")]) with { BillType = "xyz" }, 1);
        await AddStageAsync(1, 'a', "Introduced");

        var failure = await Assert.ThrowsAsync<PostgresException>(() => FillAsync(1, 119));
        Assert.Equal(PostgresErrorCodes.NotNullViolation, failure.SqlState);
    }

    [Fact]
    public async Task OwnerBackfillAddsTheFateCountsToAReleaseThatLacksThemAndRefusesAChangedSnapshot()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);
        await ExecuteAsync("DELETE FROM release_bill_fate_counts");

        Assert.Equal(BillCountStatus.MissingRows, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(ReleaseSnapshotWrite.Added, await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(["119|House|1|0|1"], await FatesAsync(1));
        Assert.Equal(BillCountStatus.Verified, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));

        await ExecuteAsync("UPDATE release_bill_fate_counts SET unknown_stage = 0");
        await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Equal(["119|House|1|0|0"], await FatesAsync(1));
    }

    [Fact]
    public async Task VerifierOnAReleaseWithNoRowsWritesNothing()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);

        var status = await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default);

        Assert.Equal(BillCountStatus.MissingRows, status);
        Assert.Empty(await TotalsAsync(1));
        Assert.Empty(await MembersAsync(1));
    }

    [Fact]
    public async Task PartialExistingSnapshotIsRefusedByTheOwnerWriteAndNotRepaired()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        await publications.CommitBillCountsAsync(release, members, NoServedDirectory, default);
        await ExecuteAsync("DELETE FROM release_official_bill_counts WHERE official_id = 'p2'");

        await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));

        Assert.Equal(["119|p1|1|0"], await MembersAsync(1));
    }

    [Fact]
    public async Task OwnerWriteRefusesAReleaseThatWasRetiredAfterItsFilesWereChecked()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        for (var number = 2; number <= 31; number++) await AddReleaseAsync(number, Published);

        var refusal = await Assert.ThrowsAsync<InvalidDataException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));

        Assert.Contains("no longer retained", refusal.Message, StringComparison.Ordinal);
        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task OwnerWriteRefusesAReleaseWhoseDirectoryChangedOrThatNoLongerExists()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);

        await Assert.ThrowsAsync<InvalidDataException>(() => publications.CommitBillCountsAsync(
            release with { DirectoryName = "000001-changed" }, members, NoServedDirectory, default));
        await Assert.ThrowsAsync<InvalidDataException>(() => publications.CommitBillCountsAsync(
            release with { ReleaseNumber = 99 }, members, NoServedDirectory, default));

        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task OwnerWriteAndVerifierRefuseMembershipThatDiffersFromWhatTheFilesWereCheckedAgainstInEitherDirection()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        var missing = members.Take(members.Length - 1).ToArray();
        var extra = members.Append(members[0] with { RecordId = new string('f', 64) }).ToArray();

        foreach (var checkedMembers in new[] { missing, extra })
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => publications.CommitBillCountsAsync(release, checkedMembers, NoServedDirectory, default));
            await Assert.ThrowsAsync<InvalidDataException>(() => publications.VerifyBillCountsAsync(release, checkedMembers, NoServedDirectory, default));
        }

        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task ReleaseWithoutAnyCongressCoverageIsRefusedByTheWriteAndFailsTheVerifier()
    {
        await AddReleaseAsync(1, new DateTimeOffset(1900, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var (release, members) = await ReleaseAndMembersAsync(1);

        await Assert.ThrowsAsync<BillCountRefusedException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));

        Assert.Equal(BillCountStatus.MissingRows, await publications.VerifyBillCountsAsync(release, members, NoServedDirectory, default));
        Assert.Empty(await TotalsAsync(1));
    }

    [Fact]
    public async Task ACountWriteFailureRollsBackBothTablesOfTheOwnerWrite()
    {
        await SeedConvertibleReleaseAsync();
        var (release, members) = await ReleaseAndMembersAsync(1);
        await ExecuteAsync("""
            CREATE FUNCTION fail_member_count_write() RETURNS trigger LANGUAGE plpgsql AS $function$
            BEGIN
                RAISE EXCEPTION 'forced member count failure';
            END;
            $function$;
            CREATE TRIGGER fail_member_count_write BEFORE INSERT ON release_official_bill_counts
                FOR EACH ROW EXECUTE FUNCTION fail_member_count_write();
            """);

        var failure = await Assert.ThrowsAsync<PostgresException>(() => publications.CommitBillCountsAsync(release, members, NoServedDirectory, default));

        Assert.Equal("P0001", failure.SqlState);
        Assert.Empty(await TotalsAsync(1));
        Assert.Empty(await MembersAsync(1));
    }

    [Fact]
    public async Task ReleasePagesFollowTheCursorPinTheSelectionAndGoStaleWhenItChanges()
    {
        foreach (var number in new[] { 1, 2, 3 }) await AddReleaseAsync(number, Published.AddDays(number));

        var first = await publications.ReadBillCountReleasePageAsync(0, null, 2, NoServedDirectory, default);
        var second = await publications.ReadBillCountReleasePageAsync(2, first.SelectionFingerprint, 2, NoServedDirectory, default);
        await AddReleaseAsync(4, Published.AddDays(4));
        var stale = await publications.ReadBillCountReleasePageAsync(2, first.SelectionFingerprint, 2, NoServedDirectory, default);

        Assert.Equal(new[] { 1, 2 }, first.Releases.Select(release => release.ReleaseNumber));
        Assert.True(first.HasMore);
        Assert.Equal(new[] { 3 }, second.Releases.Select(release => release.ReleaseNumber));
        Assert.False(second.HasMore);
        Assert.True(stale.StaleCursor);
        Assert.Empty(stale.Releases);
        Assert.NotEqual(first.SelectionFingerprint, await publications.ReadRetainedReleaseFingerprintAsync(NoServedDirectory, default));
    }

    [Fact]
    public async Task SourceHoldsTheMembersProjectionsVotesAndOfficialsOfOneRelease()
    {
        await SeedConvertibleReleaseAsync();
        await ViewsSeed.AddVotesAsync(connectionString, new SeededVote('d', "2026-05-05") { Congress = 118, FirstRelease = 1 });

        var source = await publications.ReadBillCountSourceAsync(1, default);

        Assert.Equal(2, source.Members.Count);
        var action = Assert.Single(source.Actions);
        Assert.Equal(119, action.Congress);
        Assert.Equal(["p1"], action.SponsorIds.ToArray());
        Assert.Equal(["p2"], action.CosponsorIds.ToArray());
        Assert.NotNull(action.EventOn);
        Assert.Equal(118, Assert.Single(source.Votes).Congress);
        Assert.Equal(["p1", "p2"], source.OfficialIds.Order().ToArray());
    }

    private static Task<string?> NoServedDirectory(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    private async Task SeedConvertibleReleaseAsync()
    {
        await AddReleaseAsync(1, Published);
        await AddReleaseOfficialsAsync(1, "p1", "p2");
        await AddActionRevisionAsync(Action('a', 119, [Sponsor("p1"), Cosponsor("p2")]), 1);
    }

    private async Task<(PublicationReleaseSummary Release, PublishedRevisionBinding[] Members)> ReleaseAndMembersAsync(int number) =>
        ((await publications.ListAllAsync(default)).Single(release => release.ReleaseNumber == number), await SelectedBindingsAsync(number));

    private static ActionDraftRevision Action(char id, int congress, ActionSponsorship[] sponsorships, int revision = 1)
    {
        var revisionId = new string(id, 64);
        return ActionRevisionFixtures.Model(revision) with
        {
            RecordId = revisionId,
            CandidateId = new string('c', 64),
            Fingerprint = new string('d', 64),
            Congress = congress,
            BillNumber = id,
            Sponsorships = [.. sponsorships]
        };
    }

    private static ActionSponsorship Sponsor(string personId) => ActionRevisionFixtures.Sponsorship() with
    { PersonId = personId, Role = ActionSponsorshipRole.Sponsor };

    private static ActionSponsorship Cosponsor(string personId) => ActionRevisionFixtures.Sponsorship() with
    { PersonId = personId, Role = ActionSponsorshipRole.Cosponsor };

    private async Task AddActionRevisionAsync(ActionDraftRevision revision, int firstRelease, int? lastRelease = null)
    {
        await ActionRevisionSeeder.AddAsync(connectionString, revision);
        var last = lastRelease?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        await ExecuteAsync($"INSERT INTO publication_record_states (kind, record_id, first_release, revision_number, last_release) VALUES ('action', '{revision.RecordId}', {firstRelease}, {revision.RevisionNumber}, {last})");
    }

    private async Task AddReleaseAsync(int release, DateTimeOffset publishedAt) =>
        await ViewsSeed.ActivateReleaseAsync(connectionString, release, publishedAt);

    private Task AddReleaseOfficialsAsync(int release, params string[] officialIds) => ExecuteAsync(string.Join('\n', officialIds.Select(id => $"""
        INSERT INTO release_officials (release_number, official_id, name) VALUES ({release}, '{id}', '{id}');
        """)));

    private Task FillAsync(int release, int congress) => StoredBillCounts.FillAsync(connectionString, release, congress);

    private Task<PublishedRevisionBinding[]> SelectedBindingsAsync(int release) => StoredBillCounts.SelectedBindingsAsync(connectionString, release);

    private static Task FillInTransactionAsync(CollectionAttemptDbContext db, int release, int congress, PublishedRevisionBinding[] bindings) =>
        StoredBillCounts.FillInTransactionAsync(db, release, congress, bindings);

    private Task<string[]> TotalsAsync(int release) => ReadAsync($"""
        SELECT congress || '|' || bills || '|' || expected_member_row_count
          FROM release_bill_counts WHERE release_number = {release} ORDER BY congress
        """);

    private Task<string[]> MembersAsync(int release) => ReadAsync($"""
        SELECT congress || '|' || official_id || '|' || sponsored || '|' || cosponsored
          FROM release_official_bill_counts WHERE release_number = {release}
         ORDER BY congress, official_id
        """);

    private Task<string[]> RecordCountsAsync(int release) => ReadAsync($"""
        SELECT official_id || '|' || records || '|' || votes || '|' || bills || '|' || statements || '|' || executive_actions
          FROM release_official_record_counts WHERE release_number = {release} ORDER BY official_id
        """);

    private Task<string[]> FatesAsync(int release) => ReadAsync($"""
        SELECT congress || '|' || origin_chamber || '|' || bills || '|' || passed_chamber || '|' || unknown_stage
          FROM release_bill_fate_counts WHERE release_number = {release} ORDER BY origin_chamber
        """);

    private Task AddStatusAsync(int release, char id, string status) => ExecuteAsync($"""
        SET session_replication_role = replica;
        INSERT INTO release_bill_statuses (release_number, record_id, latest_action_text, latest_action_date, read_at_utc_ticks, status)
        VALUES ({release}, '{new string(id, 64)}', 'Text.', '2026-03-05', 1, {status});
        """);

    private Task AddStageAsync(int release, char id, string stage) => ExecuteAsync($"""
        SET session_replication_role = replica;
        INSERT INTO published_bill_histories (detail_job_id, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count, furthest_stage)
        VALUES ('history-{id}', 'congress', 119, 'hr', 1, 1, 0, '{stage}');
        INSERT INTO release_bill_histories (release_number, record_id, detail_job_id) VALUES ({release}, '{new string(id, 64)}', 'history-{id}');
        """);

    private async Task<string[]> ReadAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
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
