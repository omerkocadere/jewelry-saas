using KuyumSmart.Domain.AiStudio.Credits;
using KuyumSmart.Domain.Payments;

namespace KuyumSmart.Application.AiStudio.Credits.Purchase;

/// <summary>
/// Records a prepaid credit purchase for a tenant (cash collected offline, like subscription payments).
/// Writes a <see cref="Payment"/> (the money journal entry, <see cref="PaymentPurpose.CreditPurchase"/>),
/// mints a <see cref="CreditLot"/> linked to that payment, and journals a Purchase credit-ledger entry —
/// all in one transaction. SuperAdmin-only — invoked from the subscription-view screen.
/// </summary>
public sealed record CreateCreditPurchaseCommand(
    int TenantId,
    int PackageId,
    PaymentMethod PaymentMethod = PaymentMethod.Manual,
    string? TransactionReference = null,
    string? Notes = null
) : ICommand<int>;

internal sealed class CreateCreditPurchaseCommandHandler(IApplicationDbContext dbContext, TimeProvider timeProvider)
    : ICommandHandler<CreateCreditPurchaseCommand, int>
{
    public async Task<Result<int>> Handle(CreateCreditPurchaseCommand request, CancellationToken cancellationToken)
    {
        var package = await dbContext
            .CreditPackages.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == request.PackageId, cancellationToken);

        if (package is null)
            return Result.Failure<int>(CreditErrors.PackageNotFound(request.PackageId));

        if (!package.IsActive)
            return Result.Failure<int>(CreditErrors.PackageInactive);

        // Idempotency: a tenant cannot record two payments sharing one transaction reference.
        // The filtered unique index on Payments(TenantId, TransactionReference) is the hard guarantee;
        // this pre-check turns the common case into a clean 409 instead of a DbUpdateException.
        if (!string.IsNullOrWhiteSpace(request.TransactionReference))
        {
            var duplicateExists = await dbContext.Payments.AnyAsync(
                p => p.TenantId == request.TenantId && p.TransactionReference == request.TransactionReference,
                cancellationToken
            );

            if (duplicateExists)
                return Result.Failure<int>(CreditErrors.DuplicateTransactionReference);
        }

        var now = timeProvider.GetUtcNow();

        // All-or-nothing: the cash record (Payment), the credit grant (CreditLot) and the ledger entry
        // must commit together. A crash between the writes would otherwise record money without credits
        // (or an orphan lot without its ledger row). Retry-on-failure is enabled, so the manual transaction
        // runs through the execution strategy as a single retriable unit. All work is DB-only, so a
        // transient-failure replay is safe.
        var strategy = dbContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            // Start each retry attempt from clean state so a transient-failure replay can't double-insert.
            // Safe here: the package read above is AsNoTracking, and payment/lot/transaction are built inside.
            dbContext.ChangeTracker.Clear();

            using var transaction = await dbContext.BeginTransactionAsync(cancellationToken);

            // Money journal entry: a credit purchase is real cash collected, so it lives in the single
            // Payment table alongside subscription payments. SubscriptionPeriodId stays null, so it never
            // leaks into period-scoped subscription payment history.
            var payment = new Payment
            {
                TenantId = request.TenantId,
                Purpose = PaymentPurpose.CreditPurchase,
                Amount = package.Price,
                PaidAt = now,
                PaymentMethod = request.PaymentMethod,
                TransactionReference = request.TransactionReference,
                Notes = request.Notes,
            };

            dbContext.Payments.Add(payment);
            await dbContext.SaveChangesAsync(cancellationToken); // assigns payment.Id for the lot link

            // Explicit TenantId: this purchase is recorded by SuperAdmin on behalf of a tenant, so the
            // TenantEntityInterceptor (which derives TenantId from the current user) must not apply.
            var lot = CreditLot.Create(
                request.TenantId,
                package.Credits,
                now,
                now.AddDays(package.ValidityDays),
                CreditSource.Purchase,
                new CreditLotSnapshot(package.Name, package.EffectivePricePerCredit, payment.Id)
            );

            dbContext.CreditLots.Add(lot);
            await dbContext.SaveChangesAsync(cancellationToken); // assigns lot.Id for the ledger reference

            dbContext.CreditTransactions.Add(
                CreditTransaction.Create(
                    request.TenantId,
                    lot.Id,
                    CreditTransactionType.Purchase,
                    package.Credits,
                    reference: $"purchase:{lot.Id}",
                    description: request.Notes
                )
            );
            await dbContext.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return Result.Success(lot.Id);
        });
    }
}
