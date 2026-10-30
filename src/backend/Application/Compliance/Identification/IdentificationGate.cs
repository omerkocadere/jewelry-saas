using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.Compliance.Identification;

public sealed record IdentificationRequest(
    int? CounterpartyId,
    IdentifiedSource Source,
    TransactionSide Side,
    decimal AmountTry,
    DateTimeOffset OccurredAt,
    int? VerificationId,
    LinkedAnswer? LinkedAnswer
);

/// <summary>What the gate decided, for the caller to write onto its transaction and then spend with
/// <see cref="IdentificationGate.SpendAsync"/>.</summary>
/// <param name="Stamp">What the transaction records.</param>
/// <param name="Demand">What was demanded of the counter, when anything was — kept so that a verification lost to a
/// concurrent transaction at spending time is refused with the same question as one refused at the gate.</param>
/// <param name="Covers">The earlier transactions the seller declared linked to this one: they are identified together
/// with it, and stop being counted towards the next question.</param>
public sealed record IdentificationPass(
    IdentificationStamp Stamp,
    IdentificationDemand? Demand,
    IReadOnlyList<LinkedTransaction> Covers
);

/// <summary>Decides whether a transaction may go through as far as identification goes (Tedbirler Yön. md. 5, 22).</summary>
/// <remarks>
/// <para><b>At or over the threshold:</b> a customer must be named and a usable verification of that customer given —
/// otherwise the transaction does not happen (md. 22/1). No owner override.</para>
/// <para><b>Under it:</b> if the customer's earlier transactions of the same side, within the lookback and not yet
/// identified, reach the threshold together with this one, the seller is asked whether they are linked. "Linked" makes
/// it a threshold transaction; "not linked" lets it through and is recorded — but only when the question arose: an
/// answer to a question nobody asked is dropped, not written down as one.</para>
/// <para>Database reads, and the one conditional UPDATE of <see cref="SpendAsync"/>: called inside the transaction that
/// writes the fiş or the entry, which may be replayed.</para>
/// </remarks>
public sealed class IdentificationGate(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IOptions<IdentificationOptions> options
)
{
    /// <summary>Whether identification is ever asked of this card: a customer's is, and so is a transaction that names no
    /// card (it cannot reach the threshold without one). A wholesaler's or a workshop's never is (owner's decision,
    /// 12.10.2026).</summary>
    /// <remarks>Asked before a transaction's lira value is worked out: a payment in grams to a workshop must not need a
    /// rate it has no use for. Never of a tenant the platform turned MASAK off for
    /// (<see cref="TenantSettings.ComplianceEnabled"/>).</remarks>
    public async Task<bool> AppliesToAsync(int? counterpartyId, CancellationToken cancellationToken)
    {
        // The tenant filter narrows this to the session's own tenant.
        if (await context.TenantSettings.AnyAsync(s => !s.ComplianceEnabled, cancellationToken))
            return false;

        if (counterpartyId is not { } cardId)
            return true;

        var role = await context
            .Counterparties.Where(c => c.Id == cardId)
            .Select(c => (CounterpartyRole?)c.Role)
            .FirstOrDefaultAsync(cancellationToken);

        return role is null or CounterpartyRole.Customer;
    }

    public async Task<Result<IdentificationPass>> CheckAsync(
        IdentificationRequest request,
        CancellationToken cancellationToken
    )
    {
        var day = DateOnly.FromDateTime(request.OccurredAt.AtTenant().DateTime);
        var threshold = options.Value.ThresholdTry;

        if (!await AppliesToAsync(request.CounterpartyId, cancellationToken))
            return Passed(request, threshold, null, null, []);

        var reason = request.AmountTry >= threshold ? IdentificationReason.Amount : (IdentificationReason?)null;
        // Taken from the counter only where the question arose: a threshold amount is its own reason, a sale with no card
        // has no earlier transactions, and one whose earlier ones stay under the threshold was asked nothing.
        LinkedAnswer? answer = null;
        IReadOnlyList<LinkedTransaction> linked = [];

        if (reason is null && request.CounterpartyId is { } counterpartyId)
        {
            linked = await EarlierAsync(request, counterpartyId, day, cancellationToken);
            if (linked.Sum(t => t.AmountTry) + request.AmountTry >= threshold)
            {
                if (request.LinkedAnswer is not { } given)
                {
                    return Result.Failure<IdentificationPass>(
                        IdentificationErrors.LinkedQuestion(
                            new IdentificationDemand(threshold, request.AmountTry, IdentificationReason.Linked, linked)
                        )
                    );
                }

                answer = given;
                if (given == LinkedAnswer.Linked)
                    reason = IdentificationReason.Linked;
            }
        }

        if (reason is null)
            return Passed(request, threshold, answer, null, []);

        if (request.CounterpartyId is not { } customer)
            return Result.Failure<IdentificationPass>(IdentificationErrors.CustomerRequired);

        var demand = new IdentificationDemand(threshold, request.AmountTry, reason.Value, linked);
        if (request.VerificationId is not { } verificationId)
            return Result.Failure<IdentificationPass>(IdentificationErrors.Required(demand));

        // Only whether it is usable, never the row: it carries up to 5 MB of evidence the gate has no use for.
        var usable = await context
            .IdentityVerifications.Where(v => v.Id == verificationId)
            .Where(
                IdentityVerification.UsableFor(customer, timeProvider.GetUtcNow(), options.Value.VerificationValidFor)
            )
            .AnyAsync(cancellationToken);
        if (!usable)
            return Result.Failure<IdentificationPass>(IdentificationErrors.VerificationUnusable(demand));

        return Passed(
            request,
            threshold,
            answer,
            demand,
            reason == IdentificationReason.Linked ? linked : [],
            verificationId
        );
    }

    /// <summary>
    /// Spends the verification the check passed, for the transaction that has just been given its id — and covers the
    /// earlier transactions the seller declared linked to it. Inside the same database transaction as the document, so a
    /// refusal further down takes it all back.
    /// </summary>
    /// <remarks>
    /// <b>One conditional UPDATE decides.</b> Two transactions that both read the verification as usable cannot both
    /// spend it: the second UPDATE waits for the first's row lock and then finds the row spent. Loading the row and
    /// marking it, as this did before, let both through — a fiş and a collection could carry one identification.
    /// </remarks>
    /// <returns>A failure — the same <c>Identification.VerificationUnusable</c> the gate gives — when it was lost.</returns>
    public async Task<Result> SpendAsync(
        IdentificationPass pass,
        int? counterpartyId,
        IdentifiedSource source,
        int transactionId,
        CancellationToken cancellationToken
    )
    {
        if (pass.Stamp.VerificationId is not { } verificationId || counterpartyId is not { } customer)
            return Result.Success();

        var spendable = context
            .IdentityVerifications.Where(v => v.Id == verificationId)
            .Where(
                IdentityVerification.UsableFor(customer, timeProvider.GetUtcNow(), options.Value.VerificationValidFor)
            );

        var spent =
            source == IdentifiedSource.Fis
                ? await spendable.ExecuteUpdateAsync(
                    s => s.SetProperty(v => v.SaleDocumentId, transactionId),
                    cancellationToken
                )
                : await spendable.ExecuteUpdateAsync(
                    s => s.SetProperty(v => v.CurrentAccountEntryId, transactionId),
                    cancellationToken
                );

        if (spent != 1)
            return Result.Failure(IdentificationErrors.VerificationUnusable(pass.Demand!));

        await CoverAsync(pass.Covers, verificationId, cancellationToken);
        return Result.Success();
    }

    /// <summary>The earlier transactions a "linked" answer named are identified by this verification too — otherwise the
    /// next small transaction would ask about the same ones again.</summary>
    private async Task CoverAsync(
        IReadOnlyList<LinkedTransaction> covers,
        int verificationId,
        CancellationToken cancellationToken
    )
    {
        var fisIds = covers.Where(c => c.Source == IdentifiedSource.Fis).Select(c => c.Id).ToList();
        if (fisIds.Count > 0)
        {
            await context
                .SaleDocuments.Where(d => fisIds.Contains(d.Id) && d.IdentityVerificationId == null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(d => d.IdentityVerificationId, (int?)verificationId),
                    cancellationToken
                );
        }

        var entryIds = covers.Where(c => c.Source == IdentifiedSource.CurrentAccountEntry).Select(c => c.Id).ToList();
        if (entryIds.Count > 0)
        {
            await context
                .CurrentAccountEntries.Where(e => entryIds.Contains(e.Id) && e.IdentityVerificationId == null)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(e => e.IdentityVerificationId, (int?)verificationId),
                    cancellationToken
                );
        }
    }

    private static IdentificationPass Passed(
        IdentificationRequest request,
        decimal threshold,
        LinkedAnswer? answer,
        IdentificationDemand? demand,
        IReadOnlyList<LinkedTransaction> covers,
        int? verificationId = null
    ) =>
        new(
            new IdentificationStamp(request.AmountTry, request.Side, threshold, answer, verificationId),
            demand,
            covers
        );

    private async Task<IReadOnlyList<LinkedTransaction>> EarlierAsync(
        IdentificationRequest request,
        int counterpartyId,
        DateOnly day,
        CancellationToken cancellationToken
    )
    {
        var from = day.AddDays(-options.Value.LinkedLookbackDays).AtTenantMidnight();

        if (request.Source == IdentifiedSource.Fis)
            return await context
                .SaleDocuments.Where(d =>
                    d.CounterpartyId == counterpartyId
                    && d.Status == SaleDocumentStatus.Completed
                    && d.IdentificationSide == request.Side
                    && d.IdentityVerificationId == null
                    && d.OccurredAt >= from
                )
                .OrderBy(d => d.OccurredAt)
                .ThenBy(d => d.Id)
                .Select(d => new LinkedTransaction(
                    IdentifiedSource.Fis,
                    d.Id,
                    d.DocumentNo,
                    d.OccurredAt,
                    d.IdentificationAmountTry
                ))
                .ToListAsync(cancellationToken);

        var entryType =
            request.Side == TransactionSide.Received
                ? CurrentAccountEntryType.Collection
                : CurrentAccountEntryType.Payment;
        return await context
            .CurrentAccountEntries.Where(e =>
                context.CurrentAccounts.Any(a => a.Id == e.CurrentAccountId && a.CounterpartyId == counterpartyId)
                && e.EntryType == entryType
                && e.IdentificationAmountTry != null
                && e.IdentityVerificationId == null
                && e.OccurredAt >= from
            )
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Select(e => new LinkedTransaction(
                IdentifiedSource.CurrentAccountEntry,
                e.Id,
                null,
                e.OccurredAt,
                e.IdentificationAmountTry!.Value
            ))
            .ToListAsync(cancellationToken);
    }
}
