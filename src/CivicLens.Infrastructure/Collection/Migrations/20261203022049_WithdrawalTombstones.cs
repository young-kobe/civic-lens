using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLens.Infrastructure.Collection.Migrations
{
    /// <inheritdoc />
    public partial class WithdrawalTombstones : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "withdrawal_tombstones",
                columns: table => new
                {
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    record_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    withdrawn_revision_number = table.Column<int>(type: "integer", nullable: false),
                    first_withdrawn_release = table.Column<int>(type: "integer", nullable: false),
                    withdrawn_at_utc_ticks = table.Column<long>(type: "bigint", nullable: false),
                    note = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_withdrawal_tombstones", x => new { x.kind, x.record_id, x.withdrawn_revision_number });
                    table.CheckConstraint("ck_withdrawal_tombstones_first_release", "first_withdrawn_release >= 1");
                    table.CheckConstraint("ck_withdrawal_tombstones_note", "char_length(note) BETWEEN 1 AND 500 AND btrim(note) <> ''");
                    table.CheckConstraint("ck_withdrawal_tombstones_revision", "withdrawn_revision_number >= 1");
                    table.CheckConstraint("ck_withdrawal_tombstones_withdrawn_at_utc_ticks", "withdrawn_at_utc_ticks BETWEEN 0 AND 3155378975999999999");
                    table.ForeignKey(
                        name: "FK_withdrawal_tombstones_published_records_kind_record_id",
                        columns: x => new { x.kind, x.record_id },
                        principalTable: "published_records",
                        principalColumns: new[] { "kind", "record_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql(BackfillTombstonesSql);
            migrationBuilder.Sql("GRANT SELECT (kind, record_id, withdrawn_revision_number, first_withdrawn_release, withdrawn_at_utc_ticks, note) ON withdrawal_tombstones TO civic_lens_public_owner;");
            migrationBuilder.Sql(ViewsWithTombstonesSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PreviousViewsSql);

            migrationBuilder.DropTable(
                name: "withdrawal_tombstones");
        }

        private const string BackfillTombstonesSql = """
            INSERT INTO withdrawal_tombstones (kind, record_id, withdrawn_revision_number, first_withdrawn_release, withdrawn_at_utc_ticks, note)
            SELECT DISTINCT ON (kind, record_id, withdrawn_revision_number)
                   kind, record_id, withdrawn_revision_number, first_release, withdrawn_at_utc_ticks, note
              FROM publication_withdrawals
             ORDER BY kind, record_id, withdrawn_revision_number, first_release ASC
            ON CONFLICT DO NOTHING;
            """;

        private const string ViewsWithTombstonesSql = """
            CREATE OR REPLACE VIEW public_api.active_records WITH (security_barrier = true) AS
            SELECT s.kind, s.record_id, s.revision_number, r.release_number, r.published_at_utc_ticks
              FROM public.publication_releases r
              JOIN public.publication_record_states s
                ON s.first_release <= r.release_number AND (s.last_release IS NULL OR s.last_release >= r.release_number)
             WHERE r.is_active
               AND NOT EXISTS (
                     SELECT 1
                       FROM public.withdrawal_tombstones t
                      WHERE t.kind = s.kind
                        AND t.record_id = s.record_id
                        AND s.revision_number <= t.withdrawn_revision_number);
            ALTER VIEW public_api.active_records OWNER TO civic_lens_public_owner;

            CREATE OR REPLACE VIEW public_api.withdrawals WITH (security_barrier = true) AS
            SELECT r.release_number, w.kind, w.record_id, w.withdrawn_revision_number,
                   p.first_published_at_utc_ticks, w.withdrawn_at_utc_ticks, w.note, w.first_release
              FROM public.publication_releases r
              JOIN public.publication_withdrawals w
                ON w.first_release <= r.release_number AND (w.last_release IS NULL OR w.last_release >= r.release_number)
              JOIN public.published_records p ON p.kind = w.kind AND p.record_id = w.record_id
             WHERE r.is_active
            UNION ALL
            SELECT r.release_number, t.kind, t.record_id, t.withdrawn_revision_number,
                   p.first_published_at_utc_ticks, t.withdrawn_at_utc_ticks, t.note, t.first_withdrawn_release AS first_release
              FROM public.publication_releases r
              JOIN (
                   SELECT DISTINCT ON (wt.kind, wt.record_id)
                          wt.kind, wt.record_id, wt.withdrawn_revision_number, wt.first_withdrawn_release, wt.withdrawn_at_utc_ticks, wt.note
                     FROM public.withdrawal_tombstones wt
                    ORDER BY wt.kind, wt.record_id, wt.withdrawn_revision_number DESC) t ON TRUE
              JOIN public.published_records p ON p.kind = t.kind AND p.record_id = t.record_id
             WHERE r.is_active
               AND NOT EXISTS (
                     SELECT 1
                       FROM public.publication_withdrawals w
                      WHERE w.kind = t.kind
                        AND w.record_id = t.record_id
                        AND w.first_release <= r.release_number
                        AND (w.last_release IS NULL OR w.last_release >= r.release_number))
               AND NOT EXISTS (
                     SELECT 1
                       FROM public.publication_record_states s
                      WHERE s.kind = t.kind
                        AND s.record_id = t.record_id
                        AND s.first_release <= r.release_number
                        AND (s.last_release IS NULL OR s.last_release >= r.release_number)
                        AND s.revision_number > t.withdrawn_revision_number);
            ALTER VIEW public_api.withdrawals OWNER TO civic_lens_public_owner;

            CREATE OR REPLACE VIEW public_api.withdrawal_corrections WITH (security_barrier = true) AS
            SELECT w.release_number, c.kind, c.record_id, c.first_release, c."position",
                   c.replaced_revision_number, c.published_at_utc_ticks, c.note, c.text_rewrite
              FROM public_api.withdrawals w
              JOIN public.publication_withdrawal_corrections c
                ON c.kind = w.kind AND c.record_id = w.record_id AND c.first_release = w.first_release;
            ALTER VIEW public_api.withdrawal_corrections OWNER TO civic_lens_public_owner;

            CREATE VIEW public_api.withdrawal_tombstones WITH (security_barrier = true) AS
            SELECT t.kind, t.record_id, t.withdrawn_revision_number
              FROM public.withdrawal_tombstones t;
            ALTER VIEW public_api.withdrawal_tombstones OWNER TO civic_lens_public_owner;
            """;

        private const string PreviousViewsSql = """
            DROP VIEW IF EXISTS public_api.withdrawal_tombstones;

            CREATE OR REPLACE VIEW public_api.withdrawal_corrections WITH (security_barrier = true) AS
            SELECT r.release_number, c.kind, c.record_id, c.first_release, c."position",
                   c.replaced_revision_number, c.published_at_utc_ticks, c.note, c.text_rewrite
              FROM public.publication_releases r
              JOIN public.publication_withdrawals w
                ON w.first_release <= r.release_number AND (w.last_release IS NULL OR w.last_release >= r.release_number)
              JOIN public.publication_withdrawal_corrections c
                ON c.kind = w.kind AND c.record_id = w.record_id AND c.first_release = w.first_release
             WHERE r.is_active;
            ALTER VIEW public_api.withdrawal_corrections OWNER TO civic_lens_public_owner;

            CREATE OR REPLACE VIEW public_api.withdrawals WITH (security_barrier = true) AS
            SELECT r.release_number, w.kind, w.record_id, w.withdrawn_revision_number,
                   p.first_published_at_utc_ticks, w.withdrawn_at_utc_ticks, w.note, w.first_release
              FROM public.publication_releases r
              JOIN public.publication_withdrawals w
                ON w.first_release <= r.release_number AND (w.last_release IS NULL OR w.last_release >= r.release_number)
              JOIN public.published_records p ON p.kind = w.kind AND p.record_id = w.record_id
             WHERE r.is_active;
            ALTER VIEW public_api.withdrawals OWNER TO civic_lens_public_owner;

            CREATE OR REPLACE VIEW public_api.active_records WITH (security_barrier = true) AS
            SELECT s.kind, s.record_id, s.revision_number, r.release_number, r.published_at_utc_ticks
              FROM public.publication_releases r
              JOIN public.publication_record_states s
                ON s.first_release <= r.release_number AND (s.last_release IS NULL OR s.last_release >= r.release_number)
             WHERE r.is_active;
            ALTER VIEW public_api.active_records OWNER TO civic_lens_public_owner;
            """;
    }
}
