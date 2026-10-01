using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrders;

/// <summary>The shop's ikas orders placed in the picked days, newest first — read live from ikas.</summary>
/// <remarks>
/// Not cached: the owner asked ikas a question and expects today's answer, and the rows carry customers'
/// personal data we have no reason to keep. <c>OrderBy</c> is ignored — ikas sorts, newest first.
/// </remarks>
public sealed record GetIkasOrdersQuery
    : QueryParamsBase,
        IQuery<PaginatedList<IkasOrderListItemDto>>,
        ITenantScoped
{
    /// <summary>First day, the shop's calendar day. Required; nullable only for minimal-API binding.</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day, included. Required; nullable only for minimal-API binding.</summary>
    public DateOnly? To { get; init; }

    /// <summary>ikas <c>OrderPackageStatusEnum</c> — where the parcel is. Null for every status.</summary>
    public string? PackageStatus { get; init; }
}

internal sealed class GetIkasOrdersQueryHandler(IkasCredentialsReader credentialsReader, IIkasClient ikas)
    : IQueryHandler<GetIkasOrdersQuery, PaginatedList<IkasOrderListItemDto>>
{
    public async Task<Result<PaginatedList<IkasOrderListItemDto>>> Handle(
        GetIkasOrdersQuery request,
        CancellationToken cancellationToken
    )
    {
        var credentials = await credentialsReader.ReadAsync(cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<PaginatedList<IkasOrderListItemDto>>(credentials.Error);

        // The shop's days, not UTC's: online orders arrive around the clock, and one placed at 01:30 Istanbul
        // belongs to the day the owner picked, not the day before. The last day is included — [From, To + 1).
        var search = new IkasOrderSearch(
            request.From!.Value.AtShopMidnight(),
            request.To!.Value.AddDays(1).AtShopMidnight(),
            request.PackageStatus,
            string.IsNullOrWhiteSpace(request.SearchTerm) ? null : request.SearchTerm.Trim(),
            request.PageNumberValue,
            request.PageSizeValue
        );

        var page = await ikas.ListOrdersAsync(credentials.Value, search, cancellationToken);
        if (page.IsFailure)
            return Result.Failure<PaginatedList<IkasOrderListItemDto>>(page.Error);

        return new PaginatedList<IkasOrderListItemDto>(
            [.. page.Value.Items],
            page.Value.TotalCount,
            request.PageNumberValue,
            request.PageSizeValue
        );
    }
}
