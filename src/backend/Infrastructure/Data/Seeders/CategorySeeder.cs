using KuyumSmart.Domain.Products;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds default jewelry categories with profit margins.
/// </summary>
public static partial class CategorySeeder
{
    /// <summary>
    /// Seeds 5 default jewelry categories if they don't already exist.
    /// </summary>
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        LogSeedingCategories(logger);

        // Check if categories already exist
        if (await context.Categories.AnyAsync())
        {
            LogCategoriesAlreadySeeded(logger);
            return;
        }

        var categories = new List<Category>
        {
            new()
            {
                Name = "Yüzük",
                Code = "YZK",
                Description = "Altın yüzük çeşitleri - Kadın ve erkek yüzükleri",
                DisplayOrder = 1,
                MeasurementType = CategoryMeasurementType.Size,
                MeasurementMin = 0m,
                MeasurementMax = 30m,
            },
            new()
            {
                Name = "Kolye",
                Code = "KLY",
                Description = "Altın kolye ve zincir modelleri",
                DisplayOrder = 2,
                MeasurementType = CategoryMeasurementType.Length,
                MeasurementMin = 0m,
                MeasurementMax = 150m,
            },
            new()
            {
                Name = "Bilezik",
                Code = "BLZ",
                Description = "Altın bilezik çeşitleri - İnce ve kalın bilezikler",
                DisplayOrder = 3,
                MeasurementType = CategoryMeasurementType.Width,
                MeasurementMin = 5.60m,
                MeasurementMax = 7.20m,
            },
            new()
            {
                Name = "Küpe",
                Code = "KPE",
                Description = "Altın küpe modelleri - Sallantılı, halka ve taşlı küpeler",
                DisplayOrder = 4,
                MeasurementType = CategoryMeasurementType.Diameter,
                MeasurementMin = 0m,
                MeasurementMax = 10m,
            },
            new()
            {
                Name = "Set",
                Code = "SET",
                Description = "Takım setler - Kolye, küpe ve bilezik kombinasyonları",
                DisplayOrder = 5,
                MeasurementType = CategoryMeasurementType.None,
            },
            new()
            {
                Name = "Zincir",
                Code = "ZNC",
                Description = "Altın zincir modelleri",
                DisplayOrder = 6,
                MeasurementType = CategoryMeasurementType.Length,
                MeasurementMin = 0m,
                MeasurementMax = 150m,
            },
            new()
            {
                Name = "Kelepçe",
                Code = "KLP",
                Description = "Altın kelepçe bilezik modelleri",
                DisplayOrder = 7,
                MeasurementType = CategoryMeasurementType.Width,
                MeasurementMin = 5.60m,
                MeasurementMax = 7.20m,
            },
            new()
            {
                Name = "Alyans",
                Code = "ALY",
                Description = "Altın alyans modelleri - Düz ve taşlı alyanslar",
                DisplayOrder = 8,
                MeasurementType = CategoryMeasurementType.Size,
                MeasurementMin = 0m,
                MeasurementMax = 30m,
            },
            new()
            {
                Name = "Pırlanta",
                Code = "PRL",
                Description = "Pırlanta takı modelleri",
                DisplayOrder = 9,
                MeasurementType = CategoryMeasurementType.Size,
                MeasurementMin = 0m,
                MeasurementMax = 30m,
            },
            new()
            {
                Name = "Bileklik",
                Code = "BLK",
                Description = "Altın bileklik modelleri",
                DisplayOrder = 10,
                MeasurementType = CategoryMeasurementType.Length,
                MeasurementMin = 0m,
                MeasurementMax = 80m,
            },
            new()
            {
                Name = "Kolye Ucu",
                Code = "KLU",
                Description = "Altın kolye ucu modelleri",
                DisplayOrder = 11,
                MeasurementType = CategoryMeasurementType.Diameter,
                MeasurementMin = 0m,
                MeasurementMax = 50m,
            },
        };

        context.Categories.AddRange(categories);
        await context.SaveChangesAsync();

        LogCategoriesSeeded(logger, categories.Count);
    }

    [LoggerMessage(LogLevel.Information, "Seeding categories...")]
    private static partial void LogSeedingCategories(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Categories already seeded. Skipping.")]
    private static partial void LogCategoriesAlreadySeeded(ILogger logger);

    [LoggerMessage(LogLevel.Information, "Successfully seeded {Count} categories")]
    private static partial void LogCategoriesSeeded(ILogger logger, int count);
}
