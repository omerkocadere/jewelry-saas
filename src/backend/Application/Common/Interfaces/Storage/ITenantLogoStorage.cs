namespace KuyumSmart.Application.Common.Interfaces.Storage;

/// <summary>Where a tenant's logo lives — the one its price screens draw in their header.</summary>
public interface ITenantLogoStorage
{
    /// <summary>Checks, re-encodes and stores an uploaded logo.</summary>
    /// <returns>The stored object's key, or why the upload was refused.</returns>
    Task<Result<string>> SaveAsync(int tenantId, Stream content, CancellationToken cancellationToken);

    /// <summary>Removes a logo that has been replaced. Best-effort: an orphan is cheaper than a failed save.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken);
}
