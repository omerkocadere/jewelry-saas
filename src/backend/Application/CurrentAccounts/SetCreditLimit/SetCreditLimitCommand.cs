using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.CurrentAccounts.SetCreditLimit;

/// <summary>Sets — or clears — the risk limit on a customer's account.</summary>
/// <param name="Limit"><c>null</c> removes the limit. The default state; most customers never get one.</param>
/// <param name="Unit">
/// Which register the limit is in. A shop that caps lira exposure has said nothing about gold, and a
/// limit without a unit cannot be checked against anything.
/// </param>
public sealed record SetCreditLimitCommand(int CustomerId, decimal? Limit, SettlementUnit? Unit)
    : ICommand,
        ITenantScoped;

internal sealed class SetCreditLimitCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SetCreditLimitCommand>
{
    public async Task<Result> Handle(SetCreditLimitCommand request, CancellationToken cancellationToken)
    {
        var account = await context.CurrentAccounts.FirstOrDefaultAsync(
            a => a.CustomerId == request.CustomerId,
            cancellationToken
        );

        if (account is null)
            return Result.Failure(CurrentAccountErrors.NotFound(request.CustomerId));

        account.SetCreditLimit(request.Limit, request.Unit);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
