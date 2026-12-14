using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicLens.Infrastructure.Collection.Migrations
{
    /// <inheritdoc />
    public partial class BillHistoryFurthestStage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "furthest_stage",
                table: "published_bill_histories",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_published_bill_histories_furthest_stage",
                table: "published_bill_histories",
                sql: "furthest_stage IN ('Introduced', 'PassedOneChamber', 'PassedBothChambers', 'BecameLaw')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_published_bill_histories_furthest_stage",
                table: "published_bill_histories");

            migrationBuilder.DropColumn(
                name: "furthest_stage",
                table: "published_bill_histories");
        }
    }
}
