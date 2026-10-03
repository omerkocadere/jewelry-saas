using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Invoicing.Common;

/// <summary>How an internet sale was paid, in PayFlex's words — an online order's e-Arşiv invoice must say.</summary>
/// <param name="PaymentType">One of PayFlex's: KREDIKARTI/BANKAKARTI, EFT/HAVALE, KAPIDAODEME, ODEMEARACISI, DIGER.</param>
/// <param name="PaymentAgent">The payment intermediary, when there is one.</param>
/// <param name="OtherExplanation">What "DIGER" was — PayFlex requires it with that payment type.</param>
public sealed record OnlinePayment(string PaymentType, DateTimeOffset PaymentDate, string? PaymentAgent, string? OtherExplanation);

/// <summary>
/// The invoice a sale would get — figured, not issued: the preview shows it, and the issuer claims it. Whoever knows the
/// sale makes one: an online order's from the order as its channel has it, a fiş's from the fiş and its customer's card.
/// </summary>
/// <param name="Buyer">The buyer as the sale names them. A test invoice replaces a person with a stand-in later.</param>
/// <param name="SoldAt">When the sale was made: the order placed, or the fiş rung up.</param>
/// <param name="Payment">How an online order was paid. Null for a sale made at the counter — which is what makes it one.</param>
public sealed record InvoiceDraft(InvoicePlan Plan, InvoiceBuyer Buyer, DateTimeOffset SoldAt, OnlinePayment? Payment);
