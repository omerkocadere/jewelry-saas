using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.UpdateCurrency;

/// <summary>
/// Allows a TenantAdmin to change the display currency for their organisation.
/// Prices remain stored in TRY internally; this preference drives display-time conversion.
/// </summary>
public sealed record UpdateTenantCurrencyCommand(DisplayCurrency Currency) : ICommand, ITenantScoped;

public class UpdateTenantCurrencyCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<UpdateTenantCurrencyCommand>,
        ITenantScoped
{
    public async Task<Result> Handle(UpdateTenantCurrencyCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext
            .TenantSettings.Where(s => s.TenantId == currentUser.TenantId!.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (settings is null)
            return Result.Failure(TenantErrors.NotFound);

        settings.PreferredCurrency = request.Currency;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
