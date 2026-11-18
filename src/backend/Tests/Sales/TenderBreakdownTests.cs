using KuyumSmart.Application.Sales.Common;
using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// Pins the shape both takings screens read — and, above all, that its three money figures stay three
/// different answers.
/// </summary>
/// <remarks>
/// <para><c>Net</c> was once dropped from this contract on the reasoning that it always equalled
/// <c>Amount</c>. That held only while the fiş settled at the net; once a store-borne card began
/// settling at the goods price the customer agreed to, the gap between them became exactly the fee the
/// tenant absorbed — and the reconciliation screens lost the ability to say what a terminal had cost.
/// The first three tests are that premise, written down so it cannot be assumed again.</para>
///
/// <para>The last of them is why no fourth "commission borne" column rides beside these: it would be
/// <c>Amount − Net</c> on every row that can exist, and the identity is proved here rather than
/// asserted in a docblock.</para>
///
/// <para>The rows are hand-built rather than driven through <c>SaleDocumentTender</c>: this is the
/// fold, and its job is to add up and order what SQL already grouped. What the amounts mean to each
/// other is pinned next door in <c>SaleDocumentLineTests</c>.</para>
/// </remarks>
public class TenderBreakdownTests
{
    private const int Garanti = 7;
    private const int Kuveyt = 9;

    private static readonly Dictionary<int, string> Banks = new()
    {
        [Garanti] = "Garanti TL",
        [Kuveyt] = "Kuveyt Türk TL",
    };

    /// <summary>A card group as the summary's GroupBy hands it over.</summary>
    private static TenderBankRow Card(
        int? bankAccountId,
        decimal amount,
        decimal charged,
        decimal net,
        int lineCount = 1
    ) => new(TenderKind.CreditCard, bankAccountId, lineCount, amount, charged, net);

    /// <summary>The figures <see cref="CardSettlement"/> produces for a store-borne line, at the PR's own rate.</summary>
    private static TenderBankRow StoreBorne(int? bank, decimal goods = 1_000m, decimal net = 975m) =>
        Card(bank, amount: goods, charged: goods, net: net);

    /// <summary>And for a customer-borne one, where the terminal is given the grossed-up figure.</summary>
    private static TenderBankRow CustomerBorne(int? bank, decimal goods = 1_000m, decimal charged = 1_025.64m) =>
        Card(bank, amount: goods, charged: charged, net: goods);

    [Fact]
    public void AStoreBorneCard_KeepsNetBelowTheAmountItSettled()
    {
        // 1.000 of goods at 2,5% the tenant bears: the terminal is given the goods price, the customer
        // owes nothing more, and 975 arrives. Amount − Net is the tenant's own cost — the figure that
        // vanished while this contract carried only Amount and Charged, because those two are equal
        // here and their gap says nothing at all.
        var total = TenderBreakdown.Fold([StoreBorne(Garanti)], Banks).Single();

        Assert.Equal(1_000m, total.Amount);
        Assert.Equal(1_000m, total.Charged);
        Assert.Equal(975m, total.Net);

        Assert.Equal(total.Amount, total.Charged);
        Assert.Equal(25m, total.Amount - total.Net);
    }

    [Fact]
    public void ACustomerBorneCard_CostsTheTenantNothingAndSaysSo()
    {
        // The mirror: the terminal is given more than the goods came to, and the tenant still banks the
        // goods price. Amount − Net is zero because the money was never the tenant's to lose.
        var total = TenderBreakdown.Fold([CustomerBorne(Garanti)], Banks).Single();

        Assert.Equal(1_000m, total.Net);
        Assert.Equal(total.Amount, total.Net);
        Assert.Equal(0m, total.Amount - total.Net);
        Assert.NotEqual(total.Amount, total.Charged);
    }

    [Fact]
    public void TheTwoBearers_AreToldApartByWhichPairOfFiguresDiffers()
    {
        // Why all three are carried. Each bearer leaves one pair equal and separates the other, so a
        // row holding any two of them answers one of the two questions with silence — and which one
        // goes unanswered depends on the bearer, which no total carries.
        var store = TenderBreakdown.Fold([StoreBorne(Garanti)], Banks).Single();
        var counterparty = TenderBreakdown.Fold([CustomerBorne(Garanti)], Banks).Single();

        Assert.Equal(store.Amount, store.Charged);
        Assert.NotEqual(store.Amount, store.Net);

        Assert.NotEqual(counterparty.Amount, counterparty.Charged);
        Assert.Equal(counterparty.Amount, counterparty.Net);
    }

    [Fact]
    public void WhatTheTenantBore_IsTheGapBetweenAmountAndNet_WhateverTheMixOfBearers()
    {
        // The identity that earns the contract its third figure and denies it a fourth.
        //
        // Both queries group by (instrument, account) and not by bearer, so a single account's row
        // routinely mixes the two — here Garanti carries a store-borne 1.000 at 1,8% and a
        // customer-borne 500, summed by SQL before the fold ever sees them. The subtraction survives
        // that because it is linear and the customer-borne half contributes zero to both sides:
        // 1.500 − 1.482 = 18, which is what a per-line CommissionBearer sum would have answered.
        var garanti = Card(Garanti, amount: 1_500m, charged: 1_509.16m, net: 1_482m, lineCount: 2);
        var kuveyt = StoreBorne(Kuveyt, goods: 2_000m, net: 1_910m);

        var total = TenderBreakdown.Fold([garanti, kuveyt], Banks).Single();

        Assert.Equal(18m + 90m, total.Amount - total.Net);

        // And per account, which is the grain the commission sheets are written at: two terminals on
        // different rates, and the tenant can see which one is the expensive one.
        var byBank = total.ByBank.ToDictionary(b => b.SettlementVaultId!.Value);

        Assert.Equal(18m, byBank[Garanti].Amount - byBank[Garanti].Net);
        Assert.Equal(90m, byBank[Kuveyt].Amount - byBank[Kuveyt].Net);
    }

    [Fact]
    public void EveryMoneyFigure_SumsFromTheAccountsToTheInstrument()
    {
        // The rule the whole one-pass grouping exists to guarantee: a breakdown that does not add up
        // to the total printed above it is worse than no breakdown. Every figure, not just the one
        // the eye lands on.
        var total = TenderBreakdown
            .Fold(
                [
                    StoreBorne(Garanti, goods: 1_000m, net: 982m) with
                    {
                        LineCount = 2,
                    },
                    CustomerBorne(Kuveyt, goods: 400m, charged: 410.26m),
                ],
                Banks
            )
            .Single();

        Assert.Equal(1_400m, total.Amount);
        Assert.Equal(1_410.26m, total.Charged);
        Assert.Equal(1_382m, total.Net);
        Assert.Equal(3, total.LineCount);

        Assert.Equal(total.Amount, total.ByBank.Sum(b => b.Amount));
        Assert.Equal(total.Charged, total.ByBank.Sum(b => b.Charged));
        Assert.Equal(total.Net, total.ByBank.Sum(b => b.Net));
        Assert.Equal(total.LineCount, total.ByBank.Sum(b => b.LineCount));
    }

    [Fact]
    public void ANamelessAccount_IsKeptSoTheAccountsStillAddUp()
    {
        // Card lines booked before the tender named its terminal. Dropping the row would leave the
        // accounts summing to less than the total directly above them, which reads as a bug in the
        // total rather than a gap in the history.
        var total = TenderBreakdown
            .Fold([StoreBorne(Garanti, 600m, 589m), Card(null, 400m, 400m, 400m)], Banks)
            .Single();

        var nameless = total.ByBank.Single(b => b.SettlementVaultId is null);

        Assert.Null(nameless.BankAccountName);
        Assert.Equal(400m, nameless.Amount);
        Assert.Equal(total.Amount, total.ByBank.Sum(b => b.Amount));
    }

    [Fact]
    public void AnAccountRemovedSinceTheMoneyArrived_KeepsItsFigures()
    {
        // A missing name does not make the money less real, so the row travels unnamed rather than
        // being dropped — the same reason the nameless row above is kept.
        var bank = TenderBreakdown
            .Fold([Card(bankAccountId: 404, amount: 250m, charged: 250m, net: 250m)], Banks)
            .Single()
            .ByBank.Single();

        Assert.Equal(404, bank.SettlementVaultId);
        Assert.Null(bank.BankAccountName);
        Assert.Equal(250m, bank.Amount);
    }

    [Fact]
    public void WhatTheDrawerTakesPhysically_CarriesNoAccountBreakdown()
    {
        // Cash would otherwise carry one nameless row repeating the total it already sits under.
        var totals = TenderBreakdown.Fold(
            [new TenderBankRow(TenderKind.Cash, null, 3, 5_000m, 5_000m, 5_000m), StoreBorne(Garanti, 1_000m, 982m)],
            Banks
        );

        Assert.Empty(totals.Single(t => t.TenderKind == TenderKind.Cash).ByBank);
        Assert.NotEmpty(totals.Single(t => t.TenderKind == TenderKind.CreditCard).ByBank);
    }

    [Fact]
    public void TheInstrumentsAndTheirAccounts_BothComeBackBiggestFirst()
    {
        // Ordered by the server so the two screens cannot disagree about what "biggest" meant. Both
        // used to re-sort on arrival, in two places free to drift apart.
        var totals = TenderBreakdown.Fold(
            [
                CustomerBorne(Kuveyt, goods: 400m, charged: 410.26m),
                StoreBorne(Garanti, 1_000m, 982m),
                new TenderBankRow(TenderKind.Cash, null, 1, 9_000m, 9_000m, 9_000m),
            ],
            Banks
        );

        Assert.Equal([TenderKind.Cash, TenderKind.CreditCard], totals.Select(t => t.TenderKind));

        Assert.Equal(
            [Garanti, Kuveyt],
            totals.Single(t => t.TenderKind == TenderKind.CreditCard).ByBank.Select(b => b.SettlementVaultId)
        );
    }

    [Fact]
    public void NoRows_IsAnEmptyAnswerRatherThanARowOfZeroes()
    {
        // A drawer that took nothing on the rails is absent, not present and empty: the block leaves
        // the card entirely rather than drawing a heading over nothing.
        Assert.Empty(TenderBreakdown.Fold([], Banks));
    }
}
