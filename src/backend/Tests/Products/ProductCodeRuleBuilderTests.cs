using FluentValidation;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Products.Common;
using KuyumSmart.Domain.Products;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Products;

/// <summary>
/// The product-code length contract. <see cref="ProductCodeRules"/> is the single source of truth
/// for it, and the column width, the write validators and the Angular form all derive from the same
/// two numbers — so a change here is a change everywhere, and it is worth failing loudly.
/// </summary>
public class ProductCodeRuleBuilderTests
{
    private sealed record Command(string? Code);

    private sealed class CodeValidator : AbstractValidator<Command>
    {
        public CodeValidator() => RuleFor(x => x.Code).ProductCode(new FakeLocalizer());
    }

    private sealed class FilterValidator : AbstractValidator<Command>
    {
        public FilterValidator() => RuleFor(x => x.Code).ProductCodeFilter(new FakeLocalizer());
    }

    private static TestValidationResult<Command> Validate(string? code) => new CodeValidator().TestValidate(new Command(code));

    [Theory]
    [InlineData("ABC")] // exactly MinLength
    [InlineData("YZK-00001")] // what the generator produces today: {3 letters}-{5 digits}
    [InlineData("YZK00001")] // the separator-free interim format, still on rows that predate the change
    public void AcceptsCodesWithinBounds(string code) =>
        Validate(code).ShouldNotHaveValidationErrorFor(x => x.Code);

    [Fact]
    public void AcceptsACodeExactlyAtTheCeiling()
    {
        var atCeiling = new string('A', ProductCodeRules.MaxLength);

        Validate(atCeiling).ShouldNotHaveValidationErrorFor(x => x.Code);
    }

    [Fact]
    public void RejectsACodeOneCharacterOverTheCeiling()
    {
        var overCeiling = new string('A', ProductCodeRules.MaxLength + 1);

        Validate(overCeiling).ShouldHaveValidationErrorFor(x => x.Code);
    }

    [Fact]
    public void RejectsACodeOneCharacterUnderTheFloor()
    {
        var underFloor = new string('A', ProductCodeRules.MinLength - 1);

        Validate(underFloor).ShouldHaveValidationErrorFor(x => x.Code);
    }

    /// <summary>
    /// Both bounds are measured on the trimmed value, because that is what the handlers store. A
    /// plain <c>MinimumLength</c> would let this clear the floor and land in the column as "A".
    /// </summary>
    [Fact]
    public void MeasuresTheFloorAfterTrimming()
    {
        Validate("   A   ").ShouldHaveValidationErrorFor(x => x.Code);
    }

    [Fact]
    public void MeasuresTheCeilingAfterTrimming()
    {
        var padded = $"  {new string('A', ProductCodeRules.MaxLength)}  ";

        Validate(padded).ShouldNotHaveValidationErrorFor(x => x.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsAMissingCode(string? code) => Validate(code).ShouldHaveValidationErrorFor(x => x.Code);

    /// <summary>
    /// Every code the generator can produce has to clear both bounds, or the system would reject
    /// its own output. The prefix is a three-letter seeded <c>Category.Code</c>, a dash, and a
    /// five-digit sequence, so the longest generated code is nine characters.
    /// </summary>
    [Fact]
    public void EveryGeneratedCodeFitsWithinTheBounds()
    {
        var longestGenerated = $"YZK-{99999:D5}";

        Assert.InRange(longestGenerated.Length, ProductCodeRules.MinLength, ProductCodeRules.MaxLength);
        Validate(longestGenerated).ShouldNotHaveValidationErrorFor(x => x.Code);
    }

    /// <summary>
    /// The search filter caps at the same ceiling: a fragment longer than any storable code can
    /// only ever match nothing.
    /// </summary>
    [Fact]
    public void SearchFilterCapsAtTheSameCeilingAsAStoredCode()
    {
        var overCeiling = new string('A', ProductCodeRules.MaxLength + 1);

        new FilterValidator().TestValidate(new Command(overCeiling)).ShouldHaveValidationErrorFor(x => x.Code);
    }
}
