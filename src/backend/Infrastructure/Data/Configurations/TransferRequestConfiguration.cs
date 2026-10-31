using KuyumSmart.Domain.Transfers;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class TransferRequestConfiguration : IEntityTypeConfiguration<TransferRequest>
{
    public void Configure(EntityTypeBuilder<TransferRequest> builder)
    {
        builder.Property(x => x.Description).HasMaxLength(500);
        builder.Property(x => x.ReviewNote).HasMaxLength(500);

        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.SourceStoreId });
        builder.HasIndex(x => new { x.TenantId, x.TargetStoreId });

        // GetTransferRequestsQuery defaults to "Created desc"; this composite gives index-ordered
        // Top-N pagination, mirroring the {TenantId, Created} indexes on Product/CreditTransaction/AiStudioAsset.
        builder.HasIndex(x => new { x.TenantId, x.Created });

        // A tenant's count can intersect this with a TenantId index under the tenant filter's equality, as the AI Studio
        // library's does. PROD has no history of that plan yet: the index audit 30 days after release decides it (#239).
        builder.HasIndex(x => x.IsDeleted);

        builder
            .HasOne(x => x.SourceStore)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.SourceStoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.TargetStore)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.TargetStoreId })
            .HasPrincipalKey(s => new { s.TenantId, s.Id })
            .OnDelete(DeleteBehavior.Restrict);

        // CreatedBy (long?) is the audit FK for the requester; cast to int to match ApplicationUser PK.
        // EF shadow property "CreatedByUserId" is NOT added — we reuse the existing CreatedBy column.
        builder
            .HasOne(typeof(ApplicationUser), nameof(TransferRequest.CreatedByUser))
            .WithMany()
            .HasForeignKey(nameof(TransferRequest.CreatedBy))
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(typeof(ApplicationUser), nameof(TransferRequest.ReviewedByUser))
            .WithMany()
            .HasForeignKey(nameof(TransferRequest.ReviewedByUserId))
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        // Its items carry this tenant and are held to it by the pair. Optional at the EF model level only: the
        // request carries the soft-delete filter, and an optional relationship keeps an Include from an item a LEFT
        // JOIN, so the items of a binned request are not dropped. Both columns stay NOT NULL.
        // → docs/platform/EF-GLOBAL-QUERY-FILTER-WARNING.md
        builder.HasAlternateKey(x => new { x.TenantId, x.Id });
        builder
            .HasMany(x => x.Items)
            .WithOne(x => x.TransferRequest)
            .HasForeignKey(x => new { x.TenantId, x.TransferRequestId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);

        // RowVersion concurrency token is configured by the [Timestamp] attribute on the entity.
    }
}
