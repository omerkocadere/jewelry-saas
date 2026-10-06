using KuyumSmart.Application.Customers.Common;
using KuyumSmart.Domain.Customers;

namespace KuyumSmart.Application.Customers.Crm.SetCustomerTags;

/// <summary>Sets a customer's tags to exactly this list — what the chip editor on the card sends.</summary>
public sealed record SetCustomerTagsCommand(int CustomerId, IReadOnlyList<int> TagIds) : ICommand, ITenantScoped;

internal sealed class SetCustomerTagsCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<SetCustomerTagsCommand>
{
    public async Task<Result> Handle(SetCustomerTagsCommand request, CancellationToken cancellationToken)
    {
        var customer = await context
            .Customers.VisibleTo(currentUser)
            .Include(c => c.TagLinks)
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId, cancellationToken);

        if (customer is null)
            return Result.Failure(CustomerErrors.NotFound(request.CustomerId));

        var applied = await CustomerTagAssignment.ApplyAsync(context, customer, request.TagIds, cancellationToken);
        if (applied.IsFailure)
            return applied;

        await context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }
}
