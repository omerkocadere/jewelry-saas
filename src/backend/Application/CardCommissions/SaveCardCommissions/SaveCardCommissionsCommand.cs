using KuyumSmart.Application.CardCommissions.Common;
using KuyumSmart.Application.Vaults.Common;
using KuyumSmart.Domain.Banking;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Vaults;

namespace KuyumSmart.Application.CardCommissions.SaveCardCommissions;

/// <summary>
/// Replaces the commission sheets for the terminals named in the request.
/// </summary>
/// <remarks>
/// <para><b>Whole sheets, not a patch.</b> A bank's runs are read together — the tenant compares 3
/// taksit against 6 before deciding what to offer — and landing half an edit leaves a counter
/// quoting a spread nobody chose. The screen sends every row it is showing.</para>
///
/// <para><b>A missing row is a deletion.</b> There is no default rate to fall back to, so unlike the
/// valuation sheet nothing is "equal to the fallback and therefore dropped": a row absent from the
/// request means the tenant stopped offering that run, and the counter must stop offering it too.</para>
///
/// <para>Only the accounts named are touched. A tenant editing one terminal cannot be made to resend
/// the others, and a concurrent edit to a different bank is not something to lose.</para>
/// </remarks>
public sealed record SaveCardCommissionsCommand(IReadOnlyList<CardCommissionSheetInput> Sheets)
    : ICommand,
        ITenantScoped,
        ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.CardCommissions];
}

/// <summary>One terminal's sheet as the tenant submits it.</summary>
/// <remarks>
/// <para>Its own shape rather than the query's <c>BankCardCommissionsDto</c>, which it used to reuse.
/// That DTO carries <c>BankAccountName</c> for the screen's benefit; the handler never reads it and
/// the validator never checks it, so the generated client required every caller to send back a
/// display string the server discards — and a client sending the <i>wrong</i> name was accepted in
/// silence, which makes the contract lie about what is authoritative here.</para>
///
/// <para>It also uncoupled the two directions: a field added to the read shape for the admin screen
/// would otherwise have changed what the write endpoint accepts.</para>
/// </remarks>
public sealed record CardCommissionSheetInput(int VaultId, IReadOnlyList<CardCommissionRowDto> Rows);

internal sealed class SaveCardCommissionsCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveCardCommissionsCommand>
{
    public async Task<Result> Handle(SaveCardCommissionsCommand request, CancellationToken cancellationToken)
    {
        var accountIds = request.Sheets.Select(s => s.VaultId).Distinct().ToList();

        // The tenant filter is what makes this safe: an id belonging to another tenant simply is not
        // found, and the request is refused rather than quietly writing a sheet nobody can see.
        var known = await context
            .Vaults.BankAccounts()
            .Where(v => accountIds.Contains(v.Id))
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

        if (known.Count != accountIds.Count)
            return Result.Failure(SaleErrors.BankAccountNotFound(accountIds.Except(known).First()));

        var existing = await context
            .CardCommissionRates.Where(r => accountIds.Contains(r.VaultId))
            .ToListAsync(cancellationToken);

        var byAccount = existing.ToLookup(r => r.VaultId);

        foreach (var sheet in request.Sheets)
        {
            var current = byAccount[sheet.VaultId].ToDictionary(r => r.Instalments);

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
                        VaultId = sheet.VaultId,
                        Instalments = row.Instalments,
                        Rate = row.Rate,
                    }
                );
            }

            // Whatever the sheet no longer lists, the tenant no longer offers.
            context.CardCommissionRates.RemoveRange(current.Values);
        }

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
