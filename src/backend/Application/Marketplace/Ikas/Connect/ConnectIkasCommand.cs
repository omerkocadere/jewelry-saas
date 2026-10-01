using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Ikas.GetConnection;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Connect;

/// <summary>Connects the shop's ikas store — or replaces the credentials of the one already connected.</summary>
/// <param name="ClientId">The private app's client ID, from ikas's Applications screen.</param>
/// <param name="ClientSecret">The private app's client secret. Stored encrypted; never read back to a screen.</param>
public sealed record ConnectIkasCommand(string ClientId, string ClientSecret)
    : ICommand<IkasConnectionDto>,
        ITenantScoped;

internal sealed class ConnectIkasCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IIkasClient ikas,
    ISecretProtector protector,
    TimeProvider timeProvider
) : ICommandHandler<ConnectIkasCommand, IkasConnectionDto>
{
    public async Task<Result<IkasConnectionDto>> Handle(ConnectIkasCommand request, CancellationToken cancellationToken)
    {
        var clientId = request.ClientId.Trim();

        // Asked of ikas first: credentials it refuses are never saved, so a typo cannot replace a working connection.
        var verified = await ikas.VerifyCredentialsAsync(clientId, request.ClientSecret, cancellationToken);
        if (verified.IsFailure)
            return Result.Failure<IkasConnectionDto>(verified.Error);

        var protectedSecret = protector.Protect(
            request.ClientSecret,
            MarketplaceConnection.SecretPurpose(currentUser.TenantId!.Value, MarketplaceChannel.Ikas)
        );
        var now = timeProvider.GetUtcNow();

        var connection = await context.MarketplaceConnections.FirstOrDefaultAsync(
            c => c.Channel == MarketplaceChannel.Ikas,
            cancellationToken
        );
        var isNew = connection is null;
        if (connection is null)
        {
            connection = MarketplaceConnection.Create(MarketplaceChannel.Ikas, clientId, protectedSecret, now);
            context.MarketplaceConnections.Add(connection);
        }
        else
        {
            connection.Replace(clientId, protectedSecret, now);
        }

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (isNew)
        {
            // Which failure was it? Ask the database, not the exception. A row there now means another tab
            // connected this shop between the read above and this insert, and the unique (tenant, channel) index
            // refused a second one. Ours is as verified as theirs: apply it as the replace it would have been.
            context.ChangeTracker.Clear();
            connection = await context.MarketplaceConnections.FirstOrDefaultAsync(
                c => c.Channel == MarketplaceChannel.Ikas,
                CancellationToken.None
            );
            if (connection is null)
                throw;

            connection.Replace(clientId, protectedSecret, now);
            await context.SaveChangesAsync(cancellationToken);
        }

        return GetIkasConnectionQueryHandler.Connected(connection, requiresReconnect: false);
    }
}
