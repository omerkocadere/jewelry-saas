using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Application.Compliance.Identification.GetPrivacyNotice;

/// <summary>The privacy notice, with this tenant's own name and address written into it.</summary>
/// <remarks>Not cached: the text is short and asked for once per identification. The tenant is named by its invoicing seller
/// block when that is filled in, and by the tenant's own name and contact details when it is not.</remarks>
public sealed record GetPrivacyNoticeQuery : IQuery<PrivacyNoticeDto>, ITenantScoped;

internal sealed class GetPrivacyNoticeQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    InvoicingSettingsService invoicingSettings
) : IQueryHandler<GetPrivacyNoticeQuery, PrivacyNoticeDto>
{
    public async Task<Result<PrivacyNoticeDto>> Handle(
        GetPrivacyNoticeQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;

        var seller = (await invoicingSettings.FindAsync(tenantId, cancellationToken))?.Seller;
        var tenant = seller is { IsComplete: true }
            ? new TenantIdentity(
                seller.Title,
                $"{seller.AddressLine}, {seller.District}/{seller.City}",
                seller.Phone,
                seller.Email
            )
            : await TenantIdentityAsync(tenantId, cancellationToken);

        return new PrivacyNoticeDto(PrivacyNotice.Version, PrivacyNotice.Compose(tenant));
    }

    private async Task<TenantIdentity> TenantIdentityAsync(int tenantId, CancellationToken cancellationToken)
    {
        var tenant = await context
            .Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new
            {
                t.Name,
                t.ContactPhone,
                t.ContactEmail,
            })
            .FirstAsync(cancellationToken);

        return new TenantIdentity(tenant.Name, null, tenant.ContactPhone, tenant.ContactEmail);
    }
}
