using KuyumSmart.Application.CardCommissions.Common;
using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Application.CardCommissions.SaveCardCommissions;

/// <summary>
/// Replaces the commission sheets for the terminals named in the request.
/// </summary>
/// <remarks>
/// <para><b>Whole sheets, not a patch.</b> A bank's runs are read together — the shop compares 3
/// taksit against 6 before deciding what to offer — and landing half an edit leaves a counter
/// quoting a spread nobody chose. The screen sends every row it is showing.</para>
///
/// <para><b>A missing row is a deletion.</b> There is no default rate to fall back to, so unlike the
/// valuation sheet nothing is "equal to the fallback and therefore dropped": a row absent from the
/// request means the shop stopped offering that run, and the counter must stop offering it too.</para>
///
/// <para>Only the accounts named are touched. A shop editing one terminal cannot be made to resend
/// the others, and a concurrent edit to a different bank is not something to lose.</para>
/// </remarks>
public sealed record SaveCardCommissionsCommand(IReadOnlyList<BankCardCommissionsDto> Sheets)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.CardCommissions];
}

internal sealed class SaveCardCommissionsCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveCardCommissionsCommand>
{
    public async Task<Result> Handle(SaveCardCommissionsCommand request, CancellationToken cancellationToken)
    {
        var accountIds = request.Sheets.Select(s => s.BankAccountId).Distinct().ToList();

        // The tenant filter is what makes this safe: an id belonging to another shop simply is not
        // found, and the request is refused rather than quietly writing a sheet nobody can see.
        var known = await context
            .BankAccounts.Where(a => accountIds.Contains(a.Id))
            .Select(a => a.Id)
            .ToListAsync(cancellationToken);

        if (known.Count != accountIds.Count)
            return Result.Failure(SaleErrors.BankAccountNotFound(accountIds.Except(known).First()));

        var existing = await context
            .CardCommissionRates.Where(r => accountIds.Contains(r.BankAccountId))
            .ToListAsync(cancellationToken);

        foreach (var sheet in request.Sheets)
        {
            var current = existing.Where(r => r.BankAccountId == sheet.BankAccountId).ToDictionary(r => r.Instalments);

            foreach (var row in sheet.Rows)
            {
                if (current.Remove(row.Instalments, out var saved))
                {
                    saved.Rate = row.Rate;
                    continue;
                }

                context.CardCommissionRates.Add(
                    new CardCommissionRate
                    {
                        BankAccountId = sheet.BankAccountId,
                        Instalments = row.Instalments,
                        Rate = row.Rate,
                    }
                );
            }

            // Whatever the sheet no longer lists, the shop no longer offers.
            context.CardCommissionRates.RemoveRange(current.Values);
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
