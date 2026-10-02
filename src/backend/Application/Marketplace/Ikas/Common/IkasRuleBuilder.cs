using KuyumSmart.Domain.Invoicing;

namespace KuyumSmart.Application.Marketplace.Ikas.Common;

/// <summary>Rules on what a request names of ikas's, for every feature that reads or invoices an order.</summary>
public static class IkasRuleBuilder
{
    /// <summary>
    /// The id ikas gave an order — bounded by the column an invoiced order's id is kept in
    /// (<see cref="OrderInvoice.ExternalOrderIdMaxLength"/>).
    /// </summary>
    public static IRuleBuilderOptions<T, string> IkasOrderId<T>(this IRuleBuilder<T, string> rule, ILocalizer localizer) =>
        rule.NotEmpty().MaximumLength(OrderInvoice.ExternalOrderIdMaxLength).WithName(localizer["PropertyName.OrderId"]);
}
