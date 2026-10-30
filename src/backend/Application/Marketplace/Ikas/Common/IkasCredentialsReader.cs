using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>
/// Opens a tenant's ikas credentials for one call. The only place the secret leaves its encryption.
/// </summary>
/// <remarks>
/// Read in the tenant's own scope — its session's request, or a background turn run for it — so the tenant filter finds
/// the tenant's connection. The tenant is still named by the caller: the secret is sealed for it, and the token is
/// keyed by it.
/// </remarks>
public sealed class IkasCredentialsReader(IApplicationDbContext context, ISecretProtector protector)
{
    /// <summary>
    /// The tenant's ikas connection with its secret opened — the secret null when this server cannot open it (written
    /// under another environment's key, or the key rotated). Null when the tenant has no connection.
    /// </summary>
    public async Task<(MarketplaceConnection Connection, string? Secret)?> OpenAsync(
        int tenantId,
        CancellationToken cancellationToken
    )
    {
        var connection = await context
            .MarketplaceConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken);

        if (connection is null)
            return null;

        var opens = protector.TryUnprotect(
            connection.ProtectedClientSecret,
            MarketplaceConnection.SecretPurpose(tenantId, MarketplaceChannel.Ikas),
            out var secret
        );

        return (connection, opens ? secret : null);
    }

    public async Task<Result<IkasCredentials>> ReadAsync(int tenantId, CancellationToken cancellationToken)
    {
        if (await OpenAsync(tenantId, cancellationToken) is not (var connection, var secret))
            return Result.Failure<IkasCredentials>(MarketplaceErrors.NotConnected);

        if (secret is null)
            return Result.Failure<IkasCredentials>(MarketplaceErrors.CredentialsUnreadable);

        // VerifiedAt moves on every connect, so a reconnect — even with the same client id — keys a fresh token.
        return new IkasCredentials(
            connection.ClientId,
            secret,
            $"{tenantId}:{connection.Id}:{connection.VerifiedAt.UtcTicks}"
        );
    }
}
