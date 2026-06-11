using KuyumSmart.Domain.Notifications;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.Property(x => x.Payload).HasMaxLength(2000);

        // The global tenant filter prepends WHERE TenantId = @tenant to every query, so the index
        // must lead with TenantId. Both handlers filter by RecipientUserId within the tenant
        // (GetList) and additionally by IsRead (bulk MarkRead) — this one composite covers both.
        builder.HasIndex(x => new
        {
            x.TenantId,
            x.RecipientUserId,
            x.IsRead,
        });
    }
}
