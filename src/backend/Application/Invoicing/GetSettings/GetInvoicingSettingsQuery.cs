using KuyumSmart.Application.Invoicing.Common;

namespace KuyumSmart.Application.Invoicing.GetSettings;

/// <summary>The tenant's invoicing settings. A tenant that never saved any reads the defaults: the demo, nothing set.</summary>
public sealed record GetInvoicingSettingsQuery : IQuery<InvoicingSettingsDto>, ITenantScoped;

internal sealed class GetInvoicingSettingsQueryHandler(InvoicingSettingsService settings, ICurrentUser currentUser)
    : IQueryHandler<GetInvoicingSettingsQuery, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(
        GetInvoicingSettingsQuery request,
        CancellationToken cancellationToken
    ) => await settings.DescribeAsync(currentUser.TenantId!.Value, cancellationToken);
}
