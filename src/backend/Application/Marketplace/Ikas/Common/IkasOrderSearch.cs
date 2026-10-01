namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>What to ask ikas for: one page of orders placed in [<see cref="From"/>, <see cref="To"/>).</summary>
/// <param name="PackageStatus">ikas's <c>OrderPackageStatusEnum</c> name, or null for every status.</param>
/// <param name="Search">Free text ikas matches against the order number and more — sent as a GraphQL variable, never spliced in.</param>
public sealed record IkasOrderSearch(
    DateTimeOffset From,
    DateTimeOffset To,
    string? PackageStatus,
    string? Search,
    int Page,
    int PageSize
);
