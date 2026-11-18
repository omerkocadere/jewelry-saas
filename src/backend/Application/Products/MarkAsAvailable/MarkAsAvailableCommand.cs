using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.MarkAsAvailable;

/// <summary>
/// Puts a piece sold loose back on the shelf.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preconditions:</b>
/// - Product must be in <c>Sold</c> state.
/// - No completed fiş may be holding it — see below.
/// </para>
/// <para>
/// <b>Effects:</b>
/// - Sets <c>State = Active</c> and clears the sale stamp.
/// - Product becomes available for purchase again and is visible in public listings.
/// </para>
///
/// <para><b>The undo for one door only.</b> A sold piece went out either loose — marked sold with no
/// document, where the product row is the entire record — or on a fiş, where the
/// drawer movement and the customer's ledger are the record and only <c>CancelSaleDocumentCommand</c>
/// can take them back out. This command writes the product row and nothing else, so applied to the
/// second kind it put the ring back on the shelf while the fiş stayed completed: the drawer went on
/// holding money for stock the tenant was free to sell again, and every report reading the sale line
/// went on counting a sale whose piece was back in the window. It refuses that piece instead, and
/// names the fiş to cancel.</para>
/// </remarks>
public sealed record MarkAsAvailableCommand(int Id) : ICommand, ITenantScoped, ICacheInvalidating
{
    IReadOnlyCollection<string> ICacheInvalidating.InvalidationTags => [CacheTags.TenantReport, CacheTags.SalesReport];
}

internal sealed class MarkAsAvailableCommandHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : ICommandHandler<MarkAsAvailableCommand>
{
    public async Task<Result> Handle(MarkAsAvailableCommand request, CancellationToken cancellationToken)
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        // Store-scoped roles may only revert their own store's products.
        if ((currentUser.IsStoreStaff || currentUser.IsStockOfficer) && product.StoreId != currentUser.StoreId)
        {
            return Result.Failure(ProductErrors.StoreForbidden);
        }

        // Idempotent: already active — treat as success.
        if (product.State == ProductState.Active)
            return Result.Success();

        if (product.State != ProductState.Sold)
        {
            return Result.Failure(ProductErrors.MarkAsAvailableNotSold(request.Id));
        }

        // After the state checks and before the write: a piece that is not sold at all has no custody
        // to ask about, and being told which fiş holds it would be the wrong answer to "it was never
        // sold". Costs one indexed read on the only path that reaches here — a seller reverting a
        // sale, which is rare beside the reads this same lookup serves on every product screen.
        //
        // The question and its wording live in ProductSaleLookup, beside the custody every product
        // screen reads. This is the only hand that un-sells a piece: the edit form refuses any change
        // to the sale state outright (ProductErrors.SaleStateNotEditable).
        if (await context.CustodyRefusalAsync(request.Id, cancellationToken) is { } refusal)
        {
            return Result.Failure(refusal);
        }

        product.ReturnToStock();

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Someone else changed the piece's state at once and this one lost the race. Retry, do not merge.
            return Result.Failure(ProductErrors.StateChanged);
        }

        return Result.Success();
    }
}
