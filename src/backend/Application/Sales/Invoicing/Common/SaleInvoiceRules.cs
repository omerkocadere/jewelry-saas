using System.Linq.Expressions;
using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Sales.Invoicing.Common;

/// <summary>What of a fiş decides whether it can be invoiced — little enough to be read for a page of them at once.</summary>
/// <param name="ItemKinds">What each line the customer took away is made of; <c>null</c> for a barcoded piece.</param>
/// <param name="TenderKinds">What each thing the customer handed over is made of.</param>
public sealed record SaleInvoiceFacts(
    SaleDocumentStatus Status,
    bool HasCounterparty,
    DisplayCurrency Currency,
    IReadOnlyCollection<ValuableKind?> ItemKinds,
    IReadOnlyCollection<ValuableKind> TenderKinds
)
{
    public static SaleInvoiceFacts Of(SaleDocument document) =>
        new(
            document.Status,
            document.CounterpartyId is not null,
            document.Currency,
            [.. document.Items.Select(item => item.Kind)],
            [.. document.Tenders.Select(tender => tender.Kind)]
        );

    /// <summary>Something that is not money left the counter: the customer took goods away.</summary>
    public bool SoldGoods => ItemKinds.Any(kind => kind.ItemToGoodsKind() is not null);

    /// <summary>
    /// A sale that stands — goods sold, the fiş not cancelled — whether or not it can be invoiced: the fiş whose invoice
    /// somebody would look for, and be told why there is none.
    /// </summary>
    public bool IsASale => Status == SaleDocumentStatus.Completed && SoldGoods;
}

/// <summary>
/// Which fişler are invoiced from here: a plain sale, to a customer, in lira.
/// </summary>
/// <remarks>
/// <para><b>A fiş has no type</b> — sale, purchase and exchange are one shape (<see cref="SaleDocument"/>) — so whether
/// it is a sale is read off what crossed the counter: goods went out, and nothing but money came in. Money leaving the
/// drawer is an item line too (change, or cash paid for hurda), which is why "the customer took something" is not the
/// question; "something that is not money left" is.</para>
/// <para><b>One rule, asked in two places</b>: the list, to say which fişler can still be invoiced, and the issue, which
/// must agree with what the list offered. The order is the order a person would give the reasons in.</para>
/// </remarks>
public static class SaleInvoiceRules
{
    /// <summary>Why the fiş is not invoiced — or <c>null</c> when it is.</summary>
    public static Error? Refusal(SaleInvoiceFacts fis)
    {
        if (fis.Status != SaleDocumentStatus.Completed)
            return InvoicingErrors.SaleCancelled;

        if (!fis.HasCounterparty)
            return InvoicingErrors.SaleCounterpartyRequired;

        if (fis.Currency != DisplayCurrency.TRY)
            return InvoicingErrors.UnsupportedCurrency(fis.Currency.ToString());

        if (fis.TenderKinds.Any(kind => kind.ToGoodsKind() is not null))
            return InvoicingErrors.SaleNotASale;

        return fis.SoldGoods ? null : InvoicingErrors.SaleNothingSold;
    }

    /// <summary>
    /// The half of <see cref="Refusal"/> a fiş's header answers by itself — it stands, it names a customer, it is in
    /// lira — written so that a query can run it.
    /// </summary>
    /// <remarks>
    /// For a page of fişler: one its header refuses is refused whatever its lines hold, so its lines are not read. A
    /// mirror of the three checks <see cref="Refusal"/> opens with and never a second rule — <see cref="Refusal"/> is
    /// still asked of every fiş this lets through — and <c>SaleInvoiceRulesTests</c> holds the two to each other over
    /// every status and every currency.
    /// </remarks>
    public static readonly Expression<Func<SaleDocument, bool>> HeaderAllows = fis =>
        fis.Status == SaleDocumentStatus.Completed && fis.CounterpartyId != null && fis.Currency == DisplayCurrency.TRY;
}
