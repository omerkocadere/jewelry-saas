using KuyumSmart.Domain.Banking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class CardCommissionRateConfiguration : IEntityTypeConfiguration<CardCommissionRate>
{
    public void Configure(EntityTypeBuilder<CardCommissionRate> builder)
    {
        // One rate per instalment count per terminal — the row IS the configuration, so its key is
        // what it configures. Also the index the counter reads the whole sheet by.
        builder.HasIndex(r => new { r.TenantId, r.BankAccountId, r.Instalments }).IsUnique();

        // Same precision as SaleDocumentTender.CommissionRate, which this pre-fills. A sheet that
        // could hold a rate the tender column then rounded would pre-fill a number the fiş disagrees
        // with.
        builder.Property(r => r.Rate).HasPrecision(6, 2);

        // Cascade, unlike the tender's Restrict. A tender is a record of something that happened and
        // must keep naming the account forever; a rate sheet is a setting for an account that no
        // longer exists, and leaving it behind would resurrect itself under a reused id.
        builder
            .HasOne<BankAccount>()
            .WithMany()
            .HasForeignKey(r => r.BankAccountId)
            .OnDelete(DeleteBehavior.Cascade);

        // NOTE: the standalone TenantId index is added automatically by EntityIndexConventions.
    }
}
