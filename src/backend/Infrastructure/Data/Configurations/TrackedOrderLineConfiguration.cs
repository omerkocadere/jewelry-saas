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
        builder.Property(l => l.RetiredStageName).HasMaxLength(ProductionStage.NameMaxLength);
        // Folded before it is stored and compared exactly, as the order's own key is (TrackedOrderConfiguration).
        builder
            .Property(l => l.SearchKey)
            .HasMaxLength(TrackedOrderLine.SearchKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder
            .Property(l => l.LetterKey)
            .HasMaxLength(TrackedOrderLine.LetterKeyMaxLength)
            .UseCollation("Latin1_General_100_BIN2");
        builder.Ignore(l => l.LineTotal);

        // "Harflerle" (TrackedOrderFilterExtensions): a tenant's letter keys in a few pages, each with its order, so the
        // pattern is read here and not from every piece's row, and the exact set — the list's first sort key — is a seek.
        builder.HasIndex(l => new { l.TenantId, l.LetterKey }).IncludeProperties(l => l.TrackedOrderId);

        // An order's pieces by the pair the foreign key to the order is made of, with the name the duplicate rule
        // matches them by (OrderDuplicates.CandidatesAsync) and the key the search box reads
        // (TrackedOrderFilterExtensions.Filter): every join to the pieces names the tenant as well as the order, so an
        // index on the order alone is never the one read, and without the two the rule and the search would look up
        // every piece's row — a search does for each order its name and numbers do not answer.
        builder
            .HasIndex(l => new { l.TenantId, l.TrackedOrderId })
            .IncludeProperties(l => new { l.ProductName, l.SearchKey });

        // A choice carries its piece's tenant, held to it by the pair as the piece is to its order.
        builder.HasAlternateKey(l => new { l.TenantId, l.Id });
        builder
            .HasMany(l => l.Choices)
            .WithOne()
            .HasForeignKey(c => new { c.TenantId, c.TrackedOrderLineId })
            .HasPrincipalKey(l => new { l.TenantId, l.Id })
            .OnDelete(DeleteBehavior.Cascade);
        // A piece is read with its choices wherever it is read: they are what it is made as, and a save compares them
        // (TrackedOrderLine.Apply) — a piece loaded without them would take every choice again as new. Only a write
        // that never applies a draft leaves them out (IgnoreAutoIncludes: the stage commands).
        builder.Navigation(l => l.Choices).AutoInclude();

        // A product dropped from the catalogue never takes an order's lines with it — but the catalogue never deletes.
        builder
            .HasOne<OrderCatalogProduct>()
            .WithMany()
            .HasForeignKey(l => new { l.TenantId, l.CatalogProductId })
            .HasPrincipalKey(p => new { p.TenantId, p.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // A stage is deleted at any time, but the delete moves its pieces off first (DeleteProductionStagesCommand), so
        // the key stays Restrict: nothing else may remove a stage a piece stands on.
        builder
            .HasOne<ProductionStage>()
            .WithMany()
            .HasForeignKey(l => new { l.TenantId, l.ProductionStageId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
