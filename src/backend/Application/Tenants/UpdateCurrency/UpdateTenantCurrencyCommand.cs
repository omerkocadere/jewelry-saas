using KuyumSmart.Domain.Tenants;

namespace KuyumSmart.Application.Tenants.UpdateCurrency;

/// <summary>
/// Allows a TenantAdmin to change the display currency for their organisation.
/// Prices remain stored in TRY internally; this preference drives display-time conversion.
/// </summary>
public record UpdateTenantCurrencyCommand(DisplayCurrency Currency) : ICommand, ITenantScoped;

public class UpdateTenantCurrencyCommandHandler(IApplicationDbContext dbContext, ICurrentUser currentUser)
    : ICommandHandler<UpdateTenantCurrencyCommand>
{
    public async Task<Result> Handle(UpdateTenantCurrencyCommand request, CancellationToken cancellationToken)
    {
        if (!currentUser.TenantId.HasValue)
            return Result.Failure(TenantErrors.TenantContextRequired);

        var tenant = await dbContext
            .Tenants.Where(t => t.Id == currentUser.TenantId.Value)
            .FirstOrDefaultAsync(cancellationToken);

        if (tenant is null)
            return Result.Failure(TenantErrors.NotFound);

        tenant.PreferredCurrency = request.Currency;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
