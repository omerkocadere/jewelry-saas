using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.CustomerTags.DeleteCustomerTag;

/// <summary>Soft-deletes a card label.</summary>
/// <remarks>
/// Refused while a card still carries it. Silently stripping a label off two hundred cards is not
/// something a shop can undo, and the chip editor can take it off them first. A deleted card does not
/// count: it keeps its join rows, and a label held only by cards nobody can open would otherwise
/// never be deletable, with nothing left to take it off.
/// </remarks>
public sealed record DeleteCustomerTagCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteCustomerTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCustomerTagCommand>
{
    public async Task<Result> Handle(DeleteCustomerTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await context.CustomerTags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tag is null)
            return Result.Failure(CustomerErrors.TagNotFound(request.Id));

        // Through the cards, not the join rows. Every card, supplier's or customer's: the policy admits
        // only those who may see them all.
        if (await context.Customers.AnyAsync(c => c.TagLinks.Any(l => l.CustomerTagId == request.Id), cancellationToken))
            return Result.Failure(CustomerErrors.TagInUse);

        context.CustomerTags.Remove(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
