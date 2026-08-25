using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.Tenants.UpdateVaultTransferApproval;

/// <summary>
/// Sets how much ceremony this shop wants around moving value between its own drawers.
/// </summary>
/// <remarks>
/// A tenant setting rather than a per-transfer choice: it is a statement about how much the shop's
/// staff are trusted, and letting the person starting a transfer pick their own level of scrutiny
/// would make the strictest mode mean nothing.
/// </remarks>
public sealed record UpdateVaultTransferApprovalCommand(VaultTransferApprovalMode Mode)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantSettings];
}

internal sealed class UpdateVaultTransferApprovalCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateVaultTransferApprovalCommand>
{
    public async Task<Result> Handle(UpdateVaultTransferApprovalCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantSettings.SingleAsync(cancellationToken);

        settings.VaultTransferApprovalMode = request.Mode;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
