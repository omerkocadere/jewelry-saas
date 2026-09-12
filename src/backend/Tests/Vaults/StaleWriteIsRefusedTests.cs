using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Vaults;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KuyumSmart.Tests.Vaults;

/// <summary>
/// Pins the concurrency token on every row two sellers can reach at the same moment.
/// </summary>
/// <remarks>
/// <para><b>A property called <c>RowVersion</c> is not a concurrency token.</b> Without
/// <c>IsRowVersion()</c> or <c>[Timestamp]</c> it is an ordinary <c>varbinary</c> that nothing ever
/// writes, so EF leaves it out of the <c>WHERE</c> clause and <c>SaveChanges</c> reports success on a
/// write it has just lost. Every handler here already catches
/// <c>DbUpdateConcurrencyException</c> and returns <c>VaultErrors.BalanceChanged</c> — the catch is
/// dead code unless the model gives the database something to refuse them with, and nothing about
/// reading the entity says which of the two states it is in.</para>
///
/// <para><b>Asserted rather than trusted to review</b> because the failure is silent in exactly the
/// place it is most expensive. A drawer that loses a race reports a quantity a jeweler can walk over
/// and count; <see cref="VaultAssetPosition"/> loses one in grams of fine gold nobody can weigh, and
/// every payout measured against it books the wrong kâr until somebody replays the ledger. That row
/// shipped without a token, which is why this file exists.</para>
/// </remarks>
public class StaleWriteIsRefusedTests
{
    /// <summary>
    /// The rows that hold live, shared, overwritten state — not the documents that merely reference
    /// them. Each is read, decided against and written back by more than one handler.
    /// </summary>
    public static TheoryData<Type> RacedRows =>
        new()
        {
            // What one drawer holds. Two sellers both read "5 çeyrek" and both write "4".
            typeof(VaultBalance),
            // What the shop's holding cost, per tenant. Advanced by every fiş and re-based by the
            // cost reset, which reads a snapshot before it declares against it.
            typeof(VaultAssetPosition),
            // What one customer owes. Two counters collecting from the same cari at once.
            typeof(CurrentAccountBalance),
        };

    [Theory]
    [MemberData(nameof(RacedRows))]
    public void EveryRacedRow_CarriesARowVersionToken(Type entity)
    {
        using var context = ModelOnlyContext.Create();

        var property = context.Model.FindEntityType(entity)!.FindProperty("RowVersion");

        Assert.NotNull(property);

        // The three together are what a token is. IsConcurrencyToken alone would put the column in
        // the WHERE clause while nothing ever changed its value, so every stale write would still
        // match and still be lost.
        Assert.True(property.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, property.ValueGenerated);
        Assert.Equal("rowversion", property.GetColumnType());
    }
}
