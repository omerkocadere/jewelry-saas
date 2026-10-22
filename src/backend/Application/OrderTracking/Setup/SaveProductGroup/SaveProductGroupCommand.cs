using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SaveProductGroup;

/// <summary>
/// Adds a group under a kind (Tasma under Kolye), or renames one. A group moved to another kind leaves the products of
/// the old one. Answers its id.
/// </summary>
public sealed record SaveProductGroupCommand(int? Id, int KindId, string Name, int SortOrder)
    : ICommand<int>,
        ITenantScoped;

internal sealed class SaveProductGroupCommandHandler(IApplicationDbContext context)
    : ICommandHandler<SaveProductGroupCommand, int>
{
    public async Task<Result<int>> Handle(SaveProductGroupCommand request, CancellationToken cancellationToken)
    {
        if (!await context.OrderProductKinds.AnyAsync(k => k.Id == request.KindId, cancellationToken))
            return Result.Failure<int>(OrderTrackingErrors.KindNotFound);

        var name = request.Name.Trim();
        if (
            await context.OrderProductGroups.AnyAsync(
                g => g.KindId == request.KindId && g.Name == name && g.Id != request.Id,
                cancellationToken
            )
        )
            return Result.Failure<int>(OrderTrackingErrors.DuplicateName);

        OrderProductGroup group;
        if (request.Id is { } id)
        {
            var found = await context.OrderProductGroups.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);
            if (found is null)
                return Result.Failure<int>(OrderTrackingErrors.GroupNotFound);
            group = found;

            // A group belongs to one kind: moved, it leaves the products that are not of its new kind.
            if (group.KindId != request.KindId)
            {
                var members = await context
                    .OrderCatalogProducts.Include(p => p.Groups)
                    .Where(p => p.Groups.Any(g => g.GroupId == id) && p.KindId != request.KindId)
                    .ToListAsync(cancellationToken);
                foreach (var product in members)
                    product.SetGroups([.. product.Groups.Select(g => g.GroupId).Where(g => g != id)]);
            }

            group.Rename(request.KindId, name, request.SortOrder);
        }
        else
        {
            group = OrderProductGroup.Create(request.KindId, name, request.SortOrder);
            context.OrderProductGroups.Add(group);
        }

        await context.SaveChangesAsync(cancellationToken);
        return group.Id;
    }
}
