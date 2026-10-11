using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrders;

/// <summary>The shop's ikas orders placed in the picked days, newest first — read live from ikas.</summary>
/// <remarks>
/// Not cached through the pipeline: the owner asked ikas a question and expects today's answer, and the rows carry
/// customers' personal data we have no reason to keep. The one exception is the ikas client's own: a search's later
/// pages are cut from the reading its first page made, for a few minutes, in this process only — a search reads up
/// to ten ikas pages to rank them, and ikas allows an app 50 calls in ten seconds. <c>OrderBy</c> is ignored — ikas
/// sorts, newest first.
/// </remarks>
public sealed record GetIkasOrdersQuery
    : QueryParamsBase,
        IQuery<IkasOrderList>,
        IIkasOrderFilter,
        ITenantScoped
{
    /// <summary>First day, the shop's calendar day. Required; nullable only for minimal-API binding.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, included. Required; nullable only for minimal-API binding.</summary>
    public DateOnly? To { get; init; }

    /// <summary>ikas <c>OrderPackageStatusEnum</c> — where the parcel is. Null for every status.</summary>
    public string? PackageStatus { get; init; }
}

internal sealed class GetIkasOrdersQueryHandler(
    IkasCredentialsReader credentialsReader,
    IIkasClient ikas,
    OrderInvoiceStates invoices,
    ICurrentUser currentUser
)
    : IQueryHandler<GetIkasOrdersQuery, IkasOrderList>
{
    public async Task<Result<IkasOrderList>> Handle(
        GetIkasOrdersQuery request,
        CancellationToken cancellationToken
    )
    {
        var tenantId = currentUser.TenantId!.Value;
        var credentials = await credentialsReader.ReadAsync(tenantId, cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<IkasOrderList>(credentials.Error);

        var search = new IkasOrderSearch(
            IkasOrderPeriod.OfShopDays(request.From!.Value, request.To!.Value),
            request.PackageStatus,
            request.SearchTerm,
            request.PageNumberValue,
            request.PageSizeValue
        );

        var page = await ikas.ListOrdersAsync(credentials.Value, search, cancellationToken);
        if (page.IsFailure)
            return page;

        // Our invoices beside ikas's: read here, never cached with a search's rows, so a page always shows the latest.
        var list = page.Value;
        var states = await invoices.ForOrdersAsync(tenantId, [.. list.Items.Select(o => o.Id)], cancellationToken);

        return new IkasOrderList(
            [.. list.Items.Select(o => states.TryGetValue(o.Id, out var invoice) ? o with { Invoice = invoice } : o)],
            list.TotalCount,
            list.PageNumber,
            list.PageSize,
            list.SearchScanLimit
        );
    }
}
