namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// A command or query that runs inside one shop: <c>TenantValidationBehaviour</c> refuses it for every
/// caller without a <c>TenantId</c>, before the handler runs.
/// </summary>
/// <remarks>
/// <para><b>That refusal is what a handler may lean on.</b> Behind this marker
/// <c>ICurrentUser.TenantId!.Value</c> cannot throw, the global tenant filter narrows every read to the
/// caller's shop, and the interceptor stamps every new row with it. A SuperAdmin stands in no shop and is
/// refused with everyone else, unless the request also declares <see cref="IOpenToSuperAdmin"/> — and then
/// none of the three holds, and the handler says for itself what "no shop" means.</para>
///
/// <para><b>On the request, never the handler</b> — the behaviours inspect the request type at runtime; a
/// handler marked instead compiles, runs, and silently skips tenant scoping. <c>CachingBehaviour</c> and
/// <c>CacheInvalidationBehaviour</c> read the same marker to prefix a key or a tag with the shop.</para>
/// </remarks>
public interface ITenantScoped { }
