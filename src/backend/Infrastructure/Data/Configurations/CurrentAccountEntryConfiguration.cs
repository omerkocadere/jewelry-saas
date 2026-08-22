using KuyumSmart.Domain.CurrentAccounts;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CurrentAccountEntryConfiguration : IEntityTypeConfiguration<CurrentAccountEntry>
{
    public void Configure(EntityTypeBuilder<CurrentAccountEntry> builder)
    {
        builder.Property(e => e.Amount).HasPrecision(18, 2);
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.ActorFullName).HasMaxLength(200);

        // A statement is "this account, this unit, this date range, in order" — the one query this
        // table exists to serve.
        builder.HasIndex(e => new { e.CurrentAccountId, e.Unit, e.OccurredAt });

        // Opening a sale document has to find the entries it produced, to reverse them on cancel.
        builder.HasIndex(e => new { e.TenantId, e.SourceKind, e.SourceId }).HasFilter("[SourceId] IS NOT NULL");
    }
}
