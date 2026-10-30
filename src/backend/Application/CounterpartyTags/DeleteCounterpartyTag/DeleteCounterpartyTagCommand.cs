using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.CounterpartyTags.DeleteCounterpartyTag;

/// <summary>Soft-deletes a card label.</summary>
/// <remarks>
/// Refused while a card still carries it. Silently stripping a label off two hundred cards is not
/// something a tenant can undo, and the chip editor can take it off them first. A deleted card does not
/// count: it keeps its join rows, and a label held only by cards nobody can open would otherwise
/// never be deletable, with nothing left to take it off.
/// </remarks>
public sealed record DeleteCounterpartyTagCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCounterpartyTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCounterpartyTagCommand>
{
    public async Task<Result> Handle(DeleteCounterpartyTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await context.CounterpartyTags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tag is null)
            return Result.Failure(CounterpartyErrors.TagNotFound(request.Id));

        // Through the cards, not the join rows. Every card, supplier's or customer's: the policy admits
        // only those who may see them all.
        var cards = await context.Counterparties.CountAsync(
            c => c.TagLinks.Any(l => l.CounterpartyTagId == request.Id),
            cancellationToken
        );

        if (cards > 0)
            return Result.Failure(CounterpartyErrors.TagInUse(tag.Name, cards));

        context.CounterpartyTags.Remove(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
