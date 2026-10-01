using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>
/// Opens the signed-in shop's ikas credentials for one call. The only place the secret leaves its encryption.
/// </summary>
/// <remarks>Serves <see cref="ITenantScoped"/> requests only — it reads the session's tenant as given.</remarks>
public sealed class IkasCredentialsReader(IApplicationDbContext context, ICurrentUser currentUser, ISecretProtector protector)
{
    public async Task<Result<IkasCredentials>> ReadAsync(CancellationToken cancellationToken)
    {
        var connection = await context
            .MarketplaceConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken);

        if (connection is null)
            return Result.Failure<IkasCredentials>(MarketplaceErrors.NotConnected);

        var tenantId = currentUser.TenantId!.Value;
        if (
            !protector.TryUnprotect(
                connection.ProtectedClientSecret,
                MarketplaceConnection.SecretPurpose(tenantId, MarketplaceChannel.Ikas),
                out var secret
            )
        )
        {
            return Result.Failure<IkasCredentials>(MarketplaceErrors.CredentialsUnreadable);
        }

        // VerifiedAt moves on every connect, so a reconnect — even with the same client id — keys a fresh token.
        return new IkasCredentials(
            connection.ClientId,
            secret,
            $"{tenantId}:{connection.Id}:{connection.VerifiedAt.UtcTicks}"
        );
    }
}
