using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.SetMarketingConsent;

/// <summary>Records the customer's answer on marketing contact (KVKK).</summary>
/// <remarks>
/// <para>Its own command rather than a field on the edit form, so the timestamp always says when
/// consent was actually given — a form carrying the flag along would date it to the last address
/// correction, which is the one thing the stamp exists to disprove.</para>
///
/// <para>Withdrawing consent keeps the previous stamp: the tenant has to be able to show what it relied
/// on, and when that stopped being true.</para>
/// </remarks>
public sealed record SetMarketingConsentCommand(int CounterpartyId, bool Consent) : ICommand, ITenantScoped;

internal sealed class SetMarketingConsentCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<SetMarketingConsentCommand>
{
    public async Task<Result> Handle(SetMarketingConsentCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context
            .Counterparties.VisibleTo(currentUser)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.CounterpartyId));

        counterparty.MarketingConsent = request.Consent;

        if (request.Consent)
            counterparty.MarketingConsentAt = timeProvider.GetUtcNow();

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
