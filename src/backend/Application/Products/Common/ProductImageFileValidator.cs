using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.Common;

/// <summary>
/// Validates a single product image file (size, name length, extension, content type).
/// Shared between <see cref="CreateProduct.CreateProductCommandValidator"/> and
/// <see cref="UpdateProduct.UpdateProductCommandValidator"/> via <c>SetValidator</c>.
/// </summary>
internal sealed class ProductImageFileValidator : AbstractValidator<IFormFile>
{
    public ProductImageFileValidator(ImageOptions options, ILocalizer localizer)
    {
        RuleFor(f => f.Length)
            .LessThanOrEqualTo(options.MaxFileSizeBytes)
            .WithMessage(_ =>
                localizer.Format("Validation.Product.Image.MaxSize", options.MaxFileSizeBytes / 1024 / 1024)
            );

        RuleFor(f => f.FileName).MaximumLength(255).WithName(localizer["PropertyName.FileName"]);

        RuleFor(f => f.FileName)
            .Must(name => options.AllowedExtensions.Contains(Path.GetExtension(name).ToLowerInvariant()))
            .WithMessage(_ =>
                localizer.Format(
                    "Validation.Product.Image.InvalidExtension",
                    string.Join(", ", options.AllowedExtensions)
                )
            );

        RuleFor(f => f.ContentType)
            .Must(ct => ct.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            .WithMessage(localizer["Validation.Product.Image.ContentType.Invalid"]);
    }
}
