using KuyumSmart.Application.Common.Interfaces.OrderTracking;
using KuyumSmart.Application.OrderTracking.Common;
using KuyumSmart.Domain.OrderTracking;

namespace KuyumSmart.Application.OrderTracking.Setup.SetVariantMapping;

/// <summary>
/// Files a web-shop variant type under another column. Every value the tenant's orders hold under it moves there at
/// once, and the web orders are read again — the sync rereads everything since the import date.
/// </summary>
public sealed record SetVariantMappingCommand(int Id, LineField Field) : ICommand, ITenantScoped;

/// <remarks>
/// <para><b>The stored values move with the mapping.</b> A piece's choice holds its column, so the size filter can find
/// it by an index. The re-read refiles only the web orders ikas still owns: a web order the tenant marked "Güncellendi"
/// keeps its pieces, and a typed order is never read again. Without the move, a type first met in no column and filed
/// under Boy / ölçü later would leave those orders out of the size filter for good.</para>
/// <para><b>Filed under the letters, a stored value goes to no column.</b> The letters are a piece's free text, not a
/// choice; the value stays on the piece as an option no column takes, and a web order's re-read writes it into its
/// letters.</para>
/// <para><b>The open lists are told here.</b> The move is one statement past the change tracker, so no save says the
/// orders changed (<c>OrderChangeInterceptor</c>), and the re-read that follows finds the values already where the new
/// mapping puts them. The orders whose values moved are said changed once the move is committed — every one, marked,
/// typed or not — with no change to their possible duplicates.</para>
/// </remarks>
internal sealed class SetVariantMappingCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IOrderTrackingSyncScheduler sync,
    IOrderChangeBus changes,
    TimeProvider timeProvider
) : ICommandHandler<SetVariantMappingCommand>
{
    /// <summary>What a filing did: whether the type moved at all, and the orders whose stored values moved with it.</summary>
    private sealed record Filing(bool Moved, IReadOnlyList<int> OrderIds)
    {
        public static readonly Filing Unchanged = new(false, []);
    }

    public async Task<Result> Handle(SetVariantMappingCommand request, CancellationToken cancellationToken)
    {
        var tenantId = currentUser.TenantId!.Value;
        // The mapping and its values change together or not at all: a move without the mapping would file them under a
        // column the tenant never chose.
        var filed = await context.ExecuteInTransactionAsync(ct => FileAsync(request, ct), cancellationToken);
        if (filed.IsFailure)
            return Result.Failure(filed.Error);
        if (!filed.Value.Moved)
            return Result.Success();

        // Said after the commit, so a page that reads its list again finds the new columns. A choice's column is nothing
        // the duplicate rule reads, so no page counts its possible duplicates again for it.
        if (filed.Value.OrderIds.Count > 0)
            changes.Publish(tenantId, new OrdersChanged(filed.Value.OrderIds, DuplicatesMayChange: false));
        sync.RunNow(tenantId);
        return Result.Success();
    }

    private async Task<Result<Filing>> FileAsync(SetVariantMappingCommand request, CancellationToken cancellationToken)
    {
        var mapping = await context.VariantFieldMappings.FirstOrDefaultAsync(
            m => m.Id == request.Id,
            cancellationToken
        );
        if (mapping is null)
            return Result.Failure<Filing>(OrderTrackingErrors.MappingNotFound);
        if (mapping.Field == request.Field)
            return Filing.Unchanged;

        var column = request.Field == LineField.Personalization ? LineField.Ignored : request.Field;
        var name = mapping.VariantTypeName;
        var orderIds = await context
            .TrackedOrders.Where(o => o.Lines.Any(l => l.Choices.Any(c => c.Option == name && c.Field != column)))
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);
        await context
            .TrackedOrderLineChoices.Where(c => c.Option == name && c.Field != column)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Field, column), cancellationToken);

        mapping.MapTo(request.Field);
        var settings = await OrderTrackingSettingsStore.GetOrCreateAsync(
            context,
            timeProvider.GetUtcNow(),
            cancellationToken
        );
        settings.RereadOrders();
        await context.SaveChangesAsync(cancellationToken);
        return new Filing(true, orderIds);
    }
}
