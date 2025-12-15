namespace KuyumSmart.Domain.Products;

/// <summary>
/// Represents a product image stored in Amazon S3 with multiple thumbnail sizes.
/// Supports multi-image galleries for jewelry products with drag-and-drop ordering
/// and main image designation for catalog display.
/// </summary>
/// <remarks>
/// <para>
/// <b>Storage Architecture:</b>
/// Images are stored in Amazon S3 (not database) to reduce database size and enable
/// CDN delivery via CloudFront for optimal performance. Only the S3 key (path) is
/// stored in the database, while actual image data resides in cloud storage.
/// </para>
///
/// <para>
/// <b>S3 Key Structure:</b>
/// <code>
/// {tenantId}/products/{productId}/{imageId}_original.jpg    (Original uploaded image)
/// {tenantId}/products/{productId}/{imageId}_medium.jpg      (400x400px for product cards)
/// {tenantId}/products/{productId}/{imageId}_small.jpg       (100x100px for list view)
///
/// Example:
/// 5/products/142/abc123_original.jpg
/// 5/products/142/abc123_medium.jpg
/// 5/products/142/abc123_small.jpg
/// </code>
/// </para>
///
/// <para>
/// <b>Thumbnail Sizes:</b>
/// <list type="bullet">
///   <item><description><b>Original:</b> Uploaded image converted to JPEG (92% quality), max 3MB, EXIF stripped</description></item>
///   <item><description><b>Medium:</b> 200x200px - Used in product lists, search results, product detail thumbnails</description></item>
///   <item><description><b>Small:</b> 50x50px - Used in admin tables, recent items, mini previews</description></item>
/// </list>
/// All thumbnails maintain aspect ratio with white/transparent background fill.
/// </para>
///
/// <para>
/// <b>Image Gallery Features:</b>
/// <list type="bullet">
///   <item><description>Multiple images per product (rings from different angles, detail shots)</description></item>
///   <item><description>Drag-and-drop ordering via DisplayOrder field</description></item>
///   <item><description>Main image designation (first image in gallery, used in catalogs)</description></item>
///   <item><description>Lazy loading in PrimeNG Galleria component</description></item>
///   <item><description>Zoom functionality for detail inspection</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Main Image Business Rules:</b>
/// <list type="bullet">
///   <item><description>Exactly ONE image per product must be marked as IsMainImage = true</description></item>
///   <item><description>Main image is displayed in product listings and search results</description></item>
///   <item><description>If user uploads first image, it automatically becomes main image</description></item>
///   <item><description>If main image is deleted, the image with lowest DisplayOrder becomes main</description></item>
///   <item><description>User can change main image by clicking "Set as Main" in admin panel</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Image Upload Process:</b>
/// <list type="number">
///   <item><description>User uploads JPEG/PNG/WebP (max 3MB) via Angular FileUpload component</description></item>
///   <item><description>Frontend sends multipart/form-data to backend API</description></item>
///   <item><description>Backend validates magic bytes (prevents fake extensions)</description></item>
///   <item><description>ImageSharp converts to JPEG (92% quality) and strips EXIF data</description></item>
///   <item><description>Backend generates medium and small thumbnails via ImageSharp</description></item>
///   <item><description>Three files uploaded to S3 with imageId Guid prefix</description></item>
///   <item><description>ProductImage entity created with ImageKey stored in database</description></item>
///   <item><description>Frontend receives CloudFront URLs for immediate display</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>Soft Delete Behavior:</b>
/// <list type="bullet">
///   <item><description>Soft-deleting product marks all images as deleted but keeps S3 files</description></item>
///   <item><description>Enables product recovery with original images intact</description></item>
///   <item><description>Permanent deletion (after 30 days) removes S3 files via lifecycle policy</description></item>
///   <item><description>Hard-deleting tenant cascades to products and images, S3 cleanup via batch job</description></item>
/// </list>
/// </para>
///
/// <para>
/// <b>CloudFront CDN Integration:</b>
/// Images are delivered via CloudFront for global edge caching:
/// <code>
/// Database: 5/products/142/abc123_medium.jpg
/// CloudFront URL: https://d1234567890.cloudfront.net/5/products/142/abc123_medium.jpg
/// S3 URL (origin): https://kuyumsmart-images.s3.eu-central-1.amazonaws.com/5/products/142/abc123_medium.jpg
/// </code>
/// CloudFront caching: 1 year TTL (immutable images), gzip compression, HTTP/2 enabled
/// </para>
/// </remarks>
/// <example>
/// Creating a new product image after S3 upload:
/// <code>
/// var productImage = new ProductImage
/// {
///     ProductId = 142,
///     ImageKey = $"{tenantId}/products/{productId}/{Guid.NewGuid()}", // Without extension
///     DisplayOrder = existingImages.Count + 1,
///     IsMainImage = existingImages.Count == 0 // First image is main
/// };
/// context.ProductImages.Add(productImage);
/// await context.SaveChangesAsync();
/// </code>
///
/// Reordering images via drag-and-drop:
/// <code>
/// var newOrder = new[] { imageId3, imageId1, imageId2 }; // User's new order
/// for (int i = 0; i < newOrder.Length; i++)
/// {
///     var image = await context.ProductImages.FindAsync(newOrder[i]);
///     image.DisplayOrder = i + 1;
/// }
/// await context.SaveChangesAsync();
/// </code>
///
/// Setting a new main image:
/// <code>
/// // Remove main flag from current main image
/// var currentMain = await context.ProductImages
///     .FirstOrDefaultAsync(pi => pi.ProductId == productId && pi.IsMainImage);
/// if (currentMain != null)
///     currentMain.IsMainImage = false;
///
/// // Set new main image
/// var newMain = await context.ProductImages.FindAsync(newMainImageId);
/// newMain.IsMainImage = true;
///
/// await context.SaveChangesAsync();
/// </code>
///
/// Querying product with images ordered by DisplayOrder:
/// <code>
/// var product = await context.Products
///     .Include(p => p.Images.OrderBy(img => img.DisplayOrder))
///     .FirstOrDefaultAsync(p => p.Id == productId);
///
/// var mainImageUrl = product.Images.First(img => img.IsMainImage).GetMediumUrl(cloudFrontDomain);
/// var galleryUrls = product.Images.Select(img => img.GetOriginalUrl(cloudFrontDomain)).ToList();
/// </code>
/// </example>
public class ProductImage : BaseAuditableEntity<int>
{
    /// <summary>
    /// Gets or sets the product identifier that this image belongs to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Foreign key to <see cref="Product"/> entity. Each image is associated with exactly one product.
    /// Multiple images can belong to the same product for gallery display.
    /// </para>
    ///
    /// <para>
    /// <b>Relationship:</b>
    /// <list type="bullet">
    ///   <item><description>FK: ProductImage.ProductId → Product.Id</description></item>
    ///   <item><description>Required: Cannot be null (orphaned images not allowed)</description></item>
    ///   <item><description>Indexed: For fast image lookups by product</description></item>
    ///   <item><description>Delete Behavior: Cascade - deleting product deletes all images and S3 files</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Multi-Tenancy:</b>
    /// Product images inherit tenant isolation from parent Product entity.
    /// No explicit TenantId field needed since ProductId ensures tenant isolation.
    /// </para>
    ///
    /// <b>Query Pattern:</b>
    /// <code>
    /// var productImages = await context.ProductImages
    ///     .Where(pi => pi.ProductId == productId)
    ///     .OrderBy(pi => pi.DisplayOrder)
    ///     .ToListAsync();
    /// </code>
    /// </remarks>
    public int ProductId { get; set; }

    /// <summary>
    /// Gets or sets the S3 object key (path) for this image WITHOUT file extension.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Format:</b>
    /// Stores the base S3 key without extension. Actual files have suffixes and extensions:
    /// <code>
    /// ImageKey: "5/products/142/abc123"
    ///
    /// Actual S3 objects:
    /// 5/products/142/abc123_original.jpg    (Uploaded image, JPEG 92% quality)
    /// 5/products/142/abc123_medium.jpg      (400x400px for product cards)
    /// 5/products/142/abc123_small.jpg       (100x100px for list view)
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Key Generation:</b>
    /// <code>
    /// var imageId = Guid.NewGuid().ToString("N").Substring(0, 8); // 8-char hex like "abc123de"
    /// var imageKey = $"{tenantId}/products/{productId}/{imageId}";
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>CloudFront URL Construction:</b>
    /// <code>
    /// public string GetOriginalUrl(string cloudFrontDomain)
    ///     => $"https://{cloudFrontDomain}/{ImageKey}_original.jpg";
    ///
    /// public string GetMediumUrl(string cloudFrontDomain)
    ///     => $"https://{cloudFrontDomain}/{ImageKey}_medium.jpg";
    ///
    /// public string GetSmallUrl(string cloudFrontDomain)
    ///     => $"https://{cloudFrontDomain}/{ImageKey}_small.jpg";
    ///
    /// Usage:
    /// var url = productImage.GetMediumUrl("d1234567890.cloudfront.net");
    /// // Result: https://d1234567890.cloudfront.net/5/products/142/abc123_medium.jpg
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Constraints:</b>
    /// <list type="bullet">
    ///   <item><description>Required: Cannot be null or empty</description></item>
    ///   <item><description>Max Length: 500 characters (accommodates long tenant/product IDs)</description></item>
    ///   <item><description>Unique: Each ImageKey must be unique across all products</description></item>
    ///   <item><description>Format: Must match pattern: {tenantId}/products/{productId}/{imageId}</description></item>
    ///   <item><description>Immutable: Never changed after creation (maintains S3 object reference)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>S3 Deletion:</b>
    /// When soft-deleting ProductImage entity, S3 objects remain for recovery.
    /// When hard-deleting, backend calls S3 DeleteObjects API to remove all three files:
    /// <code>
    /// await s3Client.DeleteObjectsAsync(new DeleteObjectsRequest
    /// {
    ///     BucketName = "kuyumsmart-images",
    ///     Objects = new List&lt;KeyVersion&gt;
    ///     {
    ///         new KeyVersion { Key = $"{imageKey}_original.jpg" },
    ///         new KeyVersion { Key = $"{imageKey}_medium.jpg" },
    ///         new KeyVersion { Key = $"{imageKey}_small.jpg" }
    ///     }
    /// });
    /// </code>
    /// </para>
    ///
    /// <b>Migration Note:</b>
    /// Old Product.Image (varbinary) field will be migrated by:
    /// 1. Uploading to S3 with generated ImageKey
    /// 2. Creating ProductImage record with IsMainImage = true
    /// 3. Dropping Product.Image column
    /// </remarks>
    public string ImageKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the display order of this image in the product gallery.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Controls the sequence of images in product galleries, admin panels, and image carousels.
    /// Lower values appear first. Users can drag-and-drop images to reorder in Angular admin panel.
    /// </para>
    ///
    /// <para>
    /// <b>Ordering Strategy:</b>
    /// <list type="bullet">
    ///   <item><description>First image (DisplayOrder = 1): Main product photo, usually front view</description></item>
    ///   <item><description>Subsequent images: Side views, detail shots, packaging, certificate</description></item>
    ///   <item><description>Last image: Optional 360° view or lifestyle photo</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Reordering Logic:</b>
    /// When user drags imageA from position 3 to position 1:
    /// <code>
    /// // Frontend sends new order: [imageA_id, imageB_id, imageC_id]
    /// // Backend updates DisplayOrder sequentially:
    /// for (int i = 0; i < newOrder.Length; i++)
    /// {
    ///     var image = images.Find(img => img.Id == newOrder[i]);
    ///     image.DisplayOrder = i + 1; // 1-based indexing
    /// }
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Default Value:</b>
    /// When uploading new image: DisplayOrder = (MaxDisplayOrder + 1)
    /// <code>
    /// var maxOrder = await context.ProductImages
    ///     .Where(pi => pi.ProductId == productId)
    ///     .MaxAsync(pi => (int?)pi.DisplayOrder) ?? 0;
    /// newImage.DisplayOrder = maxOrder + 1;
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Database Query:</b>
    /// Always query images with OrderBy(DisplayOrder) for consistent gallery display:
    /// <code>
    /// var images = await context.ProductImages
    ///     .Where(pi => pi.ProductId == productId)
    ///     .OrderBy(pi => pi.DisplayOrder)
    ///     .ToListAsync();
    /// </code>
    /// </para>
    ///
    /// <b>Constraints:</b>
    /// - Required: Must have a value
    /// - Minimum: 1 (1-based indexing for user clarity)
    /// - Not unique: Multiple products can have images with same DisplayOrder
    /// - Gaps allowed: DisplayOrder doesn't need to be sequential (1, 2, 5, 8 is valid)
    /// </remarks>
    public int DisplayOrder { get; set; }

    /// <summary>
    /// Gets or sets whether this image is the main (primary) image for the product.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Purpose:</b>
    /// The main image represents the product in listings, search results, catalogs, and thumbnails.
    /// It's the hero image users see before clicking into product details.
    /// </para>
    ///
    /// <para>
    /// <b>Uniqueness Constraint:</b>
    /// Exactly ONE image per product must have IsMainImage = true.
    /// Enforced via unique filtered index in EF configuration:
    /// <code>
    /// entity.HasIndex(pi => new { pi.ProductId, pi.IsMainImage })
    ///     .HasFilter("[IsMainImage] = 1")
    ///     .IsUnique();
    /// </code>
    /// This prevents multiple main images while allowing multiple false values.
    /// </para>
    ///
    /// <para>
    /// <b>Auto-Assignment Rules:</b>
    /// <list type="number">
    ///   <item><description>First image uploaded to empty product → IsMainImage = true automatically</description></item>
    ///   <item><description>Subsequent images → IsMainImage = false by default</description></item>
    ///   <item><description>User can click "Set as Main" button to change main image</description></item>
    ///   <item><description>Deleting main image → image with lowest DisplayOrder becomes new main</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Changing Main Image:</b>
    /// <code>
    /// // Business logic in UpdateMainImageCommand handler:
    /// var transaction = await context.Database.BeginTransactionAsync();
    ///
    /// try
    /// {
    ///     // Remove main flag from current main image
    ///     var currentMain = await context.ProductImages
    ///         .FirstAsync(pi => pi.ProductId == productId && pi.IsMainImage);
    ///     currentMain.IsMainImage = false;
    ///
    ///     // Set new main image
    ///     var newMain = await context.ProductImages.FindAsync(newMainImageId);
    ///     if (newMain.ProductId != productId)
    ///         throw new InvalidOperationException("Image does not belong to this product");
    ///
    ///     newMain.IsMainImage = true;
    ///
    ///     await context.SaveChangesAsync();
    ///     await transaction.CommitAsync();
    /// }
    /// catch
    /// {
    ///     await transaction.RollbackAsync();
    ///     throw;
    /// }
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Validation Rules:</b>
    /// <list type="bullet">
    ///   <item><description>Product with images must have exactly one main image</description></item>
    ///   <item><description>Product without images can exist temporarily (draft state)</description></item>
    ///   <item><description>Cannot delete main image without assigning new main first</description></item>
    ///   <item><description>Cannot set IsMainImage = true on two images simultaneously (transaction required)</description></item>
    /// </list>
    /// </para>
    ///
    /// <para>
    /// <b>Frontend Display:</b>
    /// <code>
    /// // Product list thumbnail
    /// var mainImageUrl = product.Images.First(img => img.IsMainImage).GetMediumUrl(cloudFront);
    ///
    /// // Product detail gallery (main image first)
    /// var orderedImages = product.Images
    ///     .OrderByDescending(img => img.IsMainImage)
    ///     .ThenBy(img => img.DisplayOrder)
    ///     .ToList();
    /// </code>
    /// </para>
    ///
    /// <b>Default Value:</b>
    /// false (main image must be explicitly set or auto-assigned on first upload)
    /// </remarks>
    public bool IsMainImage { get; set; }

    // ============ NAVIGATION PROPERTIES ============

    /// <summary>
    /// Gets or sets the product that this image belongs to.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Navigation property for the many-to-one relationship between ProductImage and Product.
    /// A product can have multiple images (gallery), but each image belongs to exactly one product.
    /// </para>
    ///
    /// <para>
    /// <b>Lazy Loading:</b>
    /// Not automatically loaded. Use explicit Include when needed:
    /// <code>
    /// var image = await context.ProductImages
    ///     .Include(pi => pi.Product)
    ///         .ThenInclude(p => p.Category)
    ///     .FirstOrDefaultAsync(pi => pi.Id == imageId);
    /// </code>
    /// </para>
    ///
    /// <para>
    /// <b>Use Cases:</b>
    /// <list type="bullet">
    ///   <item><description>Validate user can only modify images of their tenant's products</description></item>
    ///   <item><description>Display product name alongside image in admin panel</description></item>
    ///   <item><description>Check product state before allowing image upload (only Draft/Active)</description></item>
    ///   <item><description>Construct breadcrumb: Category > Product > Image Gallery</description></item>
    /// </list>
    /// </para>
    ///
    /// <b>Required:</b>
    /// This navigation is always populated because ProductId is a required foreign key.
    /// The '= null!' suppresses nullable reference type warnings.
    /// </remarks>
    public Product Product { get; set; } = null!;
}
