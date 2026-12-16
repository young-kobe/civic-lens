using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicLens.Infrastructure.Publication.Persistence;

internal sealed class ReleaseBillFateCountRowConfiguration : IEntityTypeConfiguration<ReleaseBillFateCountRow>
{
    public void Configure(EntityTypeBuilder<ReleaseBillFateCountRow> builder)
    {
        builder.ToTable("release_bill_fate_counts", table =>
        {
            table.HasCheckConstraint("ck_release_bill_fate_counts_origin_chamber", EnumChecks.InList("origin_chamber", Enum.GetNames<PublishedChamber>()));
            table.HasCheckConstraint("ck_release_bill_fate_counts_counts", "passed_chamber >= 0 AND unknown_stage >= 0 AND passed_chamber + unknown_stage <= bills");
        });
        builder.HasKey(row => new { row.ReleaseNumber, row.Congress, row.OriginChamber });
        builder.Property(row => row.ReleaseNumber).HasColumnName("release_number");
        builder.Property(row => row.Congress).HasColumnName("congress");
        builder.Property(row => row.OriginChamber).HasColumnName("origin_chamber").HasConversion<string>().HasMaxLength(16);
        builder.Property(row => row.Bills).HasColumnName("bills");
        builder.Property(row => row.PassedChamber).HasColumnName("passed_chamber");
        builder.Property(row => row.UnknownStage).HasColumnName("unknown_stage");
        builder.HasOne<ReleaseBillCountRow>().WithMany()
            .HasForeignKey(row => new { row.ReleaseNumber, row.Congress }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_release_bill_fate_counts_header");
    }
}
