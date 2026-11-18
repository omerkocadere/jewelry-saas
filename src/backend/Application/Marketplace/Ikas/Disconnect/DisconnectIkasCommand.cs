using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Ikas.Disconnect;

/// <summary>Forgets the tenant's ikas credentials. Nothing else is stored, so nothing else is lost.</summary>
public sealed record DisconnectIkasCommand : ICommand, ITenantScoped;

internal sealed class DisconnectIkasCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DisconnectIkasCommand>
{
    public async Task<Result> Handle(DisconnectIkasCommand request, CancellationToken cancellationToken)
    {
        // Idempotent: a second tap, or a disconnect from a second tab, finds nothing to remove and is still a success.
        await context
            .MarketplaceConnections.Where(c => c.Channel == MarketplaceChannel.Ikas)
            .ExecuteDeleteAsync(cancellationToken);

        return Result.Success();
    }
}
