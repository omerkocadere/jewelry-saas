using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.CustomerTags.DeleteCustomerTag;

/// <summary>Soft-deletes a customer label.</summary>
/// <remarks>
/// Refused while customers still carry it. Silently stripping a label off two hundred cards is not
/// something a shop can undo, and the chip editor can take it off them first.
/// </remarks>
public sealed record DeleteCustomerTagCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.CustomerTags];
}

internal sealed class DeleteCustomerTagCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteCustomerTagCommand>
{
    public async Task<Result> Handle(DeleteCustomerTagCommand request, CancellationToken cancellationToken)
    {
        var tag = await context.CustomerTags.FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tag is null)
            return Result.Failure(CustomerErrors.TagNotFound(request.Id));

        if (await context.CustomerTagLinks.AnyAsync(l => l.CustomerTagId == request.Id, cancellationToken))
            return Result.Failure(CustomerErrors.TagInUse);

        context.CustomerTags.Remove(tag);
        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
