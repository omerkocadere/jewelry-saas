using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioJobConfiguration : IEntityTypeConfiguration<AiStudioJob>
{
    public void Configure(EntityTypeBuilder<AiStudioJob> builder)
    {
        builder.Property(j => j.SourceImageKey).HasMaxLength(512).IsRequired();
        builder.Property(j => j.FailureReason).HasMaxLength(1024);
        // Per-variation prompts live on each AiStudioAsset now, so the job has no single ComposedPrompt.
        // Optional free-text direction the jeweler can type in the advanced flow.
        builder.Property(j => j.UserDirection).HasMaxLength(500);
        // Iterate-edit: the one instruction of an Edit-kind job. Same length as UserDirection — one clause,
        // not an essay, since only one change is allowed per job.
        builder.Property(j => j.EditInstruction).HasMaxLength(500);

        // SQL Server rowversion for optimistic concurrency. Makes the first status SaveChanges the real
        // claim of a Queued job, so Hangfire's at-least-once redelivery can't double-charge or double-render
        // it — the losing worker's write throws DbUpdateConcurrencyException and gives up. See AiStudioJob.RowVersion.
        builder.Property(j => j.RowVersion).IsRowVersion();

        // No index on Status: jobs go to the background runner by Id through the durable Hangfire queue
        // (CreateAiStudioJobCommand enqueues job.Id, the runner reloads by Id), and the Status check happens
        // in memory on that loaded row, not as a query filter. Add a Status index only if a real
        // cross-tenant "scan Queued jobs" sweep is added later (e.g. a recovery pass).

        // Only the delete behavior is set here; the relationship and its SceneFamilyId FK are found by
        // convention. Override the default Cascade with Restrict so a scene in use can't be hard-deleted
        // (scenes are soft-deactivated via IsActive, never removed). The Job→Assets relationship stays fully
        // conventional: bidirectional navigations + required JobId FK already default to Cascade, which is right.
        builder.HasOne(j => j.SceneFamily).WithMany().OnDelete(DeleteBehavior.Restrict);
    }
}
