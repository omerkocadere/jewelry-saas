using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>
/// Opens the signed-in shop's ikas credentials for one call. The only place the secret leaves its encryption.
/// </summary>
/// <remarks>Serves <see cref="ITenantScoped"/> requests only — it reads the session's tenant as given.</remarks>
public sealed class IkasCredentialsReader(IApplicationDbContext context, ICurrentUser currentUser, ISecretProtector protector)
{
    /// <summary>
    /// The shop's ikas connection with its secret opened — the secret null when this server cannot open it (written
    /// under another environment's key, or the key rotated). Null when the shop has no connection.
    /// </summary>
    public async Task<(MarketplaceConnection Connection, string? Secret)?> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = await context
            .MarketplaceConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken);

        if (connection is null)
            return null;

        var opens = protector.TryUnprotect(
            connection.ProtectedClientSecret,
            MarketplaceConnection.SecretPurpose(currentUser.TenantId!.Value, MarketplaceChannel.Ikas),
            out var secret
        );

        return (connection, opens ? secret : null);
    }

    public async Task<Result<IkasCredentials>> ReadAsync(CancellationToken cancellationToken)
    {
        if (await OpenAsync(cancellationToken) is not (var connection, var secret))
            return Result.Failure<IkasCredentials>(MarketplaceErrors.NotConnected);

        if (secret is null)
            return Result.Failure<IkasCredentials>(MarketplaceErrors.CredentialsUnreadable);

        // VerifiedAt moves on every connect, so a reconnect — even with the same client id — keys a fresh token.
        return new IkasCredentials(
            connection.ClientId,
            secret,
            $"{currentUser.TenantId!.Value}:{connection.Id}:{connection.VerifiedAt.UtcTicks}"
        );
    }
}
