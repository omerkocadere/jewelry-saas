using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Products.UpdateProduct;

public class UpdateProductCommandValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductCommandValidator(IOptions<ImageOptions> imageOptions)
    {
        var options = imageOptions.Value;

        RuleFor(x => x.Id).GreaterThan(0);

        RuleFor(x => x.Code)
            .NotEmpty()
            .WithMessage("Ürün kodu gereklidir.")
            .MaximumLength(20)
            .WithMessage("Ürün kodu en fazla 20 karakter olabilir.");

        RuleFor(x => x.Purity).IsInEnum().WithMessage("Geçerli bir karat değeri seçmelisiniz.");

        RuleFor(x => x.WeightInGrams).GreaterThan(0).WithMessage("Ağırlık sıfırdan büyük olmalıdır.");

        RuleFor(x => x.Cost)
            .InclusiveBetween(0m, 1m)
            .WithMessage("Maliyet 0 ile 1 arasında olmalıdır.")
            .PrecisionScale(18, 3, false)
            .WithMessage("Maliyet en fazla 3 ondalık basamak içerebilir.")
            .Must((command, cost) => cost >= KaratPurity.GetMultiplier(command.Purity))
            .When(command => Enum.IsDefined(typeof(Karat), command.Purity))
            .WithMessage(
                (command, cost) =>
                    $"Maliyet en az {KaratPurity.GetMultiplier(command.Purity):F3} olmalıdır ({KaratPurity.GetDisplayString(command.Purity)} için minimum ayar)."
            );

        RuleFor(x => x.ProfitMargin).GreaterThan(0).WithMessage("Kâr marjı sıfırdan büyük olmalıdır.");

        RuleFor(x => x.Description).MaximumLength(1000);

        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Kategori gereklidir.");

        RuleFor(x => x.StoreId).GreaterThan(0).WithMessage("Mağaza gereklidir.");

        RuleFor(x => x.State).IsInEnum().WithMessage("Geçersiz ürün durumu.");

        RuleFor(x => x.IsPublic).NotNull().WithMessage("Genel erişim bayrağı gereklidir.");

        // Image validation (when images provided)
        RuleFor(x => x.NewImages)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage($"Bir ürün için en fazla {options.MaxImageCount} görsel yüklenebilir.");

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
            .WithMessage($"Toplam görsel sayısı (mevcut + yeni) {options.MaxImageCount} adedi geçemez.");

        RuleForEach(x => x.NewImages)
            .ChildRules(image =>
            {
                image
                    .RuleFor(f => f.Length)
                    .LessThanOrEqualTo(options.MaxFileSizeBytes)
                    .WithMessage($"Görsel boyutu en fazla {options.MaxFileSizeBytes / 1024 / 1024}MB olmalıdır.");

                image
                    .RuleFor(f => f.FileName)
                    .MaximumLength(255)
                    .WithMessage("Dosya adı en fazla 255 karakter olabilir.");

                image
                    .RuleFor(f => f.FileName)
                    .Must(fileName =>
                    {
                        var extension = Path.GetExtension(fileName).ToLowerInvariant();
                        return options.AllowedExtensions.Contains(extension);
                    })
                    .WithMessage(
                        $"Sadece şu formatlarda görseller yüklenebilir: {string.Join(", ", options.AllowedExtensions)}."
                    );

                image
                    .RuleFor(f => f.ContentType)
                    .Must(contentType => contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    .WithMessage("Dosya bir görsel olmalıdır.");
            });
    }
}
