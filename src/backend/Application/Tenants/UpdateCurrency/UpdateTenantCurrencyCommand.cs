using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.UpdateCurrency;

/// <summary>
/// Allows a TenantAdmin to change the display currency for their organisation.
/// Prices remain stored in TRY internally; this preference drives display-time conversion.
/// </summary>
public sealed record UpdateTenantCurrencyCommand(DisplayCurrency Currency) : ICommand, ITenantScoped, ICacheInvalidating
{
    // The sales report with the settings: its revenue is summed in the tenant's currency, so the cached copy
    // is in the old one.
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.TenantSettings, CacheTags.SalesReport];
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
