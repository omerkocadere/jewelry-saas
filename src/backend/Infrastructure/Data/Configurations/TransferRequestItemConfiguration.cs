using KuyumSmart.Domain.Transfers;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TransferRequestItemConfiguration : IEntityTypeConfiguration<TransferRequestItem>
{
    public void Configure(EntityTypeBuilder<TransferRequestItem> builder)
    {
        builder.Property(x => x.ProductCode).HasMaxLength(50);

        // No explicit index on TransferRequestId — EF auto-creates an index for FK columns.
    }
}
