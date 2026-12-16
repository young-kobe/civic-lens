using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLens.Infrastructure.Collection.Migrations
{
    /// <summary>
    /// Adds <c>release_bill_fate_counts</c>, the bills of each Congress and chamber of origin that passed a chamber, which the publish writes once for each release, and its view.
    /// <c>PublicApiGrants</c> grants the columns to the view owner. <c>releases counts backfill</c> fills the releases that earlier publishes wrote.
    /// </summary>
    public partial class ReleaseBillFateCounts : Migration
    {
        private const string UpSql = """
            CREATE VIEW public_api.release_bill_fate_counts WITH (security_barrier = true) AS
            SELECT c.release_number, c.congress, c.origin_chamber, c.bills, c.passed_chamber, c.unknown_stage
              FROM public.release_bill_fate_counts c
              JOIN public.publication_releases r ON r.release_number = c.release_number
             WHERE r.is_active;

            ALTER VIEW public_api.release_bill_fate_counts OWNER TO civic_lens_public_owner;
            """;

        private const string DownSql = """
            DROP VIEW public_api.release_bill_fate_counts;
            REVOKE SELECT (release_number, congress, origin_chamber, bills, passed_chamber, unknown_stage)
                ON release_bill_fate_counts FROM civic_lens_public_owner;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "release_bill_fate_counts",
                columns: table => new
                {
                    release_number = table.Column<int>(type: "integer", nullable: false),
                    congress = table.Column<int>(type: "integer", nullable: false),
                    origin_chamber = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    bills = table.Column<int>(type: "integer", nullable: false),
                    passed_chamber = table.Column<int>(type: "integer", nullable: false),
                    unknown_stage = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_release_bill_fate_counts", x => new { x.release_number, x.congress, x.origin_chamber });
                    table.CheckConstraint("ck_release_bill_fate_counts_counts", "passed_chamber >= 0 AND unknown_stage >= 0 AND passed_chamber + unknown_stage <= bills");
                    table.CheckConstraint("ck_release_bill_fate_counts_origin_chamber", "origin_chamber IN ('House', 'Senate')");
                    table.ForeignKey(
                        name: "fk_release_bill_fate_counts_header",
                        columns: x => new { x.release_number, x.congress },
                        principalTable: "release_bill_counts",
                        principalColumns: new[] { "release_number", "congress" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(UpSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DownSql);

            migrationBuilder.DropTable(
                name: "release_bill_fate_counts");
        }
    }
}
