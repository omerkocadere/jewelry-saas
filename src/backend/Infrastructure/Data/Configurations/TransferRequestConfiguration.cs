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

        builder
            .HasOne(x => x.SourceStore)
            .WithMany()
            .HasForeignKey(x => x.SourceStoreId)
            .OnDelete(DeleteBehavior.Restrict);

        builder
            .HasOne(x => x.TargetStore)
            .WithMany()
            .HasForeignKey(x => x.TargetStoreId)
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

        builder
            .HasMany(x => x.Items)
            .WithOne(x => x.TransferRequest)
            .HasForeignKey(x => x.TransferRequestId)
            .OnDelete(DeleteBehavior.Cascade);

        // RowVersion concurrency token is configured by the [Timestamp] attribute on the entity.
    }
}
