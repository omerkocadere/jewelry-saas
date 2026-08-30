using KuyumSmart.Domain.Products;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Shared validation rules for product create and update commands.
/// Subclasses only need to declare their command-specific rules.
/// </summary>
public abstract class ProductCommandValidatorBase<TCommand> : AbstractValidator<TCommand>
    where TCommand : IProductFormCommand
{
    private const string EnumInvalidKey = "Validation.Enum.Invalid";

    protected ProductCommandValidatorBase(ImageOptions options, ILocalizer localizer)
    {
        RuleFor(x => x.CustomBarcode).MaximumLength(50).WithName(localizer["PropertyName.CustomBarcode"]);

        RuleFor(x => x.PricingMode)
            .IsInEnum()
            .WithMessage(localizer[EnumInvalidKey])
            .WithName(localizer["PropertyName.PricingMode"]);

        When(
            x => x.PricingMode == PricingMode.GramBased,
            () =>
            {
                RuleFor(x => x.MetalType)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer[EnumInvalidKey])
                    .WithName(localizer["PropertyName.MetalType"]);

                RuleFor(x => x.Purity)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer["Validation.Purity.Invalid"])
                    .WithName(localizer["PropertyName.Purity"]);

                RuleFor(x => x.GrossWeight)
                    .NotNull()
                    .GreaterThan(0)
                    .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                    .WithMessage(localizer.Format("Validation.Product.Weight.Max", ValidationLimits.MaxTypedAmount))
                    .WithName(localizer["PropertyName.GrossWeight"]);

                RuleFor(x => x.NetWeight)
                    .NotNull()
                    .GreaterThan(0)
                    .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                    .WithMessage(localizer.Format("Validation.Product.Weight.Max", ValidationLimits.MaxTypedAmount))
                    .WithName(localizer["PropertyName.NetWeight"]);

                When(
                    x => x.GrossWeight.HasValue && x.NetWeight.HasValue,
                    () =>
                        RuleFor(x => x.NetWeight!.Value)
                            .LessThanOrEqualTo(x => x.GrossWeight!.Value)
                            .WithMessage(localizer["Validation.Product.NetWeight.ExceedsGrossWeight"])
                            .WithName(localizer["PropertyName.NetWeight"])
                );

                RuleFor(x => x.Workmanship)
                    .NotNull()
                    .InclusiveBetween(0m, 0.999m)
                    .WithMessage(localizer["Validation.Product.Workmanship.Range"])
                    .WithName(localizer["PropertyName.Workmanship"]);
            }
        );

        When(
            x => x.PricingMode == PricingMode.GramBased && x.Purity.HasValue,
            () =>
                RuleFor(x => x.Purity!.Value)
                    .Must((cmd, purity) => purity.IsValidFor(cmd.MetalType))
                    .WithMessage(localizer["Validation.Purity.Invalid"])
                    .WithName(localizer["PropertyName.Purity"])
        );

        When(
            x => x.PricingMode == PricingMode.FixedCost,
            () =>
            {
                RuleFor(x => x.FixedCost)
                    .NotNull()
                    .GreaterThan(0.01m)
                    .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                    .WithMessage(localizer.Format("Validation.FixedCost.Max", ValidationLimits.MaxTypedAmount))
                    .WithName(localizer["PropertyName.FixedCost"]);

                RuleFor(x => x.FixedCostCurrency)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer[EnumInvalidKey])
                    .WithName(localizer["PropertyName.FixedCostCurrency"]);
            }
        );

        RuleFor(x => x.ProfitMargin)
            .GreaterThanOrEqualTo(0m)
            .LessThan(10000m)
            .WithName(localizer["PropertyName.ProfitMargin"]);

        RuleFor(x => x.ProductName).MaximumLength(200).WithName(localizer["PropertyName.ProductName"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(localizer["PropertyName.Description"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.CategoryId.Required"])
            .WithName(localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .WithMessage(localizer["Validation.StoreId.Required"])
            .WithName(localizer["PropertyName.StoreId"]);

        RuleFor(x => x.State)
            .IsInEnum()
            .WithMessage(localizer["Validation.Product.State.Invalid"])
            .WithName(localizer["PropertyName.State"]);

        When(
            x => x.State == ProductState.Sold,
            () =>
            {
                RuleFor(x => x.SoldPrice)
                    .NotNull()
                    .WithMessage(localizer["Validation.SoldPrice.Required"])
                    .GreaterThanOrEqualTo(0.01m)
                    .WithMessage(localizer["Validation.SoldPrice.Required"])
                    .LessThanOrEqualTo(ValidationLimits.MaxTypedAmount)
                    .WithMessage(localizer.Format("Validation.SoldPrice.Max", ValidationLimits.MaxTypedAmount))
                    .WithName(localizer["PropertyName.SoldPrice"]);

                RuleFor(x => x.SoldCurrencyCode)
                    .NotNull()
                    .IsInEnum()
                    .WithMessage(localizer[EnumInvalidKey])
                    .WithName(localizer["PropertyName.SoldCurrencyCode"]);
            }
        );

        RuleFor(x => x.IsPublic).NotNull().WithName(localizer["PropertyName.IsPublic"]);

        When(
            x => x.MeasurementValue.HasValue,
            () =>
                RuleFor(x => x.MeasurementValue!.Value)
                    .GreaterThanOrEqualTo(0m)
                    // 999.99 is the ceiling imposed by the DB column precision decimal(5,2)
                    .LessThanOrEqualTo(999.99m)
                    .WithMessage(localizer["Validation.Product.MeasurementValue.Range"])
                    .WithName(localizer["PropertyName.MeasurementValue"])
        );
    }
}
