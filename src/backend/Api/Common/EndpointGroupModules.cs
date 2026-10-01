using System.Reflection;
using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Api.Common;

/// <summary>Reads an endpoint group's <see cref="IEndpointGroup.RequiredModule"/> off its type.</summary>
public static class EndpointGroupModules
{
    private static readonly MethodInfo OfGroup = typeof(EndpointGroupModules)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m is { Name: nameof(Of), IsGenericMethodDefinition: true });

    /// <summary>The group's own override, or the interface's default.</summary>
    public static TenantModules Of<TGroup>()
        where TGroup : IEndpointGroup => TGroup.RequiredModule;

    /// <summary>
    /// <see cref="Of{TGroup}"/> for a type found by reflection. Through the generic call rather than <c>GetProperty</c>:
    /// reflection finds a static virtual member only on a type that overrides it, so the default would have to be
    /// restated here — and a change to it would silently change nothing.
    /// </summary>
    public static TenantModules Of(Type groupType) => (TenantModules)OfGroup.MakeGenericMethod(groupType).Invoke(null, null)!;
}
