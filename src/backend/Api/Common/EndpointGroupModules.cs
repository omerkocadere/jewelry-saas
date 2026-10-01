using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Common;

/// <summary>Reads an endpoint group's <see cref="IEndpointGroup.RequiredModule"/> off its type.</summary>
public static class EndpointGroupModules
{
    /// <summary>
    /// The group's own override, or <see cref="TenantModules.Core"/>. Read by reflection because a static virtual
    /// member is only found on a type that overrides it — the same way <see cref="IEndpointGroup.RoutePrefix"/> is.
    /// </summary>
    public static TenantModules Of(Type groupType) =>
        groupType.GetProperty(nameof(IEndpointGroup.RequiredModule))?.GetValue(null) as TenantModules?
        ?? TenantModules.Core;
}
