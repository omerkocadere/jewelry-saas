using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The variables of ikas's <c>listOrder</c> — the only place the shop's text and filters enter a query, never the
/// document itself (<see cref="IkasGraphQlDocuments"/>).
/// </summary>
internal static class IkasVariables
{
    /// <summary>The most ikas hands back in one call.</summary>
    public const int PageLimit = 200;

    /// <param name="search">One folded word of an <see cref="IkasSearchText"/>, or null.</param>
    public static object List(IkasOrderPeriod? period, string? packageStatus, string? search, int page, int pageSize) =>
        new
        {
            pagination = new { page, limit = pageSize },
            orderedAt = period is null ? null : OrderedAt(period),
            orderPackageStatus = PackageStatus(packageStatus),
            search,
            sort = "-orderedAt",
        };

    /// <summary>A page of the paid orders changed at or after <paramref name="since"/>, oldest placed last as the list sorts.</summary>
    public static object PaidChangedSince(DateTimeOffset since, int page) =>
        new
        {
            pagination = new { page, limit = PageLimit },
            updatedAt = new { gte = since.ToUnixTimeMilliseconds() },
            orderPaymentStatus = new { eq = IkasPaymentStatuses.Paid },
            sort = "-orderedAt",
        };

    /// <summary>A page of every order changed at or after <paramref name="since"/>, the most recently changed first.</summary>
    public static object ChangedSince(DateTimeOffset since, int page) =>
        new
        {
            pagination = new { page, limit = PageLimit },
            updatedAt = new { gte = since.ToUnixTimeMilliseconds() },
            sort = "-updatedAt",
        };

    /// <summary>Half-open: [gte, lt). ikas timestamps are epoch milliseconds.</summary>
    public static object OrderedAt(IkasOrderPeriod period) =>
        new { gte = period.From.ToUnixTimeMilliseconds(), lt = period.To.ToUnixTimeMilliseconds() };

    public static object? PackageStatus(string? packageStatus) => packageStatus is null ? null : new { eq = packageStatus };
}
