using KuyumSmart.Domain.OrderTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TrackedOrderLineConfiguration : IEntityTypeConfiguration<TrackedOrderLine>
{
    public void Configure(EntityTypeBuilder<TrackedOrderLine> builder)
    {
        builder.ToTable("TrackedOrderLines");

        builder.Property(l => l.ProductName).HasMaxLength(TrackedOrderLine.NameMaxLength);
        builder.Property(l => l.ExternalProductId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(l => l.ExternalLineId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(l => l.ImageId).HasMaxLength(TrackedOrder.ExternalIdMaxLength);
        builder.Property(l => l.UnitPrice).HasPrecision(18, 2);
        builder.Property(l => l.Personalization).HasMaxLength(TrackedOrderLine.PersonalizationMaxLength);
        builder.Property(l => l.Figure).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        builder.Property(l => l.ChainType).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        builder.Property(l => l.Size).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        builder.Property(l => l.Plating).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        builder.Property(l => l.StoneStyle).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        builder.Property(l => l.DesignTemplate).HasMaxLength(TrackedOrderLine.AttributeMaxLength);
        // Folded before it is stored and compared exactly, as the order's own key is (TrackedOrderConfiguration).
        builder
            .Property(l => l.SearchKey)
            .HasMaxLength(TrackedOrderLine.SearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder.Ignore(l => l.LineTotal);

        // An order's pieces, with the name the duplicate rule matches them by (OrderDuplicates.Pairs): no key lookup.
        builder.HasIndex(l => l.TrackedOrderId).IncludeProperties(l => l.ProductName);

        // Options nobody filters on: one JSON column rather than a child table.
        builder.ComplexCollection(l => l.ExtraOptions, options => options.ToJson());

        // A product dropped from the catalogue never takes an order's lines with it — but the catalogue never deletes.
        builder
            .HasOne<OrderCatalogProduct>()
            .WithMany()
            .HasForeignKey(l => l.CatalogProductId)
            .OnDelete(DeleteBehavior.Restrict);

        // A stage is retired, not deleted, while a line stands on it.
        builder
            .HasOne<ProductionStage>()
            .WithMany()
            .HasForeignKey(l => l.ProductionStageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
