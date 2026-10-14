using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.CurrentAccounts;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CurrentAccountEntryConfiguration : IEntityTypeConfiguration<CurrentAccountEntry>
{
    public void Configure(EntityTypeBuilder<CurrentAccountEntry> builder)
    {
        builder.Property(e => e.Description).HasMaxLength(500);
        builder.Property(e => e.ActorFullName).HasMaxLength(200);

        // The lira value a hand-posted collection or payment was judged against (identification). Null on the rest.
        builder.Property(e => e.IdentificationAmountTry).HasPrecision(18, 2);
        builder
            .HasOne<IdentityVerification>()
            .WithMany()
            .HasForeignKey(e => e.IdentityVerificationId)
            .OnDelete(DeleteBehavior.Restrict);

        // A statement is "this account, this unit, this date range, in order" — the one query this
        // table exists to serve.
        builder.HasIndex(e => new
        {
            e.CurrentAccountId,
            e.Unit,
            e.OccurredAt,
        });

        // Cancelling a fiş has to find the entries it produced, to reverse them. Led by the source rather
        // than the tenant: the tenant filter is an OR that also admits a SuperAdmin, so a leading TenantId
        // is never sought on — measured, that shape was a scan of the whole index.
        builder.HasIndex(e => new { e.SourceKind, e.SourceId }).HasFilter("[SourceId] IS NOT NULL");

        // "Was anything ever settled through this drawer?" — one of the questions VaultHistory asks before
        // a drawer may be deleted, and asks of every row the vault list draws. Without this it was the one
        // of them answered by reading the ledger. An entry that moved through no drawer — a correction,
        // an opening balance — is not what is looked for, and is left out of the index.
        builder.HasIndex(e => e.VaultId).HasFilter("[VaultId] IS NOT NULL");
    }
}
