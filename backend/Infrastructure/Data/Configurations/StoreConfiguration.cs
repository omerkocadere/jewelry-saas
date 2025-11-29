using KuyumSmart.Domain.Stores;
using KuyumSmart.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

/// <summary>
/// EF Core configuration for Store entity.
/// DB-first: Table structure is defined in SQL, this configures EF mapping only.
/// </summary>
public class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        // Configure FK relationship with navigation property
        // Cast IUser to ApplicationUser so EF can map the relationship
        builder
            .HasOne(s => s.User as ApplicationUser)
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
