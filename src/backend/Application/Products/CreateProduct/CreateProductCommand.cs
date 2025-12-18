using KuyumSmart.Domain.Products;
using Microsoft.AspNetCore.Http;

namespace KuyumSmart.Application.Products.CreateProduct;

/// <summary>
/// Command to create a new product with optional image uploads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Image Handling:</b>
/// - Supports up to 5 images per product (validated in CreateProductCommandValidator)
/// - Images uploaded via multipart/form-data in same request (atomic operation)
/// - Accepted formats: JPEG, PNG, WebP (validated via magic bytes, not extension)
/// - Max file size: 3MB per image
/// - First image automatically becomes main image (IsMainImage = true)
/// - Images processed and uploaded to S3 with 4 sizes: small (100x100), medium (400x400), large (800x800), original
/// </para>
///
/// <para>
/// <b>Business Rules:</b>
/// <list type="bullet">
///   <item><description>Code must be unique per tenant</description></item>
///   <item><description>WeightInGrams > 0 (positive weight required)</description></item>
///   <item><description>ProfitMargin 0-100 (percentage)</description></item>
///   <item><description>CategoryId must exist</description></item>
///   <item><description>StoreId must belong to the current tenant</description></item>
///   <item><description>State defaults to Draft</description></item>
///   <item><description>Images are optional - product can be created without images</description></item>
/// </list>
/// </para>
/// </remarks>
public sealed record CreateProductCommand : ICommand<int>
{
    /// <summary>
    /// Optional product code. If not provided, will be auto-generated as {CategoryCode}-{RandomNumber}.
    /// If provided, must be unique within tenant.
    /// </summary>
    public string? Code { get; init; }
    public string? Purity { get; init; } = string.Empty;
    public decimal WeightInGrams { get; init; }
    public decimal? PureWeight { get; init; }
    public int CategoryId { get; init; }
    public int StoreId { get; init; }
    public decimal SellingWeight { get; init; }
    public string? Description { get; init; }
    public ProductState State { get; init; } = ProductState.Draft;
    public bool IsPublic { get; init; }

    /// <summary>
    /// Optional product images (max 5). Uploaded via multipart/form-data.
    /// </summary>
    public IReadOnlyList<IFormFile>? Images { get; init; }
}

internal sealed class CreateProductCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    IS3ImageService s3ImageService,
    IShortCodeService shortCodeService
) : ICommandHandler<CreateProductCommand, int>
{
    public async Task<Result<int>> Handle(CreateProductCommand request, CancellationToken cancellationToken)
    {
        // SuperAdmin cannot create products (no tenant context)
        if (currentUser.TenantId is null)
        {
            return Result.Failure<int>(ProductErrors.SuperAdminCannotCreateProduct);
        }

        // Determine product code: use provided code or auto-generate
        string productCode;

        if (!string.IsNullOrWhiteSpace(request.Code))
        {
            // User provided a code - validate uniqueness within tenant
            var codeExists = await context.Products.AnyAsync(p => p.Code == request.Code, cancellationToken);

            if (codeExists)
            {
                return Result.Failure<int>(ProductErrors.CreateCodeAlreadyExists(request.Code));
            }

            productCode = request.Code;
        }
        else
        {
            // No code provided - generate unique code using category prefix
            var category = await context.Categories.FirstOrDefaultAsync(
                c => c.Id == request.CategoryId,
                cancellationToken
            );

            if (category is null)
            {
                return Result.Failure<int>(Error.NotFound("Product.Create.CategoryNotFound", "Category not found."));
            }

            // Generate unique product code: {CategoryCode}-{RandomNumber}
            bool codeExists;
            do
            {
                var randomNum = Random.Shared.Next(10000, 99999);
                productCode = $"{category.Code}-{randomNum}";
                codeExists = await context.Products.AnyAsync(p => p.Code == productCode, cancellationToken);
            } while (codeExists);
        }

        // Verify store exists and belongs to current tenant
        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == request.StoreId, cancellationToken);

        if (store is null)
        {
            return Result.Failure<int>(Error.NotFound("Product.Create.StoreNotFound", "Store not found."));
        }

        // Create product entity
        // Explicitly ignore Images property during mapping to prevent Mapster from trying to map IFormFile list to ProductImage list
        var product = request.Adapt<Product>();
        product.Code = productCode;
        // TenantId is automatically set by TenantEntityInterceptor

        // Use transaction to ensure atomicity (Product + Images)
        using var transaction = await context.BeginTransactionAsync(cancellationToken);

        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken);

        // Upload images to S3 if provided
        if (request.Images?.Count > 0)
        {
            var uploadTasks = request.Images.Select(
                async (imageFile, index) =>
                {
                    using var imageStream = imageFile.OpenReadStream();
                    var uploadResult = await s3ImageService.UploadProductImageAsync(
                        currentUser.TenantId.Value,
                        product.Id,
                        imageStream,
                        imageFile.FileName
                    );

                    return new { Result = uploadResult, Index = index };
                }
            );

            // Wait for all uploads to complete
            // results contains an array of objects { Result, Index } for each image
            var results = await Task.WhenAll(uploadTasks);

            // Check if ANY upload failed
            var failure = results.FirstOrDefault(r => r.Result.IsFailure);
            if (failure != null)
            {
                // If any image fails, we must rollback the entire transaction (including the product creation)
                // Explicit rollback is not strictly required if we don't commit, but it's safer to be explicit.
                // However, since we are in a 'using' block, simply returning failure without committing
                // will cause the transaction to be disposed and rolled back automatically.

                // We return the error from the first failure found.
                return Result.Failure<int>(failure.Result.Error);
            }

            // Create ProductImage entities for successful uploads
            var productImages = results
                .OrderBy(r => r.Index)
                .Select(r => new ProductImage
                {
                    ProductId = product.Id,
                    ImageKey = r.Result.Value,
                    DisplayOrder = r.Index + 1,
                    IsMainImage = r.Index == 0,
                });

            context.ProductImages.AddRange(productImages);
            await context.SaveChangesAsync(cancellationToken);
        }

        // Generate ShortCode using Sqids (TenantId + ProductId)
        // This must be done after product is saved to get the ID
        product.ShortCode = shortCodeService.Encode(currentUser.TenantId.Value, product.Id);
        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(product.Id);
    }
}
