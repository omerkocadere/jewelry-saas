using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioJobConfiguration : IEntityTypeConfiguration<AiStudioJob>
{
    public void Configure(EntityTypeBuilder<AiStudioJob> builder)
    {
        builder.Property(j => j.SourceImageKey).HasMaxLength(512).IsRequired();
        builder.Property(j => j.FailureReason).HasMaxLength(1024);
        // Per-variation prompts now live on each AiStudioAsset (the composer makes every variation distinct);
        // the job no longer carries a single ComposedPrompt.
        // Optional free-text creative direction the jeweler can type in the advanced flow.
        builder.Property(j => j.UserDirection).HasMaxLength(500);
        // Iterate-edit: the single instruction of an Edit-kind job — same budget as UserDirection (one clause,
        // not an essay; the anti-drift contract is ONE change per job).
        builder.Property(j => j.EditInstruction).HasMaxLength(500);

        // No index on Status: jobs are dispatched to the background runner by Id through the durable Hangfire
        // queue (CreateAiStudioJobCommand enqueues job.Id; the runner reloads by Id), and the runner's own
        // Status check happens in memory on that loaded row — no query filters by Status. Add a {Status} index
        // only if a real cross-tenant "scan Queued jobs" sweep is introduced (e.g. an S5 recovery pass).

        // Only the non-default delete behavior is configured; the relationship and its SceneFamilyId FK are
        // discovered by convention. Override the convention default (Cascade, for a required FK) with Restrict
        // so a scene in use can't be hard-deleted (scenes are soft-deactivated via IsActive, never removed).
        // The Job→Assets relationship is left fully conventional: bidirectional navigations + required JobId FK
        // already default to Cascade, which is exactly what we want.
        builder.HasOne(j => j.SceneFamily).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
