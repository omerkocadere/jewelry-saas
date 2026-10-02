using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Invoicing.GetSettings;

/// <summary>The shop's invoicing settings. A shop that never saved any reads the defaults: the demo, nothing set.</summary>
public sealed record GetInvoicingSettingsQuery : IQuery<InvoicingSettingsDto>, ITenantScoped;

internal sealed class GetInvoicingSettingsQueryHandler(InvoicingSettingsService settings)
    : IQueryHandler<GetInvoicingSettingsQuery, InvoicingSettingsDto>
{
    public async Task<Result<InvoicingSettingsDto>> Handle(GetInvoicingSettingsQuery request, CancellationToken cancellationToken) =>
        await settings.DescribeAsync(cancellationToken);
}
