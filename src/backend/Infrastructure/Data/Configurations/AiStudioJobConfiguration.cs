using KuyumSmart.Domain.AiStudio.Studio;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public class AiStudioJobConfiguration : IEntityTypeConfiguration<AiStudioJob>
{
    public void Configure(EntityTypeBuilder<AiStudioJob> builder)
    {
        builder.Property(j => j.SourceImageKey).HasMaxLength(512).IsRequired();
        builder.Property(j => j.FailureReason).HasMaxLength(1024);

        // 100 is generous for an Error.Code ("AiStudio.Render.ProviderOutcomeMismatch" is the longest at 39).
        // Not an enum column: codes are declared across the Domain's *Errors classes and adding one must not
        // require a migration.
        builder.Property(j => j.FailureCode).HasMaxLength(100);
        // Credits charged at render start (recorded for audit; refunds read the ledger, not this). Decimal so a
        // premium job's 1.5-credit charge is stored exactly.
        builder.Property(j => j.CreditsCharged).HasPrecision(9, 2);
        // What the vendor billed us for the same job. Wider than CreditsCharged on purpose: our credits are
        // single digits, a vendor's own unit is its own scale (kie bills 10/20 per upscale) and a future vendor
        // may price in something finer still.
        builder.Property(j => j.VendorCredits).HasPrecision(12, 4);
        // The creative direction (spec §4) this job renders against — stable key, not an FK (see
        // AiStudioJob.CreativeDirectionKey), so a later direction rename/removal never breaks job history.
        builder.Property(j => j.CreativeDirectionKey).HasMaxLength(64).IsRequired();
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

        // The recovery pass this table's earlier "add an index if a sweep is ever added" note anticipated:
        // AiStudioJobSweeper scans cross-tenant for unfinished jobs past their AiStudioJob budget, which is the
        // only query that filters on Status rather than loading by Id.
        //
        // Filtered rather than a plain index on Status, because the interesting rows are the rare ones: this
        // table only grows (jobs are never pruned) while unfinished is a transient state, so the filter keeps
        // the index at roughly the number of renders in flight — a handful — no matter how large the table gets.
        // The sweep becomes a seek over that instead of a scan over every job ever rendered.
        //
        // Literals, not enum names, because HasFilter emits raw SQL: 4 = Completed, 5 = Failed. Everything else
        // (including AwaitingSource = 6, whose value is higher despite preceding Queued in the lifecycle) is
        // unfinished and belongs in the index — the same "not terminal" definition the sweeper and the runner's
        // guard use, so a future processing status is covered without touching this filter.
        //
        // Status is INCLUDEd, and that is not optional: the sweep charges a Queued job a different budget than a
        // claimed one (AiStudioJob.PastBudget), so its predicate is a CASE over Status and every candidate row
        // has to be read to evaluate it. Without Status in the index that read is a lookup into the base table
        // per row, which the optimizer priced above just scanning it — verified on production, the plan came back
        // a full Clustered Index Scan and the index went unused. Included, the filtered index carries everything
        // the query touches (Created, Status, and Id from the clustered key) over only the unfinished rows.
        builder
            .HasIndex(j => j.Created)
            .IncludeProperties(j => j.Status)
            .HasFilter("[Status] <> 4 AND [Status] <> 5");

        // A job's assets carry its tenant and are held to it by the pair; they go with the job (Cascade).
        builder.HasAlternateKey(j => new { j.TenantId, j.Id });
        builder
            .HasMany(j => j.Assets)
            .WithOne(a => a.Job)
            .HasForeignKey(a => new { a.TenantId, a.JobId })
            .HasPrincipalKey(j => new { j.TenantId, j.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
