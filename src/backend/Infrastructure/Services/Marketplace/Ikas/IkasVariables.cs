using KuyumSmart.Application.Marketplace.Ikas.Common;

namespace KuyumSmart.Infrastructure.Services.Marketplace.Ikas;

/// <summary>
/// The variables of ikas's <c>listOrder</c> — the only place the tenant's text and filters enter a query, never the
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

    /// <summary>
    /// The paid orders changed at or after <paramref name="from"/> (epoch ms) but those in <paramref name="readAtFrom"/>,
    /// the earliest change first — one step of the keyset read <see cref="IkasClient"/> explains. Over-paid and part-paid
    /// ones too: a refund in part leaves the payment <c>OVER_PAID</c>, a cancel of a paid order's line leaves it
    /// <c>PARTIALLY_PAID</c>, and the run must still see that order to record it.
    /// </summary>
    public static object PaidChangedSince(long from, IReadOnlyCollection<string> readAtFrom) =>
        new
        {
            pagination = new { page = 1, limit = PageLimit },
            updatedAt = new { gte = from },
            id = Excluding(readAtFrom),
            orderPaymentStatus = new
            {
                @in = new[]
                {
                    IkasPaymentStatuses.Paid,
                    IkasPaymentStatuses.OverPaid,
                    IkasPaymentStatuses.PartiallyPaid,
                },
            },
            sort = "updatedAt",
        };

    /// <summary>
    /// Every order changed at or after <paramref name="from"/> (epoch ms) but those in <paramref name="readAtFrom"/>, the
    /// earliest change first. Always the first page: the next step asks from where this one ended, never for page two.
    /// </summary>
    public static object ChangedSince(long from, IReadOnlyCollection<string> readAtFrom) =>
        new
        {
            pagination = new { page = 1, limit = PageLimit },
            updatedAt = new { gte = from },
            id = Excluding(readAtFrom),
            sort = "updatedAt",
        };

    private static object? Excluding(IReadOnlyCollection<string> ids) => ids.Count == 0 ? null : new { nin = ids };

    /// <summary>Half-open: [gte, lt). ikas timestamps are epoch milliseconds.</summary>
    public static object OrderedAt(IkasOrderPeriod period) =>
        new { gte = period.From.ToUnixTimeMilliseconds(), lt = period.To.ToUnixTimeMilliseconds() };

    public static object? PackageStatus(string? packageStatus) =>
        packageStatus is null ? null : new { eq = packageStatus };
}
