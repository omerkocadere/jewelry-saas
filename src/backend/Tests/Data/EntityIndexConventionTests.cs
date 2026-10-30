using KuyumSmart.Domain.AiStudio.Studio.Inspirations;
using KuyumSmart.Domain.Common;
using KuyumSmart.Infrastructure.Data.ModelConfiguration;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KuyumSmart.Tests.Data;

/// <summary>
/// Pins which indexes <see cref="EntityIndexConventions"/> adds on its own: a <c>TenantId</c> index only where
/// no key or unfiltered index already leads with <c>TenantId</c>, and never an <c>IsDeleted</c> one (#239).
/// </summary>
/// <remarks>
/// The rule runs on a <see cref="ModelBuilder"/> without EF's conventions, so every index in that model was
/// either declared by the test or added by the rule under test.
/// </remarks>
public class EntityIndexConventionTests
{
    [Fact]
    public void A_primary_key_leading_with_TenantId_gets_no_extra_TenantId_index()
    {
        var pair = Build<Pair>(e => e.HasKey(p => new { p.TenantId, p.OtherId }));

        Assert.DoesNotContain(pair.GetIndexes(), OnTenantIdAlone);
    }

    [Fact]
    public void An_alternate_key_leading_with_TenantId_gets_no_extra_TenantId_index()
    {
        var owned = Build<Owned>(e =>
        {
            e.HasKey(o => o.Id);
            e.HasAlternateKey(o => new { o.TenantId, o.Id });
        });

        Assert.DoesNotContain(owned.GetIndexes(), OnTenantIdAlone);
    }

    public static TheoryData<string> Uncovered => ["key on Id only", "TenantId second in a key", "filtered index"];

    [Theory]
    [MemberData(nameof(Uncovered))]
    public void A_tenant_entity_nothing_else_covers_still_gets_its_TenantId_index(string shape)
    {
        var owned = Build<Owned>(e =>
        {
            e.HasKey(o => o.Id);
            switch (shape)
            {
                case "TenantId second in a key":
                    e.HasAlternateKey(o => new { o.Id, o.TenantId });
                    break;
                case "filtered index":
                    // A filtered index covers its predicate's rows only, so it cannot serve WHERE TenantId = @t.
                    e.HasIndex(o => new { o.TenantId, o.Name }).HasFilter("[Name] IS NOT NULL");
                    break;
            }
        });

        Assert.Contains(owned.GetIndexes(), OnTenantIdAlone);
    }

    [Fact]
    public void No_automatic_IsDeleted_index()
    {
        var deletable = Build<Deletable>(e => e.HasKey(d => d.Id));

        Assert.DoesNotContain(
            deletable.GetIndexes(),
            index => index.Properties.Any(p => p.Name == nameof(ISoftDeletable.IsDeleted))
        );
    }

    [Fact]
    public void AiStudioInspirationFavorites_has_no_TenantId_index()
    {
        using var context = ModelOnlyContext.Create();

        var favorites = context.Model.FindEntityType(typeof(AiStudioInspirationFavorite))!;

        Assert.Equal(
            [nameof(AiStudioInspirationFavorite.TenantId), nameof(AiStudioInspirationFavorite.InspirationId)],
            favorites.FindPrimaryKey()!.Properties.Select(p => p.Name)
        );
        Assert.DoesNotContain(favorites.GetIndexes(), OnTenantIdAlone);
    }

    private static bool OnTenantIdAlone(IReadOnlyIndex index) =>
        index.Properties is [{ Name: nameof(ITenantEntity.TenantId) }];

    /// <summary>Configures one entity the way its configuration would, then runs the rule, as
    /// <c>ApplicationDbContext.OnModelCreating</c> does.</summary>
    private static IMutableEntityType Build<T>(Action<EntityTypeBuilder<T>> configure)
        where T : class
    {
        var builder = new ModelBuilder();
        var entity = builder.Entity<T>();

        // No property discovery without conventions: declare what the rule looks up by name.
        foreach (var property in typeof(T).GetProperties())
        {
            entity.Property(property.PropertyType, property.Name);
        }

        configure(entity);
        builder.ApplyAutomaticIndexes();

        return builder.Model.FindEntityType(typeof(T))!;
    }

    /// <remarks>The shapes are only read by the model builder, never made: what no interface asks to be settable is a
    /// positional property.</remarks>
    private sealed record Pair(int OtherId) : ITenantEntity
    {
        public int TenantId { get; set; }
    }

    private sealed record Owned(int Id, string? Name) : ITenantEntity
    {
        public int TenantId { get; set; }
    }

    private sealed record Deletable(int Id) : ISoftDeletable
    {
        public bool IsDeleted { get; set; }
        public DateTimeOffset? DeletedAt { get; set; }
        public int? DeletedBy { get; set; }
    }
}
