using System.Data.Common;
using CivicLens.Infrastructure.Collection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Collections.Immutable;
using CivicLens.Application.Collection.Bills;
using CivicLens.Application.Publication;
using CivicLens.Infrastructure.Publication;
using CivicLens.Tests.Application.Publication;
using CivicLens.Tests.Fixtures;
using Npgsql;

namespace CivicLens.Tests.Infrastructure.Collection.BillStream;

public sealed partial class PostgresBillStreamTests
{
    [Fact]
    public async Task ProjectionVersionsAllowCoexistingCopiesAndTheReleaseBindingRefusesAVersionThatHasNoCopy()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var detailJobId = (string)(await ScalarAsync("SELECT detail_job_id FROM bill_gates"))!;
        await ExecuteAsync(connectionString, string.Join('\n', Enumerable.Range(1, 3).Select(number => $"""
            INSERT INTO publication_releases (release_number, directory_name, actor_subject, published_at_utc_ticks, record_count, is_active)
            VALUES ({number}, '{number:D6}-{Guid.NewGuid():N}', 'history-test', 0, 1, {(number == 2 ? "true" : "false")});
            """)));
        await ExecuteAsync(connectionString, $"""
            INSERT INTO published_bill_histories
                (detail_job_id, projection_version, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count, public_law)
            SELECT detail_job_id, versions.projection_version, source_id, congress, bill_type, bill_number, 638713728000000000, 1, '119-21'
              FROM bill_gates CROSS JOIN (VALUES (0), (1)) AS versions(projection_version)
             WHERE detail_job_id = '{detailJobId}';
            INSERT INTO published_bill_history_actions
                (detail_job_id, projection_version, position, action_date, action_time, text, type, action_code, source_system_code, source_system_name)
            VALUES ('{detailJobId}', 0, 0, DATE '2025-03-02', TIME '13:45:10', 'Legacy action', 'Floor', 'H8D000', 2, 'House floor actions'),
                   ('{detailJobId}', 1, 0, DATE '2025-03-02', TIME '13:45:10', 'Verified action', 'Floor', 'H8D000', 2, 'House floor actions');
            INSERT INTO release_bill_histories (release_number, record_id, detail_job_id, projection_version)
            VALUES (1, '{RecordId}', '{detailJobId}', 0), (2, '{RecordId}', '{detailJobId}', 1);
            """);

        var incorrectVersion = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connectionString, $"""
            INSERT INTO release_bill_histories (release_number, record_id, detail_job_id, projection_version) VALUES (3, '{RecordId}', '{detailJobId}', 2)
            """));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, incorrectVersion.SqlState);
        Assert.Equal("1|Legacy action,2|Verified action", await ScalarAsync("""
            SELECT string_agg(rh.release_number::text || '|' || a.text, ',' ORDER BY rh.release_number)
              FROM release_bill_histories rh
              JOIN published_bill_history_actions a ON a.detail_job_id = rh.detail_job_id AND a.projection_version = rh.projection_version
            """));
        Assert.Equal("0,1|0,1|0,1", await ScalarAsync("""
            SELECT (SELECT string_agg(projection_version::text, ',' ORDER BY projection_version) FROM published_bill_histories)
                 || '|' || (SELECT string_agg(projection_version::text, ',' ORDER BY projection_version) FROM published_bill_history_actions)
                 || '|' || (SELECT string_agg(projection_version::text, ',' ORDER BY projection_version) FROM release_bill_histories)
            """));
        Assert.Equal("PRIMARY KEY (detail_job_id, projection_version)", await ScalarAsync(PrimaryKeyOf("published_bill_histories")));
        Assert.Equal("PRIMARY KEY (detail_job_id, projection_version, \"position\")", await ScalarAsync(PrimaryKeyOf("published_bill_history_actions")));
        Assert.Equal("PRIMARY KEY (release_number, record_id)", await ScalarAsync(PrimaryKeyOf("release_bill_histories")));
    }

    private static string PrimaryKeyOf(string table) => $"SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conrelid = '{table}'::regclass AND contype = 'p'";

    [Fact]
    public async Task VerifiedCopiesAndReleaseBindingsDoNotOverwriteLegacyEmptyHistoryOfTheSameCapture()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("recovered-representation");
        var admitted = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        await AdmitActionsAsync(admitted.Jobs.Single(job => job.Url.Contains("/actions?")).JobId,
            new CongressBillActionsPage([HistoryAction("First recovered action."), HistoryAction("Second recovered action.")], null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        await ExecuteAsync(connectionString, $"""
            INSERT INTO published_bill_histories
                (detail_job_id, projection_version, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count)
            SELECT detail_job_id, 0, source_id, congress, bill_type, bill_number, {capture.ObservedAtUtc.UtcTicks}, 0
              FROM bill_gates WHERE detail_job_id = '{capture.DetailJobId}';
            """);
        var legacy = await ScalarWithParametersAsync("SELECT to_jsonb(h)::text FROM published_bill_histories h WHERE detail_job_id = @id AND projection_version = 0",
            new NpgsqlParameter("id", capture.DetailJobId));
        Assert.Equal(2, Assert.Single(await ReadBillInputsAsync([RecordId])).History!.ActionCount);
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);
        await publications.PrepareBillHistoriesAsync([capture], default);
        await publications.PrepareBillHistoriesAsync([capture], default);
        Assert.Equal(2L, await ScalarWithParametersAsync("SELECT count(*) FROM published_bill_histories WHERE detail_job_id = @id",
            new NpgsqlParameter("id", capture.DetailJobId)));
        Assert.Equal(legacy, await ScalarWithParametersAsync("SELECT to_jsonb(h)::text FROM published_bill_histories h WHERE detail_job_id = @id AND projection_version = 0",
            new NpgsqlParameter("id", capture.DetailJobId)));

        var first = new PublicationCommit(1, null, $"000001-{Guid.NewGuid():N}",
            [new(CivicLens.Publication.Contracts.PublishedRecordKind.Action, RecordId, 1)], [])
        {
            Names = ReleaseNameFixtures.None,
            Withdrawals = [],
            AddedEntries = [PublishedEntryFixtures.Action(RecordId, UpdatedAt)]
        };
        first = await PublishedEntryFixtures.WithCorrectionHistoriesAsync(publications, first);
        await publications.CommitAsync("owner", first, "legacy-binding", new string('0', 64), default);
        await ExecuteAsync(connectionString, $"""
            INSERT INTO release_bill_histories (release_number, record_id, detail_job_id, projection_version)
            VALUES (1, '{RecordId}', '{capture.DetailJobId}', 0);
            """);
        Assert.Equal(0, await ScalarAsync("SELECT history_action_count FROM public_api.bills"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM public_api.bill_actions"));

        var second = first with
        {
            ReleaseNumber = 2,
            BaseReleaseNumber = 1,
            DirectoryName = $"000002-{Guid.NewGuid():N}",
            AddedEntries = [],
            BillHistories = [new(RecordId, capture.DetailJobId, capture.ProjectionVersion)]
        };
        second = await PublishedEntryFixtures.WithCorrectionHistoriesAsync(publications, second);
        await publications.CommitAsync("owner", second, "verified-binding", new string('1', 64), default);

        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM public_api.bills"));
        Assert.Equal(2, await ScalarAsync("SELECT history_action_count FROM public_api.bills"));
        Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM public_api.bill_actions"));
        Assert.Equal(0, await ScalarAsync("SELECT projection_version FROM release_bill_histories WHERE release_number = 1"));
        Assert.Equal(legacy, await ScalarWithParametersAsync("SELECT to_jsonb(h)::text FROM published_bill_histories h WHERE detail_job_id = @id AND projection_version = 0",
            new NpgsqlParameter("id", capture.DetailJobId)));
    }

    [Fact]
    public async Task AnUnverifiedClosedChainIsNotHistoryEvenWhenALegacyEmptyCopyExists()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        await ExecuteAsync(connectionString, $"""
            INSERT INTO published_bill_histories
                (detail_job_id, projection_version, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count)
            SELECT detail_job_id, 0, source_id, congress, bill_type, bill_number, {capture.ObservedAtUtc.UtcTicks}, 0
              FROM bill_gates WHERE detail_job_id = '{capture.DetailJobId}';
            UPDATE bill_pages SET imported_count = NULL WHERE detail_job_id = '{capture.DetailJobId}' AND role = 'Actions';
            """);

        Assert.Null(Assert.Single(await ReadBillInputsAsync([RecordId])).History);
    }

    [Fact]
    public async Task ACopyThatDisagreesWithItsVerifiedImportCountRollsBackItsParentAndBody()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("wrong-import-count");
        var admitted = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        await AdmitActionsAsync(admitted.Jobs.Single(job => job.Url.Contains("/actions?")).JobId,
            new CongressBillActionsPage([HistoryAction("First."), HistoryAction("Second.")], null));
        await ExecuteAsync(connectionString, $"UPDATE bill_pages SET imported_count = 1 WHERE detail_job_id = '{newer}' AND role = 'Actions'");
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);

        await Assert.ThrowsAsync<InvalidDataException>(() => publications.PrepareBillHistoriesAsync([capture], default));

        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_history_actions"));
    }

    [Fact]
    public async Task ANewStatusCanBePublishedWithThePreviousCompletedHistoryWhileTheNewHistoryIsIncomplete()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var previousDetail = (string)(await ScalarAsync("SELECT detail_job_id FROM bill_gates"))!;
        var newer = await EnqueueDetailAsync("newer-history");
        await AdmitDetailAsync(newer,
            DetailBill(UpdatedAt.AddDays(1), cosponsors: 0, latestAction: new(new DateOnly(2025, 3, 4), "Passed Senate.")),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));

        var input = Assert.Single(await ReadBillInputsAsync([RecordId]));

        Assert.Equal("Passed Senate.", input.Status!.Status.Text);
        Assert.Equal(new DateOnly(2025, 3, 4), input.Status.Status.Date);
        Assert.Equal(previousDetail, input.History!.DetailJobId);
        Assert.Equal(0, input.History.ActionCount);
    }

    [Fact]
    public async Task AClosedEmptyActionsChainIsAHistoryAndAnUnclosedNewerChainIsNot()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var previousDetail = (string)(await ScalarAsync("SELECT detail_job_id FROM bill_gates"))!;
        var initial = Assert.Single(await ReadBillInputsAsync([RecordId]));
        Assert.Equal(previousDetail, initial.History!.DetailJobId);
        Assert.Equal(0, initial.History.ActionCount);

        var newer = await EnqueueDetailAsync("unclosed-history");
        var result = await AdmitDetailAsync(newer,
            DetailBill(UpdatedAt.AddDays(1), cosponsors: 0), BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var newerActions = result.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        var next = await AdmitActionsAsync(newerActions,
            new CongressBillActionsPage([HistoryAction("Not yet complete.")], ActionsNext(250)));
        await AdmitActionsAsync(next.Jobs.Single().JobId, new CongressBillActionsPage([HistoryAction("Still open.")], ActionsNext(500)));

        var input = Assert.Single(await ReadBillInputsAsync([RecordId]));

        Assert.Equal(previousDetail, input.History!.DetailJobId);
        Assert.Equal(0, input.History.ActionCount);
    }

    [Fact]
    public async Task ANewCompletedHistoryIsSelectedEvenWhenTheLatestStatusTextDoesNotChange()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var status = new CongressBillLatestAction(new DateOnly(2025, 3, 4), "Passed Senate.");
        var incompleteDetail = await EnqueueDetailAsync("same-status-incomplete");
        await AdmitDetailAsync(incompleteDetail,
            DetailBill(UpdatedAt.AddDays(1), cosponsors: 0, latestAction: status), BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var before = Assert.Single(await ReadBillInputsAsync([RecordId]));
        var completedDetail = await EnqueueDetailAsync("same-status-complete");
        var detail = await AdmitDetailAsync(completedDetail,
            DetailBill(UpdatedAt.AddDays(2), cosponsors: 0, latestAction: status), BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        await AdmitActionsAsync(actions, new CongressBillActionsPage([HistoryAction("New completed action.")], null));

        var after = Assert.Single(await ReadBillInputsAsync([RecordId]));

        Assert.Equal(before.Status!.Status.Text, after.Status!.Status.Text);
        Assert.Equal(before.Status.Status.Date, after.Status.Status.Date);
        Assert.Equal(completedDetail, after.History!.DetailJobId);
        Assert.NotEqual(before.History!.DetailJobId, after.History.DetailJobId);
    }

    [Fact]
    public async Task TheHistoryObservationTimeIsTheLatestCapturedPageTimeNotTheGateTime()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("history-pages");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        var first = await AdmitActionsAsync(actions,
            new CongressBillActionsPage([HistoryAction("First page.")], ActionsNext(250)));
        await AdmitActionsAsync(first.Jobs.Single().JobId, new CongressBillActionsPage([HistoryAction("Last page.")], null));

        var input = Assert.Single(await ReadBillInputsAsync([RecordId]));
        var maxPageObservation = (long)(await ScalarWithParametersAsync("""
            SELECT max(c.observed_at_utc_ticks)
              FROM bill_pages p
              JOIN document_extractions e ON e.extraction_id = p.extraction_id
              JOIN collection_attempts c ON c.attempt_id = e.attempt_id
             WHERE p.detail_job_id = @detail AND p.role = 'Actions'
            """, new NpgsqlParameter("detail", newer)))!;
        var gateCreatedAt = (long)(await ScalarWithParametersAsync("SELECT created_at_utc_ticks FROM bill_gates WHERE detail_job_id = @detail",
            new NpgsqlParameter("detail", newer)))!;

        Assert.Equal(maxPageObservation, input.History!.ObservedAtUtc.UtcTicks);
        Assert.NotEqual(gateCreatedAt, input.History.ObservedAtUtc.UtcTicks);
        Assert.Equal(2, input.History.ActionCount);
    }

    [Fact]
    public async Task PreparingHistoryCopiesTypedActionsOnceAndReusesTheImmutableCopy()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("typed-history");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        var action = new CongressBillAction(new DateOnly(2025, 3, 2), new TimeOnly(13, 45, 10), "Passed House.",
            "Floor", "H8D000", 2, "House floor actions", []);
        await AdmitActionsAsync(actions, new CongressBillActionsPage([action, HistoryAction("Introduced.")], null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        Assert.Equal(1, capture.ProjectionVersion);
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);

        await publications.PrepareBillHistoriesAsync([capture], default);
        await ExecuteAsync(connectionString, "UPDATE bill_actions SET text = 'Changed later.', action_time = NULL, type = NULL WHERE position = 0");
        await publications.PrepareBillHistoriesAsync([capture], default);

        Assert.Equal(1L, await ScalarWithParametersAsync("SELECT count(*) FROM published_bill_histories WHERE detail_job_id = @detail",
            new NpgsqlParameter("detail", capture.DetailJobId)));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            SELECT position, action_date::text, action_time::text, text, type, action_code, source_system_code, source_system_name
              FROM published_bill_history_actions WHERE detail_job_id = @detail ORDER BY position
            """, connection);
        command.Parameters.AddWithValue("detail", capture.DetailJobId);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal((0, "2025-03-02", "13:45:10", "Passed House.", "Floor", "H8D000", 2, "House floor actions"),
            (reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4),
                reader.GetString(5), reader.GetInt32(6), reader.GetString(7)));
        Assert.True(await reader.ReadAsync());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal("2025-03-01", reader.GetString(1));
        Assert.Equal("Introduced.", reader.GetString(3));
        foreach (var ordinal in new[] { 2, 4, 5, 6, 7 }) Assert.True(reader.IsDBNull(ordinal));
        Assert.False(await reader.ReadAsync());
    }

    [Fact]
    public async Task AHistoryCaptureWithWrongMetadataIsRejectedBeforeAnyCopyIsWritten()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("malformed-history-capture");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        await AdmitActionsAsync(actions, new CongressBillActionsPage([HistoryAction("Action.")], null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);

        await Assert.ThrowsAsync<PublicationConflictException>(() => publications.PrepareBillHistoriesAsync(
            [capture with { BillNumber = capture.BillNumber + 1 }], default));

        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_history_actions"));
    }

    [Fact]
    public async Task PublicLawComesOnlyFromAnExactOfficialActionInTheCompletedCopy()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("public-law-history");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        await AdmitActionsAsync(actions, new CongressBillActionsPage([
            HistoryAction("Became Public Law No: 119-21."), HistoryAction("Became Public Law No: 119-99. More text.")], null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        await PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current)
            .PrepareBillHistoriesAsync([capture], default);
        Assert.Equal("119-21", await ScalarWithParametersAsync("SELECT public_law FROM published_bill_histories WHERE detail_job_id = @detail",
            new NpgsqlParameter("detail", newer)));
    }

    [Fact]
    public async Task AProjectedHistoryStoresTheFurthestStageThatALaterReferralNeverLowers()
    {
        var detailJobId = await ProjectHistoryAsync("furthest-stage-history", [
            HistoryAction("Passed/agreed to in House: On passage Passed by voice vote."), HistoryAction("Referred to the Committee on Finance.")]);

        Assert.Equal("PassedOneChamber", await ScalarWithParametersAsync("SELECT furthest_stage FROM published_bill_histories WHERE detail_job_id = @detail",
            new NpgsqlParameter("detail", detailJobId)));
    }

    [Fact]
    public async Task TheBackfillOfFurthestStagesFillsOnlyNullStagesFromTheCopiedActionsAndARerunChangesNothing()
    {
        var detailJobId = await ProjectHistoryAsync("furthest-stage-backfill", [
            HistoryAction("Presented to President."), HistoryAction("Referred to the Committee on Finance.")]);
        await ExecuteAsync(connectionString, """
            INSERT INTO published_bill_histories (detail_job_id, projection_version, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, action_count)
            SELECT detail_job_id, 2, source_id, congress, bill_type, bill_number, observed_at_utc_ticks, 0 FROM published_bill_histories WHERE projection_version = 1;
            UPDATE published_bill_histories SET furthest_stage = NULL WHERE projection_version = 1;
            """);
        var scenario = new PublicationScenario();
        var backfill = StoredColumnsBackfills.WithoutRosters(
            PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current), scenario.Releases, scenario.Votes);

        var first = await backfill.ExecuteAsync(PublicationScenario.Owner);
        var stages = await ScalarWithParametersAsync(
            "SELECT string_agg(projection_version || '=' || furthest_stage, ',' ORDER BY projection_version) FROM published_bill_histories WHERE detail_job_id = @detail",
            new NpgsqlParameter("detail", detailJobId));
        await ExecuteAsync(connectionString, "UPDATE published_bill_histories SET furthest_stage = 'BecameLaw'");
        var second = await backfill.ExecuteAsync(PublicationScenario.Owner);

        Assert.Equal((2, 0), (first.BillHistoryStagesFilled, second.BillHistoryStagesFilled));
        Assert.Equal("1=PassedBothChambers,2=Introduced", stages);
        Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM published_bill_histories WHERE furthest_stage = 'BecameLaw'"));
    }

    private async Task<string> ProjectHistoryAsync(string idempotencyKey, CongressBillAction[] actions)
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync(idempotencyKey);
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0), BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        await AdmitActionsAsync(detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId, new CongressBillActionsPage(actions, null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        await PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current).PrepareBillHistoriesAsync([capture], default);
        return newer;
    }

    [Fact]
    public async Task AnInterruptedBodyInsertLeavesNoParentOrPartialActionsAndCanBeRetried()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var newer = await EnqueueDetailAsync("interrupted-history");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        var actions = detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId;
        await AdmitActionsAsync(actions, new CongressBillActionsPage([HistoryAction("First."), HistoryAction("Second.")], null));
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);
        await ExecuteAsync(connectionString, """
            CREATE FUNCTION fail_history_copy() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
              IF NEW.position = 1 THEN RAISE EXCEPTION 'Interrupted history copy'; END IF;
              RETURN NEW;
            END $$;
            CREATE TRIGGER fail_history_copy BEFORE INSERT ON published_bill_history_actions
                FOR EACH ROW EXECUTE FUNCTION fail_history_copy();
            """);

        var error = await Assert.ThrowsAsync<PostgresException>(() => publications.PrepareBillHistoriesAsync([capture], default));
        Assert.Equal("P0001", error.SqlState);
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM published_bill_history_actions"));
        await ExecuteAsync(connectionString, "DROP TRIGGER fail_history_copy ON published_bill_history_actions; DROP FUNCTION fail_history_copy();");
        await publications.PrepareBillHistoriesAsync([capture], default);
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
        Assert.Equal(2L, await ScalarAsync("SELECT count(*) FROM published_bill_history_actions"));
    }

    [Fact]
    public async Task ReusingSeveralCopiesBatchesTheirMetadataAndReadsNoOperationalBodies()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var first = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var newer = await EnqueueDetailAsync("second-copy");
        var detail = await AdmitDetailAsync(newer, DetailBill(UpdatedAt.AddDays(1), cosponsors: 0),
            BillGateOutcome.Passed(BillGateReason.CoveredSponsor));
        await AdmitActionsAsync(detail.Jobs.Single(job => job.Url.Contains("/actions?")).JobId,
            new CongressBillActionsPage([HistoryAction("Another capture.")], null));
        var second = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var counter = new HistoryReadCounter();
        var options = new DbContextOptionsBuilder<CollectionAttemptDbContext>().UseNpgsql(connectionString).AddInterceptors(counter).Options;
        var publications = new PostgresPublicationStore(new PooledDbContextFactory<CollectionAttemptDbContext>(options), TestCodeVersion.Current);
        await publications.PrepareBillHistoriesAsync([first, second], default);
        counter.Commands.Clear();

        await publications.PrepareBillHistoriesAsync([first, second], default);

        Assert.Single(counter.Commands);
        Assert.Contains("published_bill_histories", counter.Commands[0], StringComparison.Ordinal);
        Assert.DoesNotContain("bill_actions", counter.Commands[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFinalCommitRejectsMissingOrMisboundCopiesBeforeWritingAnyRelease()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var publications = PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current);
        await publications.PrepareBillHistoriesAsync([capture], default);
        var commit = new PublicationCommit(1, null, $"000001-{Guid.NewGuid():N}",
            [new(CivicLens.Publication.Contracts.PublishedRecordKind.Action, RecordId, 1)], [])
        {
            Names = ReleaseNameFixtures.None,
            Withdrawals = [],
            BillHistories = [new(RecordId, "missing-capture", BillHistoryCapture.CurrentProjectionVersion)]
        };
        await Assert.ThrowsAsync<PublicationConflictException>(() => publications.CommitAsync("owner", commit, "missing-history", new string('0', 64), default));
        await ExecuteAsync(connectionString, "UPDATE published_bill_histories SET bill_number = bill_number + 1");
        commit = commit with { BillHistories = [new(RecordId, capture.DetailJobId, capture.ProjectionVersion)] };
        await Assert.ThrowsAsync<PublicationConflictException>(() => publications.CommitAsync("owner", commit, "misbound-history", new string('1', 64), default));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM publication_releases"));
        Assert.Equal(0L, await ScalarAsync("SELECT count(*) FROM release_bill_histories"));
        await ExecuteAsync(connectionString, "UPDATE published_bill_histories SET bill_number = bill_number - 1");
        commit = commit with { AddedEntries = [PublishedEntryFixtures.Action(RecordId, UpdatedAt)] };
        commit = await PublishedEntryFixtures.WithCorrectionHistoriesAsync(publications, commit);
        await publications.CommitAsync("owner", commit, "valid-history", new string('2', 64), default);
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM release_bill_histories"));
    }

    [Fact]
    public async Task ConcurrentPreparationReportsAConflictAndTheLosingPublicationCanReuseTheCompletedCopy()
    {
        await DraftForReviewAsync(UpdatedAt, DraftableOutput);
        var capture = Assert.Single(await ReadBillInputsAsync([RecordId])).History!;
        var barrier = new HistoryPreparationBarrier();
        var options = new DbContextOptionsBuilder<CollectionAttemptDbContext>().UseNpgsql(connectionString).AddInterceptors(barrier).Options;
        var publications = new PostgresPublicationStore(new PooledDbContextFactory<CollectionAttemptDbContext>(options), TestCodeVersion.Current);

        async Task<Exception?> PrepareAsync()
        {
            try { await publications.PrepareBillHistoriesAsync([capture], default); return null; }
            catch (PublicationConflictException error) { return error; }
        }
        var outcomes = await Task.WhenAll(PrepareAsync(), PrepareAsync());

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is PublicationConflictException);
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
        await publications.PrepareBillHistoriesAsync([capture], default);
        Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM published_bill_histories"));
    }

    private sealed class HistoryPreparationBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int readers;

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context?.Database.CurrentTransaction is not null &&
                command.CommandText.Contains("published_bill_histories", StringComparison.Ordinal))
            {
                if (Interlocked.Increment(ref readers) == 2) ready.SetResult();
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            return result;
        }
    }

    private sealed class HistoryReadCounter : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private async Task<IReadOnlyList<BillPublicationInput>> ReadBillInputsAsync(ImmutableArray<string> recordIds) =>
        await PostgresPublicationStore.FromConnectionString(connectionString, TestCodeVersion.Current)
            .ReadBillInputsAsync(null, recordIds, default);

    private async Task<object?> ScalarWithParametersAsync(string sql, params NpgsqlParameter[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        return await command.ExecuteScalarAsync();
    }
}
