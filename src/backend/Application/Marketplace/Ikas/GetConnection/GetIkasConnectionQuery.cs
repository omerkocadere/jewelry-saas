using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.GetConnection;

/// <summary>Whether the shop's ikas store is connected, and usable on this server. Never calls ikas.</summary>
public sealed record GetIkasConnectionQuery : IQuery<IkasConnectionDto>, ITenantScoped;

internal sealed class GetIkasConnectionQueryHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    ISecretProtector protector
) : IQueryHandler<GetIkasConnectionQuery, IkasConnectionDto>
{
    public async Task<Result<IkasConnectionDto>> Handle(GetIkasConnectionQuery request, CancellationToken cancellationToken)
    {
        var connection = await context
            .MarketplaceConnections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Channel == MarketplaceChannel.Ikas, cancellationToken);

        if (connection is null)
            return IkasConnectionDto.None;

        // Opened only to learn whether it opens: a secret written under another environment's key is a
        // connection the screen must ask the owner to make again.
        var opens = protector.TryUnprotect(
            connection.ProtectedClientSecret,
            MarketplaceConnection.SecretPurpose(currentUser.TenantId!.Value, MarketplaceChannel.Ikas),
            out _
        );

        return Connected(connection, requiresReconnect: !opens);
    }

    internal static IkasConnectionDto Connected(MarketplaceConnection connection, bool requiresReconnect) =>
        new(true, Hint(connection.ClientId), connection.VerifiedAt, requiresReconnect);

    /// <summary>Enough of the id to recognise the app ("5ce015a2…"), not the whole of it.</summary>
    private static string Hint(string clientId) => clientId.Length <= 8 ? clientId : $"{clientId[..8]}…";
}
