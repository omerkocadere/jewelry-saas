namespace KuyumSmart.Application.Common.Tenancy;

/// <summary>What kind of answer a <see cref="DataScope"/> gives to "whose rows".</summary>
public enum DataScopeKind
{
    /// <summary>No one's: an anonymous request, or work that has not said whose rows it touches.</summary>
    None,

    /// <summary>One tenant's.</summary>
    Tenant,

    /// <summary>The platform's: a SuperAdmin without a tenant, the startup seeder, a sweep across every
    /// tenant.</summary>
    Platform,
}

/// <summary>Whose rows a unit of work may touch: no one's, one tenant's, or the platform's.</summary>
/// <remarks>
/// <para><b>Data, not authorization.</b> <c>ICurrentUser</c> answers who is asking and what they may do; this answers
/// which rows the work reads and writes. A request takes it from its principal once authentication has run, and work
/// with no request behind it — a job, a sweep, the seeder — names it when it opens a scope through
/// <c>IDataScopeRunner</c>.</para>
///
/// <para><b>One value for the whole unit of work.</b> The EF tenant filter compares against <see cref="TenantId"/>, a
/// new row takes it, and <c>AcrossTenants()</c> asks <see cref="IsPlatform"/>, so the three always agree.</para>
///
/// <para><b>Made by its factories alone.</b> The constructor is private and both parts read-only, so no <c>new</c> and
/// no <c>with</c> makes one: a tenant's scope comes from <see cref="Tenant"/>, whose every caller is listed with where
/// its tenant comes from (<c>TenancyArchitectureTests.TenantScopeOpeners</c>). Reflection is outside that guard.</para>
/// </remarks>
public readonly record struct DataScope
{
    private DataScope(DataScopeKind kind, int? tenantId)
    {
        Kind = kind;
        TenantId = tenantId;
    }

    /// <summary>What kind of answer it gives.</summary>
    public DataScopeKind Kind { get; }

    /// <summary>The tenant whose rows these are; <c>null</c> unless <see cref="Kind"/> is a tenant's.</summary>
    public int? TenantId { get; }

    /// <summary>No one's rows.</summary>
    public static DataScope None => default;

    /// <summary>The platform's rows: what a cross-tenant read needs.</summary>
    public static DataScope Platform => new(DataScopeKind.Platform, null);

    /// <summary>One tenant's rows.</summary>
    public static DataScope Tenant(int id) => new(DataScopeKind.Tenant, id);

    public bool IsPlatform => Kind == DataScopeKind.Platform;

    public bool IsTenant => Kind == DataScopeKind.Tenant;

    /// <summary><c>None</c>, <c>Platform</c>, or <c>Tenant(7)</c>: what an exception or a log line says.</summary>
    public override string ToString() => IsTenant ? $"Tenant({TenantId})" : Kind.ToString();
}
