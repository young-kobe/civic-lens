using CivicLens.Publication.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicLens.Infrastructure.Publication.Persistence;

internal sealed class WithdrawalTombstoneRowConfiguration : IEntityTypeConfiguration<WithdrawalTombstoneRow>
{
    public void Configure(EntityTypeBuilder<WithdrawalTombstoneRow> builder)
    {
        builder.ToTable("withdrawal_tombstones", table =>
        {
            table.HasCheckConstraint("ck_withdrawal_tombstones_revision", "withdrawn_revision_number >= 1");
            table.HasCheckConstraint("ck_withdrawal_tombstones_first_release", "first_withdrawn_release >= 1");
            table.HasCheckConstraint("ck_withdrawal_tombstones_note", $"char_length(note) BETWEEN 1 AND {PublishedCorrection.MaximumNoteLength} AND btrim(note) <> ''");
        });
        builder.HasKey(row => new { row.Kind, row.RecordId, row.WithdrawnRevisionNumber });
        builder.Property(row => row.Kind).HasColumnName("kind").HasMaxLength(32).IsRequired();
        builder.Property(row => row.RecordId).HasColumnName("record_id").HasMaxLength(64).IsRequired();
        builder.Property(row => row.WithdrawnRevisionNumber).HasColumnName("withdrawn_revision_number").IsRequired();
        builder.Property(row => row.FirstWithdrawnRelease).HasColumnName("first_withdrawn_release").IsRequired();
        builder.Property(row => row.WithdrawnAtUtcTicks).HasColumnName("withdrawn_at_utc_ticks").IsRequired();
        builder.Property(row => row.Note).HasColumnName("note").IsRequired();
        builder.HasOne<PublishedRecordRow>().WithMany().HasForeignKey(row => new { row.Kind, row.RecordId }).OnDelete(DeleteBehavior.Restrict);
    }
}
