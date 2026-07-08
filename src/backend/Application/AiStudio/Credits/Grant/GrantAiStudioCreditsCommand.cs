using KuyumSmart.Domain.AiStudio.Credits;

namespace KuyumSmart.Application.AiStudio.Credits.Grant;

/// <summary>
/// Gifts AI Studio credits to a tenant — no money involved (contrast <c>CreateCreditPurchaseCommand</c>,
/// which journals a Payment). Mints a promo <see cref="CreditLot"/> and its PromoGrant ledger entry in one
/// transaction. SuperAdmin-only — the "give a gift" action on the subscription-view credit wallet, for
/// goodwill gestures, campaign top-ups and sales incentives ("üyelere özel hediye", user decision a+b).
/// Returns the new lot id.
/// </summary>
public sealed record GrantAiStudioCreditsCommand(int TenantId, int Credits, int ValidityDays, string? Note = null)
    : ICommand<int>;

internal sealed class GrantAiStudioCreditsCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<GrantAiStudioCreditsCommand, int>
{
    public async Task<Result<int>> Handle(GrantAiStudioCreditsCommand request, CancellationToken cancellationToken)
    {
        var tenantExists = await dbContext.Tenants.AnyAsync(t => t.Id == request.TenantId, cancellationToken);
        if (!tenantExists)
            return Result.Failure<int>(CreditErrors.TenantNotFound(request.TenantId));

        var now = timeProvider.GetUtcNow();

        // Lot + ledger commit together in one round-trip (mirrors the purchase flow, minus the Payment — a
        // gift has no money journal entry by definition; the PromoGrant transaction type IS its audit trail).
        return await dbContext.ExecuteInTransactionAsync<int>(
            async ct =>
            {
                // Explicit TenantId: granted by SuperAdmin on behalf of a tenant, so the interceptor's
                // current-user tenant derivation must not apply. UnitPrice 0 — gifted credits are free.
                var (lot, transaction) = CreditGrant.Create(
                    request.TenantId,
                    request.Credits,
                    now,
                    request.ValidityDays,
                    CreditSource.Promo,
                    new CreditLotSnapshot("Hediye kredisi", UnitPrice: 0m, PaymentId: null),
                    description: request.Note
                );

                dbContext.CreditLots.Add(lot);
                dbContext.CreditTransactions.Add(transaction);
                await dbContext.SaveChangesAsync(ct);

                return Result.Success(lot.Id);
            },
            cancellationToken
        );
    }
}
