using FluentValidation.TestHelper;
using KuyumSmart.Application.Vaults.GetVaultTransactions;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>What a drawer's history may be asked for.</summary>
public class GetVaultTransactionsQueryValidatorTests
{
    private static readonly GetVaultTransactionsQueryValidator Validator = new(new FakeLocalizer());

    private static GetVaultTransactionsQuery Query(string? orderBy = null) => new() { VaultId = 7, OrderBy = orderBy };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(GetVaultTransactionsQuery.NewestFirst)]
    [InlineData(GetVaultTransactionsQuery.OldestFirst)]
    [InlineData("OccurredAt DESC")]
    public void TransactionTime_IsTheOrder(string? orderBy)
    {
        Validator.TestValidate(Query(orderBy)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("profit desc")]
    [InlineData("quantity asc")]
    [InlineData("occurredAt")]
    [InlineData("occurredAt desc, id desc")]
    public void AnyOtherOrder_IsRefused(string orderBy)
    {
        // A block has no single quantity or profit to sort by, and a leg-level sort would reorder the
        // rows inside a block rather than the blocks.
        Validator
            .TestValidate(Query(orderBy))
            .ShouldHaveValidationErrorFor(q => q.OrderBy)
            .WithErrorMessage("Validation.VaultTransactions.OrderBy");
    }

    [Fact]
    public void ABackwardsRange_IsRefused()
    {
        var query = Query() with
        {
            From = new DateTimeOffset(2026, 9, 15, 0, 0, 0, TimeSpan.Zero),
            To = new DateTimeOffset(2026, 9, 14, 0, 0, 0, TimeSpan.Zero),
        };

        Validator.TestValidate(query).ShouldHaveValidationErrorFor(q => q.To);
    }

    [Fact]
    public void AValuableTheDomainWouldRefuse_IsRefused()
    {
        // Lira with a karat is no valuable at all; listing nothing for it would read as "never held".
        var query = Query() with
        {
            AssetKind = ValuableKind.Cash,
            AssetCurrency = SettlementUnit.TRY,
            AssetPurity = Karat.Karat22,
        };

        Assert.False(Validator.TestValidate(query).IsValid);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("T14")]
    [InlineData("2026-00418")]
    [InlineData("12345678901234567890")] // exactly as long as a fiş's number can be
    public void ANumber_ThatCouldBeOneOurs_IsAccepted(string? number)
    {
        Validator.TestValidate(Query() with { Number = number }).ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ANumber_LongerThanAnyNumberThereIs_IsRefused()
    {
        // Nothing the history prints is longer than a fiş's number; a longer string was pasted from
        // somewhere else, and saying so beats an empty list that reads as "not here".
        Validator
            .TestValidate(Query() with { Number = "123456789012345678901" })
            .ShouldHaveValidationErrorFor(q => q.Number);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void APageSizeOutsideTheCap_IsRefused(int pageSize)
    {
        Validator.TestValidate(Query() with { PageSize = pageSize }).ShouldHaveValidationErrorFor(q => q.PageSize);
    }
}
