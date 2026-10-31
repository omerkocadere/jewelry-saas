using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Vaults;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CardCommissionRateConfiguration : IEntityTypeConfiguration<CardCommissionRate>
{
    public void Configure(EntityTypeBuilder<CardCommissionRate> builder)
    {
        // One rate per instalment count per terminal — the row IS the configuration, so its key is
        // what it configures. Also the index the counter reads the whole sheet by.
        builder
            .HasIndex(r => new
            {
                r.TenantId,
                r.VaultId,
                r.Instalments,
            })
            .IsUnique();

        // Same precision as SaleDocumentTender.CommissionRate, which this pre-fills. A sheet that
        // could hold a rate the tender column then rounded would pre-fill a number the fiş disagrees
        // with.
        builder.Property(r => r.Rate).HasPrecision(6, 2);

        // Cascade, unlike the tender's Restrict — but it describes the hard delete this table will
        // almost never see. Vault is FullAuditableEntity, so removing one is turned into
        // `IsDeleted = true` by the soft-delete interceptor and no database cascade runs: the sheet
        // stays, and that is the outcome to want. A soft-deleted account can be restored from the
        // recycle bin, and an account that came back without its rates would quietly quote the
        // counter a spread nobody chose. The sheet is invisible meanwhile — GetCardCommissionsQuery
        // lists active accounts only — so it costs nothing while the account is gone.
        //
        // The cascade is therefore what happens if the row is ever truly purged, which is the one
        // case where keeping a sheet for an id nobody holds would be wrong.
        builder
            .HasOne<Vault>()
            .WithMany()
            .HasForeignKey(r => new { r.TenantId, r.VaultId })
            .HasPrincipalKey(v => new { v.TenantId, v.Id })
            .OnDelete(DeleteBehavior.Cascade);

        // NOTE: no standalone TenantId index. EntityIndexConventions skips it when a non-filtered
        // composite already leads with TenantId, which the unique index above does — it serves a bare
        // WHERE TenantId = @t as a left prefix, so a second index would be write cost for no read.
    }
}
