using CivicLens.Application.Relationships;
using CivicLens.Infrastructure.Analysis.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CivicLens.Infrastructure.Relationships.Persistence;

internal sealed class RelationshipAnalysisRunRowConfiguration : IEntityTypeConfiguration<RelationshipAnalysisRunRow>
{
    public void Configure(EntityTypeBuilder<RelationshipAnalysisRunRow> builder)
    {
        AnalysisTableConfiguration.ConfigureRun(builder, "relationship_analysis_runs", nameof(RelationshipAnalysisRunRow.PairId),
            "pair_id", table =>
            {
                table.HasCheckConstraint("ck_relationship_analysis_runs_ids",
                    "run_id ~ '^[0-9a-f]{32}$' AND input_hash ~ '^[0-9a-f]{64}$' AND (previous_run_id IS NULL OR previous_run_id ~ '^[0-9a-f]{32}$')");
                table.HasCheckConstraint("ck_relationship_analysis_runs_reason",
                    $"reason IS NULL OR reason IN ('{RelationshipDraftErrorCodes.Unchanged}','{RelationshipDraftErrorCodes.NoRelationship}','{RelationshipDraftErrorCodes.NoLongerMatches}','{RelationshipDraftErrorCodes.TargetRecited}')");
                table.HasCheckConstraint("ck_relationship_analysis_runs_outcome",
                    "outcome IN ('Drafted','DraftDiscarded','CitationRejected','OutputRejected','Refused','OutputLimitReached','UnexpectedStop','RateLimited','ProviderUnavailable','AuthenticationFailed','ProviderRejected','ConnectionFailed','BillingFailed','ModelNotFound','ProcessingFailed','InvalidResponse','Interrupted','Bypassed')");
                table.HasCheckConstraint("ck_relationship_analysis_runs_pilot_context",
                    "(candidate_set_digest IS NULL OR candidate_set_digest ~ '^[0-9a-f]{64}$') AND (retrieval_method_version IS NULL OR btrim(retrieval_method_version) <> '' AND length(retrieval_method_version) <= 64)");
            });
        builder.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(32);
        builder.Property(row => row.CandidateSetDigest).HasColumnName("candidate_set_digest").HasMaxLength(64);
        builder.Property(row => row.RetrievalMethodVersion).HasColumnName("retrieval_method_version").HasMaxLength(RelationshipPilotRunContext.MaximumMethodVersionLength);
        builder.Property(row => row.AsOfUtcTicks).HasColumnName("as_of_utc_ticks");
        builder.HasOne<RelationshipAnalysisRow>().WithMany()
            .HasForeignKey(row => new { row.PairId, row.Task }).OnDelete(DeleteBehavior.Restrict);
    }
}
