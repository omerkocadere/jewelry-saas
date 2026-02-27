using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Products.UpdateProduct;

public class UpdateProductCommandValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductCommandValidator(IOptions<ImageOptions> imageOptions, IValidationLocalizer localizer)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Id).GreaterThan(0).WithName(_ => localizer["PropertyName.Id"]);

        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).WithName(_ => localizer["PropertyName.Code"]);

        RuleFor(x => x.Purity)
            .IsInEnum()
            .WithMessage(_ => localizer["Validation.Purity.Invalid"])
            .WithName(_ => localizer["PropertyName.Purity"]);

        RuleFor(x => x.WeightInGrams).GreaterThan(0).WithName(_ => localizer["PropertyName.WeightInGrams"]);

        RuleFor(x => x.Cost)
            .InclusiveBetween(0m, 1m)
            .PrecisionScale(18, 3, false)
            .Must((command, cost) => cost >= KaratPurity.GetMultiplier(command.Purity))
            .When(command => Enum.IsDefined(typeof(Karat), command.Purity))
            .WithMessage(
                (command, _) =>
                    localizer.Format(
                        "Validation.Product.Cost.MinKarat",
                        KaratPurity.GetMultiplier(command.Purity).ToString("F3"),
                        KaratPurity.GetDisplayString(command.Purity)
                    )
            )
            .WithName(_ => localizer["PropertyName.Cost"]);

        RuleFor(x => x.ProfitMargin).GreaterThan(0).WithName(_ => localizer["PropertyName.ProfitMargin"]);

        RuleFor(x => x.Description).MaximumLength(500).WithName(_ => localizer["PropertyName.Description"]);

        RuleFor(x => x.CategoryId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.CategoryId.Required"])
            .WithName(_ => localizer["PropertyName.CategoryId"]);

        RuleFor(x => x.StoreId)
            .GreaterThan(0)
            .WithMessage(_ => localizer["Validation.StoreId.Required"])
            .WithName(_ => localizer["PropertyName.StoreId"]);

        RuleFor(x => x.State)
            .IsInEnum()
            .WithMessage(_ => localizer["Validation.Product.State.Invalid"])
            .WithName(_ => localizer["PropertyName.State"]);

        RuleFor(x => x.IsPublic).NotNull().WithName(_ => localizer["PropertyName.IsPublic"]);

        // Image validation (when images provided)
        RuleFor(x => x.NewImages)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage(_ => localizer.Format("Validation.Product.Images.MaxCount", options.MaxImageCount))
            .WithName(_ => localizer["PropertyName.NewImages"]);

        // CRITICAL: Validate total image count (existing kept + new uploaded)
        RuleFor(x => x)
            .Must(cmd =>
            {
                if (cmd.ImageOrder == null || cmd.NewImages == null)
                    return true;

                // Count existing images to keep
                var existingKeepCount = cmd.ImageOrder.Count(item =>
                    item.StartsWith(ImageOrderFormat.ExistingPrefix, StringComparison.Ordinal)
                );

                // Count new images to add
                var newImageCount = cmd.NewImages.Count;

                // Total must not exceed limit
                return existingKeepCount + newImageCount <= options.MaxImageCount;
            })
            .WithMessage(_ => localizer.Format("Validation.Product.Images.TotalMaxCount", options.MaxImageCount));

        RuleForEach(x => x.NewImages)
            .ChildRules(image =>
            {
                image
                    .RuleFor(f => f.Length)
                    .LessThanOrEqualTo(options.MaxFileSizeBytes)
                    .WithMessage(_ =>
                        localizer.Format("Validation.Product.Image.MaxSize", options.MaxFileSizeBytes / 1024 / 1024)
                    );

                image.RuleFor(f => f.FileName).MaximumLength(255).WithName(_ => localizer["PropertyName.FileName"]);

                image
                    .RuleFor(f => f.FileName)
                    .Must(fileName =>
                    {
                        var extension = Path.GetExtension(fileName).ToLowerInvariant();
                        return options.AllowedExtensions.Contains(extension);
                    })
                    .WithMessage(_ =>
                        localizer.Format(
                            "Validation.Product.Image.InvalidExtension",
                            string.Join(", ", options.AllowedExtensions)
                        )
                    );

                image
                    .RuleFor(f => f.ContentType)
                    .Must(contentType => contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    .WithMessage(_ => localizer["Validation.Product.Image.ContentType.Invalid"]);
            });
    }
}
