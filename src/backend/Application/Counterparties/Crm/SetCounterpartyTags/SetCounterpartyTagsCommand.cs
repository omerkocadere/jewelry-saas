using KuyumSmart.Application.Counterparties.Common;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Counterparties.Crm.SetCounterpartyTags;

/// <summary>Sets a customer's tags to exactly this list — what the chip editor on the card sends.</summary>
public sealed record SetCounterpartyTagsCommand(int CounterpartyId, IReadOnlyList<int> TagIds) : ICommand, ITenantScoped;

internal sealed class SetCounterpartyTagsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SetCounterpartyTagsCommand>
{
    public async Task<Result> Handle(SetCounterpartyTagsCommand request, CancellationToken cancellationToken)
    {
        var counterparty = await context
            .Counterparties.VisibleTo(currentUser)
            .Include(c => c.TagLinks)
            .FirstOrDefaultAsync(c => c.Id == request.CounterpartyId, cancellationToken);

        if (counterparty is null)
            return Result.Failure(CounterpartyErrors.NotFound(request.CounterpartyId));

        var applied = await CounterpartyTagAssignment.ApplyAsync(context, counterparty, request.TagIds, cancellationToken);
        if (applied.IsFailure)
            return applied;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
