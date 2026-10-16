using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.DeleteProductKind;

/// <summary>Removes a kind no product and no group uses any more.</summary>
public sealed record DeleteProductKindCommand(int Id) : ICommand, ITenantScoped;

internal sealed class DeleteProductKindCommandHandler(IApplicationDbContext context)
    : ICommandHandler<DeleteProductKindCommand>
{
    public async Task<Result> Handle(DeleteProductKindCommand request, CancellationToken cancellationToken)
    {
        var kind = await context.OrderProductKinds.FirstOrDefaultAsync(k => k.Id == request.Id, cancellationToken);
        if (kind is null)
            return Result.Failure(OrderTrackingErrors.KindNotFound);

        if (
            await context.OrderCatalogProducts.AnyAsync(p => p.KindId == request.Id, cancellationToken)
            || await context.OrderProductGroups.AnyAsync(g => g.KindId == request.Id, cancellationToken)
        )
            return Result.Failure(OrderTrackingErrors.KindInUse);

        context.OrderProductKinds.Remove(kind);
        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
