using System.Text.Json.Serialization;
using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.UpdateProduct;

internal static class ImageOrderFormat
{
    public const string ExistingPrefix = "existing:";
    public const string NewPrefix = "new:";
}

public sealed class UpdateProductCommand : ICommand
{
    /// <summary>
    /// Product ID from route parameter. Set by endpoint, not from form data.
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    public string Code { get; init; } = string.Empty;
    public string? Purity { get; init; }
    public decimal WeightInGrams { get; init; }
    public decimal? PureWeight { get; init; }
    public decimal SellingWeight { get; init; }
    public string? Description { get; init; }
    public int CategoryId { get; init; }
    public int StoreId { get; init; }
    public ProductState State { get; init; }
    public bool IsPublic { get; init; }

    /// <summary>
    /// New images to upload. Uploaded via multipart/form-data.
    /// Required when ImageOrder contains "new:X" references.
    /// </summary>
    public IReadOnlyList<IFormFile>? NewImages { get; init; }

    /// <summary>
    /// Ordered list defining final image sequence with mixed new/existing images.
    /// Format: ["existing:5", "new:0", "existing:3", "new:1"] where:
    /// - "existing:X" = keep existing image with ID X at this position
    /// - "new:X" = insert NewImages[X] at this position
    /// Images not in this list will be deleted from DB and S3.
    /// </summary>
    public IReadOnlyList<string>? ImageOrder { get; init; }
}

internal sealed class UpdateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IS3ImageService s3ImageService
) : ICommandHandler<UpdateProductCommand>
{
    public async Task<Result> Handle(UpdateProductCommand request, CancellationToken cancellationToken)
    {
        var product = await context
            .Products.Include(p => p.Images)
            .FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken);

        if (product is null)
        {
            return Result.Failure(ProductErrors.NotFound(request.Id));
        }

        var categoryExists = await context.Categories.AnyAsync(c => c.Id == request.CategoryId, cancellationToken);
        if (!categoryExists)
        {
            return Result.Failure(ProductErrors.CategoryNotFound);
        }

        // Validate code uniqueness if code has changed (exclude self from check)
        if (product.Code != request.Code)
        {
            var codeExists = await context.Products.AnyAsync(
                p => p.Code == request.Code && p.Id != request.Id,
                cancellationToken
            );

            if (codeExists)
            {
                return Result.Failure(ProductErrors.UpdateCodeAlreadyExists(request.Code));
            }
        }

        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        product.Purity = request.Purity;
        product.WeightInGrams = request.WeightInGrams;
        product.PureWeight = request.PureWeight;
        product.CategoryId = request.CategoryId;
        product.SellingWeight = request.SellingWeight;
        product.Description = request.Description;
        product.State = request.State;
        product.IsPublic = request.IsPublic;
        product.Code = request.Code;

        if (request.ImageOrder?.Count > 0 || request.NewImages?.Count > 0)
        {
            var result = await ProcessImageUpdatesAsync(product, request);
            if (result.IsFailure)
            {
                return result;
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }

    private async Task<Result> ProcessImageUpdatesAsync(Product product, UpdateProductCommand request)
    {
        var newImageKeys = await UploadNewImagesAsync(product.Id, request.NewImages);
        if (newImageKeys.IsFailure)
        {
            return newImageKeys;
        }

        return ApplyImageOrder(product, request, newImageKeys.Value);
    }

    private async Task<Result<List<string>>> UploadNewImagesAsync(int productId, IReadOnlyList<IFormFile>? newImages)
    {
        if (newImages is null || newImages.Count == 0)
        {
            return Result.Success(new List<string>());
        }

        var uploadTasks = newImages.Select(async imageFile =>
        {
            await using var imageStream = imageFile.OpenReadStream();
            return await s3ImageService.UploadProductImageAsync(
                currentUser.TenantId!.Value,
                productId,
                imageStream,
                imageFile.FileName
            );
        });

        var results = await Task.WhenAll(uploadTasks);
        var failure = results.FirstOrDefault(r => r.IsFailure);

        return failure != null
            ? Result.Failure<List<string>>(failure.Error)
            : Result.Success(results.Select(r => r.Value).ToList());
    }

    private Result ApplyImageOrder(Product product, UpdateProductCommand request, List<string> newImageKeys)
    {
        if (request.ImageOrder is null || request.ImageOrder.Count == 0)
        {
            return Result.Success();
        }

        // Parse: hangi resimleri tutacağız, hangi sırada?
        var keepIds = new HashSet<int>();
        var orderedItems = new List<(bool isExisting, int id, int order)>();

        for (var i = 0; i < request.ImageOrder.Count; i++)
        {
            var item = request.ImageOrder[i];

            if (item.StartsWith(ImageOrderFormat.ExistingPrefix, StringComparison.Ordinal))
            {
                if (!int.TryParse(item.AsSpan(ImageOrderFormat.ExistingPrefix.Length), out var imageId))
                {
                    return Result.Failure(ProductErrors.InvalidImageOrderFormat);
                }

                if (product.Images.All(img => img.Id != imageId))
                {
                    return Result.Failure(ProductErrors.ImageNotFoundInRemaining(imageId));
                }

                keepIds.Add(imageId);
                orderedItems.Add((true, imageId, i + 1));
            }
            else if (item.StartsWith(ImageOrderFormat.NewPrefix, StringComparison.Ordinal))
            {
                if (
                    !int.TryParse(item.AsSpan(ImageOrderFormat.NewPrefix.Length), out var index)
                    || index < 0
                    || index >= newImageKeys.Count
                )
                {
                    return Result.Failure(ProductErrors.InvalidImageOrderFormat);
                }

                orderedItems.Add((false, index, i + 1));
            }
            else
            {
                return Result.Failure(ProductErrors.InvalidImageOrderFormat);
            }
        }

        // Delete: ImageOrder'da olmayan resimleri sil
        var imagesToDelete = product.Images.Where(img => !keepIds.Contains(img.Id)).ToList();
        foreach (var image in imagesToDelete)
        {
            _ = s3ImageService.DeleteProductImageAsync(image.ImageKey);
            context.ProductImages.Remove(image);
        }

        // Apply: sırayı uygula
        foreach (var (isExisting, id, order) in orderedItems)
        {
            if (isExisting)
            {
                product.Images.First(img => img.Id == id).DisplayOrder = order;
            }
            else
            {
                context.ProductImages.Add(
                    new ProductImage
                    {
                        ProductId = product.Id,
                        ImageKey = newImageKeys[id],
                        DisplayOrder = order,
                        OriginalFileName = request.NewImages![id].FileName,
                    }
                );
            }
        }

        return Result.Success();
    }
}
