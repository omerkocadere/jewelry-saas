using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.UpdateCurrency;

/// <summary>
/// Allows a TenantAdmin to change the display currency for their organisation.
/// Prices remain stored in TRY internally; this preference drives display-time conversion.
/// </summary>
public sealed record UpdateTenantCurrencyCommand(DisplayCurrency Currency) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantSettings];
}

public class UpdateTenantCurrencyCommandHandler(IApplicationDbContext dbContext)
    : ICommandHandler<UpdateTenantCurrencyCommand>
{
    public async Task<Result> Handle(UpdateTenantCurrencyCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantSettings.SingleAsync(cancellationToken);

        settings.PreferredCurrency = request.Currency;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
