using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLens.Infrastructure.Collection.Migrations
{
    /// <inheritdoc />
    public partial class RelationshipPilotBindings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_match_basis",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_quote",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_review_decisions_reason_code",
                table: "relationship_review_decisions");

            migrationBuilder.AlterColumn<string>(
                name: "match_basis",
                table: "relationship_revisions",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "speaker_origin",
                table: "relationship_revisions",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "target_passage_extraction_id",
                table: "relationship_revisions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "target_passage_length",
                table: "relationship_revisions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "target_passage_start",
                table: "relationship_revisions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "target_role",
                table: "relationship_revisions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "as_of_utc_ticks",
                table: "relationship_analysis_runs",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "candidate_set_digest",
                table: "relationship_analysis_runs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "retrieval_method_version",
                table: "relationship_analysis_runs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_relationship_revisions_target_passage_extraction_id",
                table: "relationship_revisions",
                column: "target_passage_extraction_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_match_basis",
                table: "relationship_revisions",
                sql: "match_basis IN ('BillNumber', 'BillTitle', 'OfficialCitation', 'LexicalMatch', 'SemanticMatch')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_quote",
                table: "relationship_revisions",
                sql: "statement_quote_length <= 4096\nAND (match_basis NOT IN ('BillNumber', 'BillTitle')\n     OR statement_quote_extraction_id = match_extraction_id\n        AND statement_quote_start <= match_start\n        AND match_start + match_length <= statement_quote_start + statement_quote_length)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_speaker_origin",
                table: "relationship_revisions",
                sql: "speaker_origin IN ('MemberOwnWords', 'OfficeNarrative', 'QuotedThirdParty')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_target_passage",
                table: "relationship_revisions",
                sql: "(target_passage_extraction_id IS NULL) = (target_passage_start IS NULL) AND (target_passage_extraction_id IS NULL) = (target_passage_length IS NULL) AND target_passage_start >= 0 AND target_passage_length > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_target_role",
                table: "relationship_revisions",
                sql: "target_role IN ('SpecificMotion', 'WholeBillPackage', 'Procedural', 'NoIndividualCast', 'BillEditionSponsorship')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_review_decisions_reason_code",
                table: "relationship_review_decisions",
                sql: "reason_code IN ('NotRelated', 'Duplicate', 'InsufficientEvidence')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_analysis_runs_as_of_utc_ticks",
                table: "relationship_analysis_runs",
                sql: "as_of_utc_ticks BETWEEN 0 AND 3155378975999999999");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_analysis_runs_pilot_context",
                table: "relationship_analysis_runs",
                sql: "(candidate_set_digest IS NULL OR candidate_set_digest ~ '^[0-9a-f]{64}$') AND (retrieval_method_version IS NULL OR btrim(retrieval_method_version) <> '' AND length(retrieval_method_version) <= 64)");

            migrationBuilder.AddForeignKey(
                name: "FK_relationship_revisions_document_extractions_target_passage_~",
                table: "relationship_revisions",
                column: "target_passage_extraction_id",
                principalTable: "document_extractions",
                principalColumn: "extraction_id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_relationship_revisions_document_extractions_target_passage_~",
                table: "relationship_revisions");

            migrationBuilder.DropIndex(
                name: "IX_relationship_revisions_target_passage_extraction_id",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_match_basis",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_quote",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_speaker_origin",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_target_passage",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_revisions_target_role",
                table: "relationship_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_review_decisions_reason_code",
                table: "relationship_review_decisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_analysis_runs_as_of_utc_ticks",
                table: "relationship_analysis_runs");

            migrationBuilder.DropCheckConstraint(
                name: "ck_relationship_analysis_runs_pilot_context",
                table: "relationship_analysis_runs");

            migrationBuilder.DropColumn(
                name: "speaker_origin",
                table: "relationship_revisions");

            migrationBuilder.DropColumn(
                name: "target_passage_extraction_id",
                table: "relationship_revisions");

            migrationBuilder.DropColumn(
                name: "target_passage_length",
                table: "relationship_revisions");

            migrationBuilder.DropColumn(
                name: "target_passage_start",
                table: "relationship_revisions");

            migrationBuilder.DropColumn(
                name: "target_role",
                table: "relationship_revisions");

            migrationBuilder.DropColumn(
                name: "as_of_utc_ticks",
                table: "relationship_analysis_runs");

            migrationBuilder.DropColumn(
                name: "candidate_set_digest",
                table: "relationship_analysis_runs");

            migrationBuilder.DropColumn(
                name: "retrieval_method_version",
                table: "relationship_analysis_runs");

            migrationBuilder.AlterColumn<string>(
                name: "match_basis",
                table: "relationship_revisions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(24)",
                oldMaxLength: 24,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_match_basis",
                table: "relationship_revisions",
                sql: "match_basis IN ('BillNumber', 'BillTitle')");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_revisions_quote",
                table: "relationship_revisions",
                sql: "statement_quote_length <= 4096 AND statement_quote_extraction_id = match_extraction_id\nAND statement_quote_start <= match_start AND match_start + match_length <= statement_quote_start + statement_quote_length");

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationship_review_decisions_reason_code",
                table: "relationship_review_decisions",
                sql: "reason_code IN ('NotRelated', 'Duplicate')");
        }
    }
}
