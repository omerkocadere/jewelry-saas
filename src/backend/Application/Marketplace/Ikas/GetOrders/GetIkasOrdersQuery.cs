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

internal sealed class GetIkasOrdersQueryHandler(IkasCredentialsReader credentialsReader, IIkasClient ikas)
    : IQueryHandler<GetIkasOrdersQuery, IkasOrderList>
{
    public async Task<Result<IkasOrderList>> Handle(
        GetIkasOrdersQuery request,
        CancellationToken cancellationToken
    )
    {
        var credentials = await credentialsReader.ReadAsync(cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<IkasOrderList>(credentials.Error);

        var search = new IkasOrderSearch(
            IkasOrderPeriod.OfShopDays(request.From!.Value, request.To!.Value),
            request.PackageStatus,
            request.SearchTerm,
            request.PageNumberValue,
            request.PageSizeValue
        );

        return await ikas.ListOrdersAsync(credentials.Value, search, cancellationToken);
    }
}
