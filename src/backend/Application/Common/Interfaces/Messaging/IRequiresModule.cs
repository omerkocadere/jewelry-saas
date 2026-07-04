using KuyumSmart.Domain.Subscriptions;

namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// Marker interface for commands/queries gated behind a subscription module. Any request implementing
/// this interface is automatically checked by <c>ModuleGateBehaviour</c> before its handler runs: the
/// tenant's effective plan modules must include <see cref="RequiredModule"/>, or the module's registered
/// "not enabled" error (a fixed 1:1 lookup off <see cref="RequiredModule"/>, not a second fact each implementer
/// supplies — every command gating the same module fails with the same error) is returned without the handler
/// ever executing.
/// </summary>
public interface IRequiresModule
{
    TenantModules RequiredModule { get; }
}
