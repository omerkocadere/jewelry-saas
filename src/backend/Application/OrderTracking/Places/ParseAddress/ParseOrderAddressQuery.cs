namespace KuyumSmart.Application.OrderTracking.Places.ParseAddress;

/// <summary>
/// A customer's pasted message split into the order's name, phone, province, district and address — suggestions the
/// form fills in for the person entering the order to check. Worked out on this server; sent in a body rather than
/// a URL so the customer's message never lands in an address bar or a log.
/// </summary>
public sealed record ParseOrderAddressQuery(string Text) : IQuery<ParsedAddress>, ITenantScoped;

internal sealed class ParseOrderAddressQueryHandler : IQueryHandler<ParseOrderAddressQuery, ParsedAddress>
{
    public Task<Result<ParsedAddress>> Handle(ParseOrderAddressQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(AddressParser.Parse(request.Text)));
}
