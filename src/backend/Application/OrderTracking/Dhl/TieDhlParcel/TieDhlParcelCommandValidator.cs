namespace KuyumSmart.Application.OrderTracking.Dhl.TieDhlParcel;

public sealed class TieDhlParcelCommandValidator : AbstractValidator<TieDhlParcelCommand>
{
    /// <summary>
    /// Orders one parcel may be tied to: two customers' orders in one box is the case seen, and a person ticks them by
    /// hand, so a handful is already more than a box holds.
    /// </summary>
    public const int MaxOrders = 10;

    public TieDhlParcelCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.ParcelId).GreaterThan(0).WithName(localizer["PropertyName.DhlParcel"]);

        RuleFor(x => x.OrderIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(ids => ids.Count <= MaxOrders)
            .WithMessage(localizer.Format("Validation.OrderTracking.Dhl.Orders.TooMany", MaxOrders))
            .Must(ids => ids.Distinct().Count() == ids.Count)
            .WithMessage(localizer["Validation.OrderTracking.Dhl.Orders.Duplicate"])
            .WithName(localizer["PropertyName.Orders"]);
        RuleForEach(x => x.OrderIds).GreaterThan(0).WithName(localizer["PropertyName.Orders"]);
    }
}
