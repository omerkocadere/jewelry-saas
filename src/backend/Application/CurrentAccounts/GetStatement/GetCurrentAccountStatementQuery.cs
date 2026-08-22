using KuyumSmart.Application.CurrentAccounts.Common;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Customers;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.GetStatement;

/// <summary>
/// The account statement (cari ekstre) a customer is handed when they ask "bende ne kadar kaldı".
/// </summary>
/// <param name="Unit">
/// One register per statement. A gram statement and a lira statement are two documents, and printing
/// one under the other's heading is how a customer is told they owe 12,000 lira instead of 12 grams.
/// </param>
/// <param name="To">Inclusive. A movement posted at 14:00 on the last day belongs on the page.</param>
public sealed record GetCurrentAccountStatementQuery(
    int CustomerId,
    SettlementUnit Unit,
    DateTimeOffset From,
    DateTimeOffset To
) : IQuery<CurrentAccountStatementDto>, ITenantScoped;

internal sealed class GetCurrentAccountStatementQueryHandler(IApplicationDbContext context)
    : IQueryHandler<GetCurrentAccountStatementQuery, CurrentAccountStatementDto>
{
    public async Task<Result<CurrentAccountStatementDto>> Handle(
        GetCurrentAccountStatementQuery request,
        CancellationToken cancellationToken
    )
    {
        var customer = await context
            .Customers.AsNoTracking()
            .Where(c => c.Id == request.CustomerId)
            .Select(c => new { c.FullName, AccountId = (int?)c.CurrentAccount!.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (customer is null)
            return Result.Failure<CurrentAccountStatementDto>(CustomerErrors.NotFound(request.CustomerId));

        if (customer.AccountId is null)
            return Result.Failure<CurrentAccountStatementDto>(CurrentAccountErrors.NotFound(request.CustomerId));

        var ledger = context.CurrentAccountEntries.AsNoTracking()
            .Where(e => e.CurrentAccountId == customer.AccountId && e.Unit == request.Unit);

        // Summed in SQL, not walked: a customer of ten years has thousands of entries and none of them
        // belong on this page — only the one number they add up to.
        var openingBalance = await ledger
            .Where(e => e.OccurredAt < request.From)
            .SumAsync(e => (decimal?)e.Amount, cancellationToken) ?? 0m;

        var entries = await ledger
            .Where(e => e.OccurredAt >= request.From && e.OccurredAt < request.To.AddDays(1))
            .ToListAsync(cancellationToken);

        var statement = StatementBuilder.Build(request.Unit, openingBalance, entries);

        return Result.Success(
            new CurrentAccountStatementDto(
                request.CustomerId,
                customer.FullName,
                statement.Unit,
                request.From,
                request.To,
                statement.OpeningBalance,
                [
                    .. statement.Lines.Select(l => new StatementLineDto(
                        l.OccurredAt,
                        l.EntryType,
                        l.Description,
                        l.ActorFullName,
                        l.Debit,
                        l.Credit,
                        l.RunningBalance
                    )),
                ],
                statement.TotalDebit,
                statement.TotalCredit,
                statement.ClosingBalance
            )
        );
    }
}
