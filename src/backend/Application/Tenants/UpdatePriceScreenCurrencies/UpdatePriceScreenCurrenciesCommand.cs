using KuyumSmart.Domain.PriceScreens;

namespace KuyumSmart.Application.Tenants.UpdatePriceScreenCurrencies;

/// <summary>Turn the dollar and euro rows on the tenant's price screens on or off.</summary>
/// <remarks>
/// <para><b>On only over the legal notice.</b> The Ministry of Treasury and Finance (February 2026)
/// counts "a board, sign, screen or digital display showing exchange rates" as evidence of unlicensed
/// currency trade by a jeweler. Rows that could cost a tenant a fine of 719,030–3,595,198 TL go on the
/// tenant's screen only after its admin has read that and accepted the responsibility.</para>
///
/// <para><b>The record outlives the switch.</b> Who accepted, and when, is kept when the rows go off
/// again: it is what the tenant can show later, and turning them back on stamps it anew.</para>
/// </remarks>
/// <param name="Show">Whether the screens show foreign notes.</param>
/// <param name="AcceptLegalNotice">The admin has read the notice and accepts the responsibility. Required when <paramref name="Show"/> is true.</param>
public sealed record UpdatePriceScreenCurrenciesCommand(bool Show, bool AcceptLegalNotice)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags =>
        [CacheTags.TenantSettings, CacheTags.PriceScreens];
}

internal sealed class UpdatePriceScreenCurrenciesCommandHandler(
    IApplicationDbContext dbContext,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<UpdatePriceScreenCurrenciesCommand>
{
    public async Task<Result> Handle(UpdatePriceScreenCurrenciesCommand request, CancellationToken cancellationToken)
    {
        // The record names who accepted; in an impersonated session that name would be the owner's.
        if (request.Show && currentUser.ImpersonatorId is not null)
            return Result.Failure(PriceScreenErrors.ImpersonatedConsent);

        var settings = await dbContext.TenantSettings.SingleAsync(cancellationToken);

        settings.ShowCurrenciesOnPriceScreens = request.Show;

        if (request.Show)
        {
            settings.PriceScreenCurrencyConsentAt = timeProvider.GetUtcNow();
            settings.PriceScreenCurrencyConsentBy = currentUser.UserId;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
