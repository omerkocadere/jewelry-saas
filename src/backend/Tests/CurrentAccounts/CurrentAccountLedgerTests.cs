using FluentValidation.TestHelper;
using KuyumSmart.Application.CurrentAccounts.PostEntry;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Valuables;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.CurrentAccounts;

/// <summary>
/// Pins the current-account (cari) sign convention and the guard that keeps entries from carrying the
/// wrong one.
/// </summary>
/// <remarks>
/// <para><b>One convention, everywhere: positive means the customer owes us.</b> A sign flipped in one
/// handler does not fail, it reverses a balance — the tenant chases a customer who is owed money, or
/// writes off a debt that is real. Nothing downstream can detect it, because a reversed balance is a
/// perfectly valid number.</para>
///
/// <para>So the direction is not left to the caller and never travels in the sign of an amount. Each
/// entry type declares its own; only the two that genuinely go both ways — a correction and an
/// opening balance — ask for one, and they refuse to be posted without it.</para>
/// </remarks>
public class CurrentAccountLedgerTests
{
    private const int AccountId = 42;

    private static readonly CurrentAccountEntryContext Context = new(
        DateTimeOffset.UnixEpoch,
        ActorId: 1,
        ActorFullName: "Test Seller"
    );

    private static CurrentAccountEntry Entry(
        CurrentAccountEntryType type,
        decimal amount,
        LedgerDirection? direction = null,
        SettlementUnit unit = SettlementUnit.TRY
    ) => CurrentAccountEntry.Create(AccountId, unit, amount, type, Context, direction);

    // ── Sign convention ───────────────────────────────────────────────────────

    [Fact]
    public void Sale_PutsTheCustomerInDebt()
    {
        // Goods went out unpaid for. The customer owes.
        Assert.Equal(1, CurrentAccountEntryType.Sale.NaturalSign());
    }

    [Fact]
    public void Collection_ReducesWhatTheCustomerOwes()
    {
        // Money came in over the counter.
        Assert.Equal(-1, CurrentAccountEntryType.Collection.NaturalSign());
    }

    [Fact]
    public void Purchase_PutsTheTenantInDebt()
    {
        // The tenant bought scrap and has not paid for it yet — it owes the customer.
        Assert.Equal(-1, CurrentAccountEntryType.Purchase.NaturalSign());
    }

    [Fact]
    public void Payment_ReducesWhatTheTenantOwes()
    {
        Assert.Equal(1, CurrentAccountEntryType.Payment.NaturalSign());
    }

    [Theory]
    [InlineData(CurrentAccountEntryType.Adjustment)]
    [InlineData(CurrentAccountEntryType.OpeningBalance)]
    public void CorrectionTypes_HaveNoNaturalSign(CurrentAccountEntryType type)
    {
        Assert.Null(type.NaturalSign());
    }

    [Fact]
    public void EveryEntryType_IsClassified()
    {
        // A type nobody assigned a sign to would slip past the factory guard entirely.
        foreach (var type in Enum.GetValues<CurrentAccountEntryType>())
        {
            var sign = type.NaturalSign();
            Assert.True(sign is null or 1 or -1, $"{type} has an impossible natural sign: {sign}");
        }
    }

    // ── What may be typed in by hand ──────────────────────────────────────────

    [Theory]
    [InlineData(CurrentAccountEntryType.Collection)]
    [InlineData(CurrentAccountEntryType.Payment)]
    [InlineData(CurrentAccountEntryType.Adjustment)]
    [InlineData(CurrentAccountEntryType.OpeningBalance)]
    public void CounterEntries_CanBePostedByHand(CurrentAccountEntryType type)
    {
        // Money over the counter, a correction, and the balance a customer walked in with. All three
        // are things a person knows and the system does not.
        Assert.True(type.IsPostableByHand());
    }

    [Theory]
    [InlineData(CurrentAccountEntryType.Sale)]
    [InlineData(CurrentAccountEntryType.Purchase)]
    public void DocumentEntries_CannotBePostedByHand(CurrentAccountEntryType type)
    {
        // A sale is a consequence of a document. Typed straight onto the ledger it would be a debt
        // with nothing behind it — nothing to show the customer, and nothing to reverse when the
        // document is cancelled.
        Assert.False(type.IsPostableByHand());
    }

    // ── The factory guard ─────────────────────────────────────────────────────

    [Fact]
    public void Create_StoresTheAmountSignedByTheType()
    {
        Assert.Equal(1000m, Entry(CurrentAccountEntryType.Sale, 1000m).Amount);
        Assert.Equal(-1000m, Entry(CurrentAccountEntryType.Collection, 1000m).Amount);
    }

    [Theory]
    [InlineData(-1000)]
    [InlineData(0)]
    public void Create_RejectsAnythingButAPositiveMagnitude(decimal amount)
    {
        // Direction never travels in the sign — that is the whole point of the signature. A zero
        // entry moves no balance and only adds noise to a statement.
        Assert.Throws<ArgumentOutOfRangeException>(() => Entry(CurrentAccountEntryType.Sale, amount));
    }

    /// <summary>
    /// Zero as the ledger holds it. Four milligrams of has is a figure on a fiş and 0,00 on the ledger: stored,
    /// it was a statement line that moved nothing, and the fiş that wrote it could never be cancelled — the
    /// entry undoing it is an entry of nothing too. Half a centigram is the first figure the ledger keeps.
    /// </summary>
    [Theory]
    [InlineData(0.001)]
    [InlineData(0.004)]
    public void Create_RejectsAFigureTheLedgerHoldsAsNothing(decimal amount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Entry(CurrentAccountEntryType.Sale, amount, unit: SettlementUnit.PureGoldGram)
        );
    }

    [Fact]
    public void Create_KeepsHalfACentigram_AsOne()
    {
        Assert.Equal(0.01m, Entry(CurrentAccountEntryType.Sale, 0.005m, unit: SettlementUnit.PureGoldGram).Amount);
    }

    /// <summary>The same rule where a figure is typed by hand: refused on its field, before the factory is reached.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(0.004, false)]
    [InlineData(0.005, true)]
    [InlineData(0.01, true)]
    public void AHandTypedEntry_IsAFigureTheLedgerKeeps(decimal amount, bool accepted)
    {
        var typed = new PostCurrentAccountEntryCommand(
            CounterpartyId: 7,
            SettlementUnit.PureGoldGram,
            amount,
            CurrentAccountEntryType.Adjustment,
            LedgerDirection.Debit,
            OccurredAt: null,
            VaultId: null,
            Description: null
        );

        var result = new PostCurrentAccountEntryCommandValidator(new FakeLocalizer()).TestValidate(typed);

        if (accepted)
            result.ShouldNotHaveValidationErrorFor(nameof(PostCurrentAccountEntryCommand.Amount));
        else
            result.ShouldHaveValidationErrorFor(nameof(PostCurrentAccountEntryCommand.Amount));
    }

    [Theory]
    [InlineData(CurrentAccountEntryType.Adjustment, LedgerDirection.Debit, 500)]
    [InlineData(CurrentAccountEntryType.Adjustment, LedgerDirection.Credit, -500)]
    [InlineData(CurrentAccountEntryType.OpeningBalance, LedgerDirection.Debit, 500)]
    [InlineData(CurrentAccountEntryType.OpeningBalance, LedgerDirection.Credit, -500)]
    public void Create_LetsCorrectionTypesGoEitherWay(
        CurrentAccountEntryType type,
        LedgerDirection direction,
        decimal expected
    )
    {
        Assert.Equal(expected, Entry(type, 500m, direction).Amount);
    }

    [Theory]
    [InlineData(CurrentAccountEntryType.Adjustment)]
    [InlineData(CurrentAccountEntryType.OpeningBalance)]
    public void Create_RefusesACorrectionWithNoDirection(CurrentAccountEntryType type)
    {
        // Better to fail loudly than to guess: neither debit nor credit is the safe default for a
        // correction, and a wrong guess reverses a balance in silence.
        Assert.Throws<ArgumentNullException>(() => Entry(type, 500m));
    }

    [Fact]
    public void Create_IgnoresADirectionOnATypeThatHasItsOwn()
    {
        // The type wins. A caller that passes the wrong direction alongside a sale cannot flip it.
        Assert.Equal(1000m, Entry(CurrentAccountEntryType.Sale, 1000m, LedgerDirection.Credit).Amount);
    }

    /// <summary>
    /// The ledger keeps two decimals, for lira and for grams alike, and the entry is rounded to them here —
    /// away from zero, on the magnitude — rather than by the column as it is stored. The balance is moved by
    /// this figure (<c>CurrentAccountBalance.Post</c>), so anything finer left on it is a balance that stops
    /// agreeing with its own statement: has comes off a fiş with its milligram.
    /// </summary>
    [Theory]
    [InlineData(CurrentAccountEntryType.Sale, 1.234, 1.23)]
    [InlineData(CurrentAccountEntryType.Sale, 1.235, 1.24)]
    [InlineData(CurrentAccountEntryType.Collection, 0.125, -0.13)]
    [InlineData(CurrentAccountEntryType.Collection, 4000, -4000)]
    public void Create_HoldsTheAmountAtTheLedgersPrecision(CurrentAccountEntryType type, decimal amount, decimal held)
    {
        var entry = Entry(type, amount, unit: SettlementUnit.PureGoldGram);

        Assert.Equal(held, entry.Amount);

        var balance = CurrentAccountBalance.Open(AccountId, SettlementUnit.PureGoldGram);
        balance.Post(entry);
        Assert.Equal(held, balance.Balance);
    }

    [Fact]
    public void Create_SnapshotsWhoPostedIt()
    {
        // The statement has to keep reading correctly after the seller leaves and their user row goes.
        Assert.Equal("Test Seller", Entry(CurrentAccountEntryType.Sale, 1m).ActorFullName);
    }

    // ── Taking an entry back ──────────────────────────────────────────────────

    [Theory]
    [InlineData(CurrentAccountEntryType.Sale, 1500, -1500)]
    [InlineData(CurrentAccountEntryType.Payment, 250, -250)]
    [InlineData(CurrentAccountEntryType.Purchase, 625, 625)]
    [InlineData(CurrentAccountEntryType.Collection, 400, 400)]
    public void Reverse_IsTheSameAmountTheOtherWay_AsACorrection(
        CurrentAccountEntryType type,
        decimal amount,
        decimal expected
    )
    {
        // A cancelled fiş takes its debt back off the customer; a cancelled purchase takes the tenant's
        // back off the supplier. Flipped, either would double what it meant to cancel.
        var reversal = Entry(type, amount).Reverse(DateTimeOffset.UnixEpoch, actorId: 2, "Owner", "İade");

        Assert.Equal(expected, reversal.Amount);
        Assert.Equal(CurrentAccountEntryType.Adjustment, reversal.EntryType);
    }

    [Fact]
    public void Reverse_IsFiledUnderTheOriginalsSourceAndDrawer_WithItsOwnStamps()
    {
        var original = CurrentAccountEntry.Create(
            AccountId,
            SettlementUnit.PureGoldGram,
            12.5m,
            CurrentAccountEntryType.Purchase,
            Context with
            {
                SourceKind = CurrentAccountSourceKind.StockPurchase,
                SourceId = 7,
                VaultId = 3,
            }
        );
        var takenBackAt = DateTimeOffset.UnixEpoch.AddDays(2);

        var reversal = original.Reverse(takenBackAt, actorId: 2, "Owner", "SA-000007");

        // The statement shows the correction beside the purchase it corrects, in the same unit...
        Assert.Equal(AccountId, reversal.CurrentAccountId);
        Assert.Equal(SettlementUnit.PureGoldGram, reversal.Unit);
        Assert.Equal(CurrentAccountSourceKind.StockPurchase, reversal.SourceKind);
        Assert.Equal(7, reversal.SourceId);
        Assert.Equal(3, reversal.VaultId);

        // ...and says when it was taken back, by whom and why — not when it was bought.
        Assert.Equal(takenBackAt, reversal.OccurredAt);
        Assert.Equal(2, reversal.ActorId);
        Assert.Equal("Owner", reversal.ActorFullName);
        Assert.Equal("SA-000007", reversal.Description);
    }

    // ── Posting to a balance ──────────────────────────────────────────────────

    [Fact]
    public void Balance_StartsAtZero()
    {
        Assert.Equal(0m, CurrentAccountBalance.Open(AccountId, SettlementUnit.TRY).Balance);
    }

    [Fact]
    public void Balance_AccumulatesEntriesInOrderOfPosting()
    {
        var balance = CurrentAccountBalance.Open(AccountId, SettlementUnit.TRY);

        balance.Post(Entry(CurrentAccountEntryType.Sale, 100_000m));
        balance.Post(Entry(CurrentAccountEntryType.Collection, 30_000m));

        Assert.Equal(70_000m, balance.Balance);
    }

    [Fact]
    public void Balance_GoesNegative_WhenTheTenantOwesTheCustomer()
    {
        // The scrap a customer brought was worth more than what they bought. Perfectly ordinary.
        var balance = CurrentAccountBalance.Open(AccountId, SettlementUnit.TRY);

        balance.Post(Entry(CurrentAccountEntryType.Sale, 100_000m));
        balance.Post(Entry(CurrentAccountEntryType.Purchase, 130_000m));

        Assert.Equal(-30_000m, balance.Balance);
    }

    [Fact]
    public void Balance_RefusesAnEntryInAnotherUnit()
    {
        // A gold debt is not a lira debt. Mixing them silently is how "20 grams" becomes "20 lira".
        var balance = CurrentAccountBalance.Open(AccountId, SettlementUnit.PureGoldGram);

        Assert.Throws<InvalidOperationException>(() => balance.Post(Entry(CurrentAccountEntryType.Sale, 100m)));
    }

    [Fact]
    public void Balance_RefusesAnEntryForAnotherAccount()
    {
        var balance = CurrentAccountBalance.Open(currentAccountId: 99, SettlementUnit.TRY);

        Assert.Throws<InvalidOperationException>(() => balance.Post(Entry(CurrentAccountEntryType.Sale, 100m)));
    }

    [Fact]
    public void GoldDebt_IsCarriedInGrams()
    {
        // "Bana 20 gram borcu var" is the jeweler's own sentence — the ledger has to be able to say it.
        var balance = CurrentAccountBalance.Open(AccountId, SettlementUnit.PureGoldGram);

        balance.Post(Entry(CurrentAccountEntryType.Sale, 20m, unit: SettlementUnit.PureGoldGram));

        Assert.Equal(20m, balance.Balance);
    }
}
