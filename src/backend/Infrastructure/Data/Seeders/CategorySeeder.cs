using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;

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
            },
            new()
            {
                Name = "Kolye",
                Code = "KLY",
                Description = "Altın kolye ve zincir modelleri",
                DisplayOrder = 2,
            },
            new()
            {
                Name = "Bilezik",
                Code = "BLZ",
                Description = "Altın bilezik çeşitleri - İnce ve kalın bilezikler",
                DisplayOrder = 3,
            },
            new()
            {
                Name = "Küpe",
                Code = "KPE",
                Description = "Altın küpe modelleri - Sallantılı, halka ve taşlı küpeler",
                DisplayOrder = 4,
            },
            new()
            {
                Name = "Set",
                Code = "SET",
                Description = "Takım setler - Kolye, küpe ve bilezik kombinasyonları",
                DisplayOrder = 5,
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
