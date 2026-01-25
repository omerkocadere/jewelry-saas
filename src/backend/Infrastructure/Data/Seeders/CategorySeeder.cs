using KuyumSmart.Domain.Products;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Infrastructure.Data.Seeders;

/// <summary>
/// Seeds default jewelry categories with profit margins.
/// </summary>
public static class CategorySeeder
{
    /// <summary>
    /// Seeds 5 default jewelry categories if they don't already exist.
    /// </summary>
    public static async Task SeedAsync(ApplicationDbContext context, ILogger logger)
    {
        logger.LogInformation("Seeding categories...");

        // Check if categories already exist
        if (await context.Categories.AnyAsync())
        {
            logger.LogInformation("Categories already seeded. Skipping.");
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

        logger.LogInformation("Successfully seeded {Count} categories", categories.Count);
    }
}
