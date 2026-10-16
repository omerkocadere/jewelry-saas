using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeleteProductGroup;

/// <summary>Removes a group no product sits in any more.</summary>
public sealed record DeleteProductGroupCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteProductGroupCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteProductGroupCommand>
{
    public async Task<Result> Handle(DeleteProductGroupCommand request, CancellationToken cancellationToken)
    {
        var group = await context.OrderProductGroups.FirstOrDefaultAsync(g => g.Id == request.Id, cancellationToken);
        if (group is null)
            return Result.Failure(OrderTrackingErrors.GroupNotFound);

        if (
            await context.OrderCatalogProducts.AnyAsync(
                p => p.Groups.Any(g => g.GroupId == request.Id),
                cancellationToken
            )
        )
            return Result.Failure(OrderTrackingErrors.GroupInUse);

        context.OrderProductGroups.Remove(group);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
