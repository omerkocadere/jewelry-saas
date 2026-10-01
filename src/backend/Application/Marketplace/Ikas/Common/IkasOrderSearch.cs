namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>What to ask ikas for: one page of orders placed in [<see cref="From"/>, <see cref="To"/>).</summary>
/// <param name="PackageStatus">ikas's <c>OrderPackageStatusEnum</c> name, or null for every status.</param>
/// <param name="Search">
/// What the shop typed, as it typed it — an order number, a name, both. The client turns it into what ikas can match;
/// it travels as a GraphQL variable, never spliced in.
/// </param>
public sealed record IkasOrderSearch(
    DateTimeOffset From,
    DateTimeOffset To,
    string? PackageStatus,
    string? Search,
    int Page,
    int PageSize
);
