using KuyumSmart.Application.TenantInvoicing.Common;

namespace KuyumSmart.Application.TenantInvoicing.Get;

/// <summary>A tenant's invoicing as the platform admin manages it. A tenant that never saved any reads the defaults: the demo, no account.</summary>
public sealed record GetTenantInvoicingQuery(int TenantId) : IQuery<TenantInvoicingDto>;

internal sealed class GetTenantInvoicingQueryHandler(TenantInvoicingService tenants)
    : IQueryHandler<GetTenantInvoicingQuery, TenantInvoicingDto>
{
    public Task<Result<TenantInvoicingDto>> Handle(
        GetTenantInvoicingQuery request,
        CancellationToken cancellationToken
    ) => tenants.DescribeAsync(request.TenantId, cancellationToken);
}
