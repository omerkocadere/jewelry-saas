using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class OrderProductKindConfiguration : IEntityTypeConfiguration<OrderProductKind>
{
    public void Configure(EntityTypeBuilder<OrderProductKind> builder)
    {
        builder.Property(k => k.Name).HasMaxLength(OrderProductKind.NameMaxLength);
        builder.HasIndex(k => new { k.TenantId, k.Name }).IsUnique();

        // Its groups and catalogue products carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(k => new { k.TenantId, k.Id });
    }
}
