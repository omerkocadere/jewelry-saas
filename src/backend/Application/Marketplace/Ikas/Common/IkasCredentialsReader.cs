using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>
/// Opens a shop's ikas credentials for one call. The only place the secret leaves its encryption.
/// </summary>
/// <remarks>
/// The shop is always named by the caller — a request passes its session's tenant, the automatic invoicing run the shop
/// it is working for. The query asks for that shop's row outright rather than leaning on the tenant filter, which a
/// background run, having no session, does not narrow.
/// </remarks>
public sealed class IkasCredentialsReader(IApplicationDbContext context, ISecretProtector protector)
{
    /// <summary>
    /// The shop's ikas connection with its secret opened — the secret null when this server cannot open it (written
    /// under another environment's key, or the key rotated). Null when the shop has no connection.
    /// </summary>
    public async Task<(MarketplaceConnection Connection, string? Secret)?> OpenAsync(
        int tenantId,
        CancellationToken cancellationToken
    )
    {
        var connection = await context
            .MarketplaceConnections.IgnoreQueryFilters([QueryFilters.Tenant])
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Channel == MarketplaceChannel.Ikas, cancellationToken);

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
        return new IkasCredentials(connection.ClientId, secret, $"{tenantId}:{connection.Id}:{connection.VerifiedAt.UtcTicks}");
    }
}
