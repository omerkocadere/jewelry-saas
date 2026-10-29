namespace KuyumSmart.Application.Common.Tenancy;

/// <summary>What kind of answer a <see cref="DataScope"/> gives to "whose rows".</summary>
public enum DataScopeKind
{
    /// <summary>No one's: an anonymous request, or work that has not said whose rows it touches.</summary>
    None,

    /// <summary>One shop's.</summary>
    Shop,

    /// <summary>The platform's: a SuperAdmin without a shop, the startup seeder, a sweep across every shop.</summary>
    Platform,
}

/// <summary>Whose rows a unit of work may touch: no one's, one shop's, or the platform's.</summary>
/// <remarks>
/// <para><b>Data, not authorization.</b> <c>ICurrentUser</c> answers who is asking and what they may do; this answers
/// which rows the work reads and writes. A request takes it from its principal once authentication has run, and work
/// with no request behind it — a job, a sweep, the seeder — names it when it opens a scope through
/// <c>IDataScopeRunner</c>.</para>
///
/// <para><b>One value for the whole unit of work.</b> The EF tenant filter compares against <see cref="ShopId"/>, the
/// save stamps new rows with it, and <c>AcrossShops()</c> asks <see cref="IsPlatform"/>, so the three always
/// agree.</para>
/// </remarks>
public readonly record struct DataScope(DataScopeKind Kind, int? ShopId)
{
    /// <summary>No one's rows.</summary>
    public static DataScope None => default;

    /// <summary>The platform's rows: what a cross-shop read needs.</summary>
    public static DataScope Platform => new(DataScopeKind.Platform, null);

    /// <summary>One shop's rows.</summary>
    public static DataScope Shop(int id) => new(DataScopeKind.Shop, id);

    public bool IsPlatform => Kind == DataScopeKind.Platform;

    public bool IsShop => Kind == DataScopeKind.Shop;

    /// <summary><c>None</c>, <c>Platform</c>, or <c>Shop(7)</c>: what an exception or a log line says.</summary>
    public override string ToString() => IsShop ? $"Shop({ShopId})" : Kind.ToString();
}
