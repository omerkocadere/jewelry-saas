using KuyumSmart.Application.Valuables.Common;
using FluentValidation.TestHelper;
using KuyumSmart.Application.Vaults.RecordMovement;
using KuyumSmart.Domain.Products;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// A hand-typed entry names several valuables at once — "3 çeyrek, 10 yarım, 2 tam" — and each of them
/// once.
/// </summary>
public class HandTypedEntryLinesTests
{
    private static readonly RecordVaultMovementCommandValidator Validator = new(new FakeLocalizer());

    private static RecordVaultMovementCommand Entry(params ValuableLineInput[] lines) =>
        new(VaultId: 1, VaultMovementType.OpeningBalance, lines, OccurredAt: null, Description: null);

    private static ValuableLineInput Coin(int goldCoinId, decimal pieces) =>
        new(ValuableKind.GoldCoin, Currency: null, Purity: null, goldCoinId, pieces);

    [Fact]
    public async Task SeveralValuables_Pass()
    {
        var result = await Validator.TestValidateAsync(
            Entry(
                Coin(1, 3),
                Coin(2, 10),
                new ValuableLineInput(ValuableKind.ScrapGold, null, Karat.Karat22, null, 12.50m)
            )
        );

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public async Task TheSameValuableTwice_IsRefused()
    {
        // Two lines of çeyrek are far more often a double tap than a deliberate five.
        var result = await Validator.TestValidateAsync(Entry(Coin(1, 3), Coin(1, 2)));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Vault.DuplicateAsset");
    }

    [Fact]
    public async Task AnEntryOfNothing_IsRefused()
    {
        var result = await Validator.TestValidateAsync(Entry());

        result.ShouldHaveValidationErrorFor(x => x.Lines);
    }

    [Fact]
    public async Task AQuantityOfNothing_IsRefusedOnItsLine()
    {
        var result = await Validator.TestValidateAsync(Entry(Coin(1, 3), Coin(2, 0)));

        result.ShouldHaveValidationErrorFor("Lines[1].Quantity");
    }
}
