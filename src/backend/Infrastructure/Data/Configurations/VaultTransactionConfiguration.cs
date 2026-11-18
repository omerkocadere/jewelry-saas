using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class VaultTransactionConfiguration : IEntityTypeConfiguration<VaultTransaction>
{
    /// <summary>The unique index that keeps a source to one header per drawer; see <c>LostTransactionOpen</c>.</summary>
    public const string OneHeaderPerSource = "IX_VaultTransactions_VaultId_SourceKind_SourceId";

    public void Configure(EntityTypeBuilder<VaultTransaction> builder)
    {
        // A hand-typed transaction has no source and every other one has one. A header breaking the
        // pair would escape the unique index below — which only sees headers with a source — and could
        // be opened twice for one fiş; the factory refuses it, and this keeps anything else from
        // writing it either.
        builder.ToTable(table =>
            table.HasCheckConstraint(
                "CK_VaultTransactions_ManualHasNoSource",
                $"([SourceKind] = {(int)VaultSourceKind.Manual} AND [SourceId] IS NULL)"
                    + $" OR ([SourceKind] <> {(int)VaultSourceKind.Manual} AND [SourceId] IS NOT NULL)"
            )
        );

        // One header per drawer and source. VaultPosting looks it up here before it opens one, and the
        // index is what stops two writers racing to open the same one — the second save fails rather
        // than splitting a transaction in two, and the context turns that failure into the conflict the
        // handlers already answer. Named, because that is how the failure is recognised.
        builder
            .HasIndex(t => new
            {
                t.VaultId,
                t.SourceKind,
                t.SourceId,
            })
            .IsUnique()
            .HasFilter("[SourceId] IS NOT NULL")
            .HasDatabaseName(OneHeaderPerSource);

        // A drawer's history, a page at a time — the read this table exists to serve. The page is a
        // range of this key read in either direction and stopped after one page, whatever the drawer's
        // age; the count is the same range, on rows this narrow. The includes are what the page selects
        // and what the tenant filter reads, so neither leaves the index.
        builder
            .HasIndex(t => new
            {
                t.VaultId,
                t.OccurredAt,
                t.Id,
            })
            .IncludeProperties(t => new
            {
                t.SourceKind,
                t.SourceId,
                t.TenantId,
            });

        // A source's transactions on every drawer it touched — cancelling a fiş reverses each of them.
        // Led by the source rather than the tenant: measured when the tenant filter was an OR that also
        // admitted a SuperAdmin, a leading TenantId was a scan of the index. The filter is one equality now,
        // and a source still seeks.
        builder.HasIndex(t => new { t.SourceKind, t.SourceId }).HasFilter("[SourceId] IS NOT NULL");

        // A line's drawer is its transaction's drawer. The foreign key covers both columns, so the
        // database refuses a movement that moved one drawer's balance while listed under another's
        // history; the (Id, VaultId) pair becomes an alternate key for it to point at. It holds the tenant through the
        // drawer: the movement and the transaction are each held to that drawer's tenant by the pair.
        builder
            .HasMany(t => t.Movements)
            .WithOne(m => m.Transaction)
            .HasForeignKey(m => new { m.VaultTransactionId, m.VaultId })
            .HasPrincipalKey(t => new { t.Id, t.VaultId })
            // Ledger rows: neither a transaction nor its lines are ever deleted.
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(t => new { t.TenantId, t.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            // A drawer is closed, never deleted out from under the transactions that explain where its
            // contents went.
            .OnDelete(DeleteBehavior.Restrict);
    }
}
