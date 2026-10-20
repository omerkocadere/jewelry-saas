namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>How many orders each period holds, under the same parcel state the list is asked with.</summary>
/// <param name="Periods">Counted in this order, and answered in it.</param>
/// <param name="PackageStatus">ikas's <c>OrderPackageStatusEnum</c> name, or null for every status.</param>
public sealed record IkasOrderCountSearch(IReadOnlyList<IkasOrderPeriod> Periods, string? PackageStatus);
