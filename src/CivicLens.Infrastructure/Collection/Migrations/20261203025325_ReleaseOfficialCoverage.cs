using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLens.Infrastructure.Collection.Migrations
{
    /// <inheritdoc />
    public partial class ReleaseOfficialCoverage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "release_official_coverage",
                columns: table => new
                {
                    release_number = table.Column<int>(type: "integer", nullable: false),
                    official_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    source_count = table.Column<int>(type: "integer", nullable: false),
                    last_captured_on = table.Column<DateOnly>(type: "date", nullable: true),
                    published_statements = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_release_official_coverage", x => new { x.release_number, x.official_id });
                    table.CheckConstraint("ck_release_official_coverage_counts", "source_count >= 0 AND published_statements >= 0");
                    table.CheckConstraint("ck_release_official_coverage_no_source", "status <> 'NoSource' OR source_count = 0 AND last_captured_on IS NULL");
                    table.CheckConstraint("ck_release_official_coverage_official_id", "length(btrim(official_id)) > 0");
                    table.CheckConstraint("ck_release_official_coverage_status", "status IN ('Active', 'Degraded', 'Unavailable', 'NoSource')");
                    table.ForeignKey(
                        name: "FK_release_official_coverage_publication_releases_release_numb~",
                        column: x => x.release_number,
                        principalTable: "publication_releases",
                        principalColumn: "release_number",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("GRANT SELECT (release_number, official_id, status, source_count, last_captured_on, published_statements) ON release_official_coverage TO civic_lens_public_owner;");
            migrationBuilder.Sql(CreateCoverageViewSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS public_api.official_coverage;");

            migrationBuilder.DropTable(
                name: "release_official_coverage");
        }

        private const string CreateCoverageViewSql = """
            CREATE VIEW public_api.official_coverage WITH (security_barrier = true) AS
            SELECT c.release_number, c.official_id, c.status, c.source_count, c.last_captured_on, c.published_statements
              FROM public.release_official_coverage c
              JOIN public.publication_releases r ON r.release_number = c.release_number
             WHERE r.is_active;
            ALTER VIEW public_api.official_coverage OWNER TO civic_lens_public_owner;
            GRANT SELECT ON public_api.official_coverage TO civic_lens_public;
            """;
    }
}
