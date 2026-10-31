using KuyumSmart.Application.Common.Interfaces.Authentication;
using KuyumSmart.Application.Common.Interfaces.Tenancy;
using KuyumSmart.Application.Common.Tenancy;
using KuyumSmart.Infrastructure.Tenancy;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A data scope already set, for a context or an interceptor a test builds by hand.</summary>
internal static class TestDataScope
{
    /// <summary>
    /// The scope the request pipeline would give <paramref name="user"/>: their tenant, the platform for a SuperAdmin
    /// with none, and nothing for anyone else.
    /// </summary>
    public static IDataScope Of(ICurrentUser user) =>
        Of(
            user switch
            {
                { TenantId: { } tenant } => DataScope.Tenant(tenant),
                { IsSuperAdmin: true } => DataScope.Platform,
                _ => DataScope.None,
            }
        );

    public static IDataScope Of(DataScope scope)
    {
        var holder = new DataScopeHolder();
        holder.SetOnce(scope);
        return holder;
    }
}
