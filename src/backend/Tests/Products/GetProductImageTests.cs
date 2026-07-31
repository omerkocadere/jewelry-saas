using FluentValidation.TestHelper;
using KuyumSmart.Application.Products.GetProductImage;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// Covers the pure pieces of the anonymous product-image lookup used by the RFID handheld:
/// size resolution, object-key composition, and short-code validation. The handler's DB seek is
/// exercised end-to-end (see docs/INVENTORY-SCAN.md), not here — this project has no EF test host.
/// </summary>
public class GetProductImageTests
{
    private const string KeyPrefix = "product-images/1/123/abc";

    private static GetProductImageQueryValidator Validator() => new(new FakeLocalizer());

    // ── Size resolution ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("small", ProductImageVariant.Small)]
    [InlineData("medium", ProductImageVariant.Medium)]
    [InlineData("large", ProductImageVariant.Large)]
    [InlineData("SMALL", ProductImageVariant.Small)]
    [InlineData("MeDiUm", ProductImageVariant.Medium)]
    [InlineData("  Large  ", ProductImageVariant.Large)]
    public void TryParseServable_AcceptsAnyCasingOfAServableName(string input, ProductImageVariant expected)
    {
        Assert.True(ProductImageVariantExtensions.TryParseServable(input, out var variant));
        Assert.Equal(expected, variant);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseServable_DefaultsToMediumWhenOmitted(string? input)
    {
        Assert.True(ProductImageVariantExtensions.TryParseServable(input, out var variant));
        Assert.Equal(ProductImageVariant.Medium, variant);
    }

    [Theory]
    [InlineData("source")] // a real variant, but the archival master is never served to a client
    [InlineData("Source")]
    [InlineData("3")] // Enum.TryParse would map this to Source
    [InlineData("0")] // ...and these to Small/Medium/Large, an undocumented numeric surface
    [InlineData("1")]
    [InlineData("99")] // ...and this to an undefined member, which would reach Suffix() and throw
    [InlineData("-1")]
    [InlineData("xyz")]
    public void TryParseServable_RejectsEverythingElse(string input)
    {
        Assert.False(ProductImageVariantExtensions.TryParseServable(input, out _));
    }

    // ── Object-key composition ───────────────────────────────────────────────

    [Theory]
    [InlineData(ProductImageVariant.Small, "_small.webp")]
    [InlineData(ProductImageVariant.Medium, "_medium.webp")]
    [InlineData(ProductImageVariant.Large, "_large.webp")]
    [InlineData(ProductImageVariant.Source, "_source.webp")]
    public void Suffix_ComposesTheStoredObjectKey(ProductImageVariant variant, string expected)
    {
        Assert.Equal(expected, variant.Suffix());
        Assert.Equal(KeyPrefix + expected, KeyPrefix + variant.Suffix());
    }

    [Fact]
    public void Suffix_IsDistinctForEveryVariant()
    {
        // A collision would make two renditions overwrite each other in the bucket.
        var suffixes = Enum.GetValues<ProductImageVariant>().Select(v => v.Suffix()).ToList();

        Assert.Equal(suffixes.Count, suffixes.Distinct(StringComparer.Ordinal).Count());
    }

    // ── Short-code validation ────────────────────────────────────────────────

    [Fact]
    public void Validator_RejectsEmptyShortCode()
    {
        var result = Validator().TestValidate(new GetProductImageQuery(string.Empty, null));

        result.ShouldHaveValidationErrorFor(x => x.ShortCode);
    }

    [Fact]
    public void Validator_RejectsShortCodeLongerThanTheColumn()
    {
        var result = Validator().TestValidate(new GetProductImageQuery(new string('a', 51), null));

        result.ShouldHaveValidationErrorFor(x => x.ShortCode);
    }

    [Fact]
    public void Validator_AcceptsAWellFormedRequest()
    {
        var result = Validator().TestValidate(new GetProductImageQuery("k9Xm2Qp", "medium"));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validator_LeavesSizeToTheHandler()
    {
        // Size is resolved (and rejected) in the handler so every bad size returns the same
        // localized Product.Image.SizeInvalid shape — the validator must not second-guess it.
        var result = Validator().TestValidate(new GetProductImageQuery("k9Xm2Qp", "nonsense"));

        result.ShouldNotHaveAnyValidationErrors();
    }
}
