using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Application.Marketplace.Ikas.GetOrderCounts;

/// <summary>How many of the shop's ikas orders each period holds — the figures beside the period picker.</summary>
/// <remarks>
/// The periods come from the screen: what "this week" means lives in one place, the picker, and is never restated
/// here. Not cached, for the list's reasons — the owner wants today's answer.
/// </remarks>
public sealed record GetIkasOrderCountsQuery : IQuery<IkasOrderCountsDto>, ITenantScoped
{
    /// <summary>The periods to count, each <c>yyyy-MM-dd/yyyy-MM-dd</c> with both days included. Answered in this order.</summary>
    public DayRange[]? Periods { get; init; }

    /// <summary>ikas <c>OrderPackageStatusEnum</c> — where the parcel is. Null for every status.</summary>
    public string? PackageStatus { get; init; }

    /// <summary>The list's search box: an order number, a name, or both.</summary>
    public string? SearchTerm { get; init; }
}

internal sealed class GetIkasOrderCountsQueryHandler(IkasCredentialsReader credentialsReader, IIkasClient ikas)
    : IQueryHandler<GetIkasOrderCountsQuery, IkasOrderCountsDto>
{
    public async Task<Result<IkasOrderCountsDto>> Handle(GetIkasOrderCountsQuery request, CancellationToken cancellationToken)
    {
        var credentials = await credentialsReader.ReadAsync(cancellationToken);
        if (credentials.IsFailure)
            return Result.Failure<IkasOrderCountsDto>(credentials.Error);

        // Each period is the shop's days, as the list asks them: [From, To + 1) at Istanbul midnight.
        var search = new IkasOrderCountSearch(
            [.. request.Periods!.Select(p => new IkasOrderPeriod(p.From.AtShopMidnight(), p.To.AddDays(1).AtShopMidnight()))],
            request.PackageStatus,
            string.IsNullOrWhiteSpace(request.SearchTerm) ? null : request.SearchTerm.Trim()
        );

        return await ikas.CountOrdersAsync(credentials.Value, search, cancellationToken);
    }
}
