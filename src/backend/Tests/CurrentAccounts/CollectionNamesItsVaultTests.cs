using FluentValidation.TestHelper;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// Money that settles a debt names where it went: the drawer it went into, or the account a havale
/// reached.
/// </summary>
/// <remarks>
/// The bug this pins: a customer's ₺100.000 recorded with no drawer settled their debt and reached no
/// till. The count came out ₺100.000 over, and the only place the money appeared was that customer's
/// own ledger — which nobody reconciling a drawer reads.
/// </remarks>
public class CollectionNamesItsVaultTests
{
    private static readonly PostCurrentAccountEntryCommandValidator Validator = new(new FakeLocalizer());

    private static PostCurrentAccountEntryCommand Entry(
        CurrentAccountEntryType type,
        SettlementUnit unit,
        int? vaultId,
        LedgerDirection? direction = null
    ) => new(CounterpartyId: 7, unit, Amount: 100_000m, type, direction, OccurredAt: null, vaultId, Description: null);

    [Theory]
    [InlineData(CurrentAccountEntryType.Collection, SettlementUnit.TRY)]
    [InlineData(CurrentAccountEntryType.Collection, SettlementUnit.USD)]
    [InlineData(CurrentAccountEntryType.Payment, SettlementUnit.TRY)]
    [InlineData(CurrentAccountEntryType.Payment, SettlementUnit.EUR)]
    public void MoneyInOrOut_WithNoVault_IsRefused(CurrentAccountEntryType type, SettlementUnit unit)
    {
        Validator
            .TestValidate(Entry(type, unit, vaultId: null))
            .ShouldHaveValidationErrorFor(x => x.VaultId)
            .WithErrorMessage("Validation.CurrentAccount.VaultRequired");
    }

    [Fact]
    public void MoneyNamingAVault_Passes()
    {
        Validator
            .TestValidate(Entry(CurrentAccountEntryType.Collection, SettlementUnit.TRY, vaultId: 3))
            .ShouldNotHaveValidationErrorFor(x => x.VaultId);
    }

    [Theory]
    [InlineData(CurrentAccountEntryType.Adjustment)]
    [InlineData(CurrentAccountEntryType.OpeningBalance)]
    public void ACorrectionMovesNoMoney_AndNamesNoVault(CurrentAccountEntryType type)
    {
        Validator
            .TestValidate(Entry(type, SettlementUnit.TRY, vaultId: null, LedgerDirection.Credit))
            .ShouldNotHaveValidationErrorFor(x => x.VaultId);
    }

    [Theory]
    [InlineData(SettlementUnit.PureGoldGram)]
    [InlineData(SettlementUnit.PureSilverGram)]
    public void AMetalDebt_SettlesInMetalTheFisRecords_AndNamesNoVault(SettlementUnit unit)
    {
        // A drawer has no row meaning "has gram": the metal that settles it arrives as hurda or çeyrek
        // on a fiş, which moves the drawer itself.
        Validator
            .TestValidate(Entry(CurrentAccountEntryType.Collection, unit, vaultId: null))
            .ShouldNotHaveValidationErrorFor(x => x.VaultId);
    }
}
