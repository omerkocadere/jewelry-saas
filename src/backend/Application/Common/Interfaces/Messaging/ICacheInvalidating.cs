namespace KuyumSmart.Application.Common.Interfaces.Messaging;

/// <summary>
/// Marker interface for commands that should trigger cache invalidation after successful execution.
/// Symmetric counterpart to <see cref="ICacheableQuery"/> (read ↔ write).
/// </summary>
/// <remarks>
/// <para><b>How it works:</b> <c>CacheInvalidationBehaviour</c> runs <em>after</em> the handler.
/// If the result is successful, it calls <c>RemoveByTagAsync</c> for each tag in <see cref="InvalidationTags"/>.</para>
/// <para><b>Tenant isolation:</b> Tags are auto-prefixed with <c>"t:{tenantId}:"</c>
/// via <see cref="CacheTags.ForTenant"/> when the command also implements <see cref="ITenantScoped"/>
/// and the current user has a <c>TenantId</c>. This matches the prefix applied by
/// <c>CachingBehaviour</c> for tenant-isolated queries.</para>
/// <para><b>Tip:</b> Unnecessary invalidation is harmless — removing a non-existent tag is a no-op.</para>
/// </remarks>
public interface ICacheInvalidating
{
    /// <summary>
    /// Tags to invalidate on successful command execution.
    /// Use constants from <see cref="CacheTags"/>.
    /// </summary>
    /// <remarks>
    /// Example:
    /// <code>
    /// public sealed record CreateStoreCommand(string Name) : ICommand&lt;int&gt;, ITenantScoped, ICacheInvalidating
    /// {
    ///     public IReadOnlyCollection&lt;string&gt; InvalidationTags =&gt; [ CacheTags.Stores ];
    /// }
    /// </code>
    /// </remarks>
    IReadOnlyCollection<string> InvalidationTags { get; }
}
