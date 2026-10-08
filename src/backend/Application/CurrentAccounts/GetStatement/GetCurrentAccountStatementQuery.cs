using KuyumSmart.Application.CurrentAccounts.Common;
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
    int CounterpartyId,
    SettlementUnit Unit,
    DateTimeOffset From,
    DateTimeOffset To
) : IQuery<CurrentAccountStatementDto>, ITenantScoped;

internal sealed class GetCurrentAccountStatementQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetCurrentAccountStatementQuery, CurrentAccountStatementDto>
{
    public async Task<Result<CurrentAccountStatementDto>> Handle(
        GetCurrentAccountStatementQuery request,
        CancellationToken cancellationToken
    )
    {
        var loaded = await StatementLoader.LoadAsync(
            context,
            currentUser,
            request.CounterpartyId,
            request.Unit,
            request.From,
            request.To,
            cancellationToken
        );

        if (loaded.IsFailure)
            return Result.Failure<CurrentAccountStatementDto>(loaded.Error);

        var (counterpartyFullName, statement) = loaded.Value;

        return Result.Success(
            new CurrentAccountStatementDto(
                request.CounterpartyId,
                counterpartyFullName,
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
