using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>The tenant's cancel reasons: a name its orders are held to by id, and a switch that retires it.</summary>
public sealed class OrderCancelReasonConfiguration : IEntityTypeConfiguration<OrderCancelReason>
{
    public void Configure(EntityTypeBuilder<OrderCancelReason> builder) => OrderChoiceMapping.Map(builder);
}

/// <summary>The tenant's payment notes: the same shape as the cancel reasons, a list of its own.</summary>
public sealed class OrderPaymentNoteConfiguration : IEntityTypeConfiguration<OrderPaymentNote>
{
    public void Configure(EntityTypeBuilder<OrderPaymentNote> builder) => OrderChoiceMapping.Map(builder);
}

internal static class OrderChoiceMapping
{
    public static void Map<T>(EntityTypeBuilder<T> builder)
        where T : OrderChoice
    {
        builder.Property(c => c.Name).HasMaxLength(OrderChoice.NameMaxLength);

        // One name once in a list, a retired one included: the database's case-insensitive collation holds "Ödeme gelmedi"
        // and "ödeme gelmedi" to one entry, and the filters, which pick an entry by its name, never meet two.
        builder.HasIndex(c => new { c.TenantId, c.Name }).IsUnique();

        // The orders holding it carry this tenant and are held to it by the pair.
        builder.HasAlternateKey(c => new { c.TenantId, c.Id });
    }
}
