using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Common.Interfaces.Security;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Connect;

/// <summary>Connects the tenant's ikas store — or replaces the credentials of the one already connected.</summary>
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
        // Trimmed both: a pasted value carries the line break or space the panel's copy put around it.
        var clientId = request.ClientId.Trim();
        var clientSecret = request.ClientSecret.Trim();

        // Asked of ikas first: credentials it refuses are never saved, so a typo cannot replace a working connection.
        var verified = await ikas.VerifyCredentialsAsync(clientId, clientSecret, cancellationToken);
        if (verified.IsFailure)
            return Result.Failure<IkasConnectionDto>(verified.Error);

        var protectedSecret = protector.Protect(
            clientSecret,
            MarketplaceConnection.SecretPurpose(currentUser.TenantId!.Value, MarketplaceChannel.Ikas)
        );
        var now = timeProvider.GetUtcNow();

        try
        {
            return IkasConnectionDto.Connected(
                await SaveAsync(clientId, protectedSecret, now, cancellationToken),
                requiresReconnect: false
            );
        }
        catch (DbUpdateException)
        {
            // Another tab moved the row between our read and our write — connected the tenant first (the unique
            // (tenant, channel) index refuses our insert), or disconnected it (our update finds no row). Which one does
            // not matter: ours is as verified as theirs, so read the row as it is now and apply ours to it, once. A
            // second failure is not a race and propagates.
            context.ChangeTracker.Clear();
            return IkasConnectionDto.Connected(
                await SaveAsync(clientId, protectedSecret, now, cancellationToken),
                requiresReconnect: false
            );
        }
    }

    /// <summary>The tenant's ikas row made to hold these credentials — added if there is none, replaced if there is.</summary>
    private async Task<MarketplaceConnection> SaveAsync(
        string clientId,
        string protectedSecret,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        var connection = await context.MarketplaceConnections.FirstOrDefaultAsync(
            c => c.Channel == MarketplaceChannel.Ikas,
            cancellationToken
        );
        if (connection is null)
        {
            connection = MarketplaceConnection.Create(MarketplaceChannel.Ikas, clientId, protectedSecret, now);
            context.MarketplaceConnections.Add(connection);
        }
        else
        {
            connection.Replace(clientId, protectedSecret, now);
        }

        // Automatic invoicing stopped over the old connection starts again with this one.
        var invoicing = await context.InvoicingSettings.FirstOrDefaultAsync(cancellationToken);
        if (invoicing?.AutoIssueHalt == AutoIssueHalt.IkasConnection)
            invoicing.LiftAutoIssueHalt();

        // So does the order panel's sync, stopped when ikas refused the old connection.
        var tracking = await context.OrderTrackingSettings.FirstOrDefaultAsync(cancellationToken);
        tracking?.ConnectionRestored();

        await context.SaveChangesAsync(cancellationToken);
        return connection;
    }
}
