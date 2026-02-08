using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Products;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Products.CreateProduct;

public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(IOptions<ImageOptions> imageOptions)
    {
        var options = imageOptions.Value;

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
            .When(command => Enum.IsDefined(command.Purity))
            .WithMessage(
                (command, cost) =>
                    $"Maliyet en az {KaratPurity.GetMultiplier(command.Purity):F3} olmalıdır ({KaratPurity.GetDisplayString(command.Purity)} için minimum ayar)."
            );

        RuleFor(x => x.ProfitMargin).GreaterThan(0).WithMessage("Kâr marjı sıfırdan büyük olmalıdır.");

        RuleFor(x => x.Description).MaximumLength(500);

        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage("Kategori gereklidir.");

        RuleFor(x => x.StoreId).GreaterThan(0).WithMessage("Mağaza gereklidir.");

        RuleFor(x => x.State).IsInEnum().WithMessage("Geçersiz ürün durumu.");

        RuleFor(x => x.IsPublic).NotNull().WithMessage("Genel erişim bayrağı gereklidir.");

        // Görsel doğrulama (görseller sağlandığında)
        RuleFor(x => x.Images)
            .Must(images => images == null || images.Count <= options.MaxImageCount)
            .WithMessage($"Bir ürün için en fazla {options.MaxImageCount} görsel yüklenebilir.");

        RuleForEach(x => x.Images)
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
