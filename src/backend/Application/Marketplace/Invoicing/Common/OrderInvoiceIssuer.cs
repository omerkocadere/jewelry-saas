using KuyumSmart.Application.Common.Interfaces.Marketplace;
using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Marketplace.Ikas.Common;
using KuyumSmart.Application.Marketplace.Invoicing.Closures;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Application.Marketplace.Invoicing.Common;

/// <summary>
/// An ikas order on its way to an invoice — for the owner's button and the automatic run alike: read from the shop's
/// store, figured under the shop's settings, and handed to the issuer.
/// </summary>
/// <remarks>The shop is always named, never read from a session: the automatic run has none.</remarks>
public sealed class OrderInvoiceIssuer(
    InvoiceIssuer issuer,
    IIkasClient ikas,
    IkasCredentialsReader ikasCredentials,
    IApplicationDbContext context
)
{
    /// <summary>The order as its invoice reads it, from the shop's ikas store as it is now.</summary>
    public async Task<Result<IkasInvoiceSource>> ReadOrderAsync(
        int tenantId,
        string orderId,
        CancellationToken cancellationToken
    )
    {
        var credentials = await ikasCredentials.ReadAsync(tenantId, cancellationToken);
        return credentials.IsFailure
            ? Result.Failure<IkasInvoiceSource>(credentials.Error)
            : await ikas.GetInvoiceSourceAsync(credentials.Value, orderId, cancellationToken);
    }

    /// <summary>The order's invoice in <paramref name="mode"/>, tracked — or null.</summary>
    public Task<Invoice?> FindAsync(
        int tenantId,
        string orderId,
        InvoicingMode mode,
        CancellationToken cancellationToken
    ) => issuer.FindForOrderAsync(tenantId, MarketplaceChannel.Ikas, orderId, mode, cancellationToken);

    /// <summary>The order's invoice in the shop's current mode, tracked — or null. For the owner's commands on it.</summary>
    public async Task<Invoice?> FindInShopModeAsync(int tenantId, string orderId, CancellationToken cancellationToken)
    {
        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);
        return await FindAsync(tenantId, orderId, mode, cancellationToken);
    }

    /// <summary>
    /// Saves the owner's change to <paramref name="invoice"/> and answers with its state — or with
    /// <paramref name="refused"/>, the error the command's own check gives, when the row moved between the read and the
    /// write: the same press from another tab, or the run or the closure check changing it meanwhile. A read a moment
    /// later would have refused the change the same way.
    /// </summary>
    public async Task<Result<InvoiceStateDto>> SaveChangeAsync(
        Invoice invoice,
        Error refused,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Result.Failure<InvoiceStateDto>(refused);
        }

        return InvoiceStateDto.From(invoice);
    }

    /// <summary>Invoices <paramref name="order"/> in the shop's mode (<see cref="InvoiceIssuer.IssueAsync"/>).</summary>
    /// <param name="laborSharePercent">The share to invoice it at (<see cref="OrderInvoiceDraft.Prepare"/>); left empty, the shop's own.</param>
    public Task<Result<Invoice>> IssueAsync(
        int tenantId,
        InvoicingSettings settings,
        IkasInvoiceSource order,
        InvoiceOrigin origin,
        decimal? laborSharePercent,
        CancellationToken cancellationToken
    ) =>
        issuer.IssueAsync(
            settings,
            OrderInvoiceDraft.SourceOf(tenantId, order),
            () => Figure(settings, order, laborSharePercent),
            origin,
            cancellationToken
        );

    /// <summary>The PDF <see cref="IssueAsync"/> would issue for <paramref name="order"/> now (<see cref="InvoiceIssuer.PreviewAsync"/>).</summary>
    public Task<Result<byte[]>> PreviewAsync(
        int tenantId,
        InvoicingSettings settings,
        IkasInvoiceSource order,
        decimal? laborSharePercent,
        CancellationToken cancellationToken
    ) =>
        issuer.PreviewAsync(
            settings,
            OrderInvoiceDraft.SourceOf(tenantId, order),
            () => Figure(settings, order, laborSharePercent),
            cancellationToken
        );

    private static Result<InvoiceDraft> Figure(
        InvoicingSettings settings,
        IkasInvoiceSource order,
        decimal? laborSharePercent
    )
    {
        var prepared = OrderInvoiceDraft.Prepare(settings, order, laborSharePercent);
        return prepared.IsFailure ? Result.Failure<InvoiceDraft>(prepared.Error) : prepared.Value.Invoice;
    }

    /// <summary>
    /// An order ikas closed in part that nothing here tried yet, recorded as the automatic run records one
    /// (<see cref="InvoicingErrors.OrderPartlyClosed"/>) — so the owner's "invoiced elsewhere", which its refusal tells
    /// them to press, has a row to mark. A shop invoicing by hand never has the run make one.
    /// </summary>
    /// <returns>
    /// The order's row in the shop's mode — this one, or one claimed meanwhile; <see cref="InvoicingErrors.NotInvoiced"/>
    /// for an order nothing of which was closed, <see cref="InvoicingErrors.NotUnresolved"/> for one closed whole, which
    /// needs no invoice from anywhere.
    /// </returns>
    public async Task<Result<Invoice>> RecordPartlyClosedAsync(
        int tenantId,
        string orderId,
        CancellationToken cancellationToken
    )
    {
        var order = await ReadOrderAsync(tenantId, orderId, cancellationToken);
        if (order.IsFailure)
            return Result.Failure<Invoice>(order.Error);

        var closure = OrderClosureRules.Of(order.Value);
        if (closure is null)
            return Result.Failure<Invoice>(InvoicingErrors.NotInvoiced);
        if (closure.Value.IsFull())
            return Result.Failure<Invoice>(InvoicingErrors.NotUnresolved);

        var mode = await context.GetInvoicingModeAsync(tenantId, cancellationToken);
        var row =
            await RecordUnissuableAsync(
                tenantId,
                mode,
                order.Value,
                InvoiceOrigin.Manual,
                InvoicingErrors.OrderPartlyClosed,
                cancellationToken
            ) ?? await FindAsync(tenantId, orderId, mode, cancellationToken);

        return row is null ? Result.Failure<Invoice>(InvoicingErrors.NotInvoiced) : Result.Success(row);
    }

    /// <summary>
    /// Records that <paramref name="order"/> cannot be invoiced as it stands, unless it already has a row
    /// (<see cref="InvoiceIssuer.RecordUnissuableAsync"/>).
    /// </summary>
    public Task<Invoice?> RecordUnissuableAsync(
        int tenantId,
        InvoicingMode mode,
        IkasInvoiceSource order,
        InvoiceOrigin origin,
        Error reason,
        CancellationToken cancellationToken
    ) =>
        issuer.RecordUnissuableAsync(
            OrderInvoiceDraft.SourceOf(tenantId, order),
            mode,
            origin,
            reason,
            OrderClosureRules.Of(order),
            cancellationToken
        );
}
