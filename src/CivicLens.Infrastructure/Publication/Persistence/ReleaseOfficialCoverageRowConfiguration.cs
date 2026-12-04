using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicLens.Infrastructure.Publication.Persistence;

internal sealed class ReleaseOfficialCoverageRowConfiguration : IEntityTypeConfiguration<ReleaseOfficialCoverageRow>
{
    public void Configure(EntityTypeBuilder<ReleaseOfficialCoverageRow> builder)
    {
        builder.ToTable("release_official_coverage", table =>
        {
            table.HasCheckConstraint("ck_release_official_coverage_official_id", "length(btrim(official_id)) > 0");
            table.HasCheckConstraint("ck_release_official_coverage_status",
                EnumChecks.InList("status", Enum.GetNames<PublishedSourceCoverageStatus>()));
            table.HasCheckConstraint("ck_release_official_coverage_counts", "source_count >= 0 AND published_statements >= 0");
            table.HasCheckConstraint("ck_release_official_coverage_no_source",
                "status <> 'NoSource' OR source_count = 0 AND last_captured_on IS NULL");
        });
        builder.HasKey(row => new { row.ReleaseNumber, row.OfficialId });
        builder.Property(row => row.ReleaseNumber).HasColumnName("release_number");
        builder.Property(row => row.OfficialId).HasColumnName("official_id").HasMaxLength(256).IsRequired();
        builder.Property(row => row.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(row => row.SourceCount).HasColumnName("source_count");
        builder.Property(row => row.LastCapturedOn).HasColumnName("last_captured_on");
        builder.Property(row => row.PublishedStatements).HasColumnName("published_statements");
        builder.HasOne<PublicationReleaseRow>().WithMany().HasForeignKey(row => row.ReleaseNumber).OnDelete(DeleteBehavior.Restrict);
    }
}
