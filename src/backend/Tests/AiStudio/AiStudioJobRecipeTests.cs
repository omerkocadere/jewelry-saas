using KuyumSmart.Application.AiStudio.Studio.Create;
using KuyumSmart.Domain.AiStudio.Studio;

namespace KuyumSmart.Tests.AiStudio;

/// <summary>
/// The boundary where the three optional wire fields become one choice. Everything downstream trusts the
/// result, so this is the only place a malformed combination can still be caught — and the reason the handler
/// resolves one case instead of walking a precedence order.
/// </summary>
public class AiStudioJobRecipeTests
{
    [Fact]
    public void APickedScene_BecomesAScene()
    {
        var recipe = AiStudioJobRecipe.From("soft-studio", reuseAssetId: null, inspirationId: null);

        var scene = Assert.IsType<AiStudioJobRecipe.Scene>(recipe.Value);
        Assert.Equal("soft-studio", scene.CreativeDirectionKey);
    }

    /// <summary>The scene is a required choice. An unpicked tile used to fall through to the hidden "auto" row
    /// — the weakest sentence in the catalog — so choosing nothing bought the dullest render the system makes,
    /// silently. This is the guard that closes that door.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoScene_AndNothingToReproduce_Fails(string? sceneKey)
    {
        var recipe = AiStudioJobRecipe.From(sceneKey, reuseAssetId: null, inspirationId: null);

        Assert.True(recipe.IsFailure);
        Assert.Equal(AiStudioErrors.SceneRequired.Code, recipe.Error.Code);
    }

    /// <summary>Reproducing derives the scene from what it reproduces, so no tile is needed — or read.</summary>
    [Fact]
    public void ReproducingAnAsset_IgnoresTheSceneField()
    {
        var recipe = AiStudioJobRecipe.From(sceneKey: null, reuseAssetId: 3, inspirationId: null);

        Assert.Equal(3, Assert.IsType<AiStudioJobRecipe.ReuseAsset>(recipe.Value).AssetId);
    }

    [Fact]
    public void ReproducingAnInspiration_IgnoresTheSceneField()
    {
        var recipe = AiStudioJobRecipe.From(sceneKey: null, reuseAssetId: null, inspirationId: 7);

        Assert.Equal(7, Assert.IsType<AiStudioJobRecipe.Inspiration>(recipe.Value).InspirationId);
    }

    /// <summary>Two reproduce sources is a contradiction, not a preference: each names a different recipe, so
    /// honouring one silently drops the other. The frontend models them as a union and cannot send both, which
    /// is exactly why the wire needs its own guard.</summary>
    [Fact]
    public void BothReproduceSourcesTogether_Fails()
    {
        var recipe = AiStudioJobRecipe.From(sceneKey: null, reuseAssetId: 3, inspirationId: 7);

        Assert.True(recipe.IsFailure);
        Assert.Equal(AiStudioErrors.ConflictingRecipeSources.Code, recipe.Error.Code);
    }

    /// <summary>A non-positive id is a malformed request, not a missing row — so it is rejected here rather
    /// than surfacing as a not-found after the handler has already gone to the database.</summary>
    [Theory]
    [InlineData(0, null)]
    [InlineData(-1, null)]
    [InlineData(null, 0)]
    [InlineData(null, -1)]
    public void NonPositiveSourceId_Fails(int? reuseAssetId, int? inspirationId)
    {
        var recipe = AiStudioJobRecipe.From("soft-studio", reuseAssetId, inspirationId);

        Assert.True(recipe.IsFailure);
        Assert.Equal(AiStudioErrors.InvalidRecipeSource.Code, recipe.Error.Code);
    }
}
