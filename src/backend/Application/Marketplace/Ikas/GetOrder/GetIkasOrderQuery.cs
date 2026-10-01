using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrder;

/// <summary>One ikas order in full: billing address, lines, totals and the invoices recorded on it.</summary>
public sealed record GetIkasOrderQuery(string OrderId) : IQuery<IkasOrderDetailDto>, ITenantScoped;

internal sealed class GetIkasOrderQueryHandler(IkasCredentialsReader credentialsReader, IIkasClient ikas)
    : IQueryHandler<GetIkasOrderQuery, IkasOrderDetailDto>
{
    public async Task<Result<IkasOrderDetailDto>> Handle(GetIkasOrderQuery request, CancellationToken cancellationToken)
    {
        var credentials = await credentialsReader.ReadAsync(cancellationToken);
        return credentials.IsFailure
            ? Result.Failure<IkasOrderDetailDto>(credentials.Error)
            : await ikas.GetOrderAsync(credentials.Value, request.OrderId, cancellationToken);
    }
}
