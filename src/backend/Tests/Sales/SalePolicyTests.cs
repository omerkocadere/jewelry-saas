using KuyumSmart.Domain.Sales;

namespace KuyumSmart.Tests.Sales;

/// <summary>
/// How far a seller may go on their own, and where the tenant stops caring who is asking.
/// </summary>
/// <remarks>
/// The reference ring: costs 1,370 has, labelled 1,781 has — ₺9.590 and ₺12.467 at a ₺7.000 gram. The
/// reference purchase: 2,60 g of 14K hurda, standard ₺10.374, metal ₺10.647.
/// </remarks>
public class SalePolicyTests
{
    private const decimal Label = 12_467m;
    private const decimal Cost = 9_590m;
    private const decimal Standard = 10_374m;
    private const decimal MetalValue = 10_647m;

    // ── Selling ───────────────────────────────────────────────────────────────

    [Fact]
    public void AtZeroLatitude_TheLabelIsTheSellerLimit()
    {
        // The default, and the whole point of the setting: the tenant's price is the price, and a seller
        // who wants to go under it asks.
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(Label, Label, Cost, 0m, isOwner: false).Verdict);
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(Label - 0.01m, Label, Cost, 0m, isOwner: false).Verdict);
    }

    [Fact]
    public void WithLatitude_ASellerMayHaggleDownToTheFloorAndNoFurther()
    {
        // 12.467 less 10% is 11.220,30.
        Assert.Equal(11_220.30m, SalePolicy.FloorUnder(Label, 10m));
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(11_220.30m, Label, Cost, 10m, isOwner: false).Verdict);
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(11_220.29m, Label, Cost, 10m, isOwner: false).Verdict);
    }

    [Fact]
    public void ASellerNeverReachesTheRedLine_BecauseTheLatitudeBindsFirst()
    {
        // A latitude wide enough to cross the cost still refuses at the cost, not at the floor — the
        // two lines are checked in the order that makes the tighter one win whichever it is.
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(Cost - 1m, Label, Cost, 90m, isOwner: false).Verdict);
    }

    [Fact]
    public void AnOwnerIsNotBoundByTheLatitude_ButIsAskedAboutTheCost()
    {
        // ₺10.000 is a fifth under the label — refused for staff at zero latitude — and still over the
        // ₺9.590 cost, so the owner is simply allowed. Deliberately not "half the label": that lands
        // under the cost and would be testing the red line while claiming to test the yellow one.
        Assert.Equal(PriceVerdict.Refused, SalePolicy.ForSale(10_000m, Label, Cost, 0m, isOwner: false).Verdict);
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(10_000m, Label, Cost, 0m, isOwner: true).Verdict);

        // A kuruş under the cost is a different question, and the answer is a question back.
        Assert.Equal(
            PriceVerdict.NeedsConfirmation,
            SalePolicy.ForSale(Cost - 0.01m, Label, Cost, 0m, isOwner: true).Verdict
        );
    }

    [Fact]
    public void SellingAboveTheLabel_IsNeverAnyonesProblem()
    {
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(Label * 2m, Label, Cost, 0m, isOwner: false).Verdict);
    }

    [Fact]
    public void AnUnpricedLine_HasNoFloorToBeUnder()
    {
        // No label and no cost: a rate outage, or a piece nothing quotes. Refusing here would stop the
        // counter over a missing figure rather than over a bad price.
        Assert.Equal(PriceVerdict.Allowed, SalePolicy.ForSale(1m, label: null, cost: null, 0m, isOwner: false).Verdict);
    }

    // ── Buying ────────────────────────────────────────────────────────────────

    [Fact]
    public void AtZeroLatitude_TheStandardIsTheSellerCeiling()
    {
        // This is the case that started it: a seller paying 1000 milyem for metal that holds 585.
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForPurchase(Standard, Standard, MetalValue, 0m, isOwner: false).Verdict
        );
        Assert.Equal(
            PriceVerdict.Refused,
            SalePolicy.ForPurchase(Standard + 0.01m, Standard, MetalValue, 0m, isOwner: false).Verdict
        );
    }

    [Fact]
    public void PayingOverTheMetalItself_IsRefusedForStaffAndQuestionedForAnOwner()
    {
        var overMelt = MetalValue + 1m;

        Assert.Equal(
            PriceVerdict.Refused,
            SalePolicy.ForPurchase(overMelt, Standard, MetalValue, 50m, isOwner: false).Verdict
        );
        Assert.Equal(
            PriceVerdict.NeedsConfirmation,
            SalePolicy.ForPurchase(overMelt, Standard, MetalValue, 0m, isOwner: true).Verdict
        );
    }

    [Fact]
    public void ACoinHasNoMeltCeiling_BecauseItsWorthIsAQuoteNotAMelt()
    {
        // A çeyrek costs more than the gold in it — that is what a coin is. A melt ceiling here would
        // refuse every coin the tenant buys.
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForPurchase(50_000m, standard: 50_000m, metalValue: null, 0m, isOwner: false).Verdict
        );
    }

    // ── The two ends of the same number ───────────────────────────────────────

    [Fact]
    public void TheLatitudeWidensBothDirectionsEqually()
    {
        Assert.Equal(900m, SalePolicy.FloorUnder(1000m, 10m));
        Assert.Equal(1100m, SalePolicy.CeilingOver(1000m, 10m));
    }

    [Fact]
    public void TheLimitsRoundOutward_SoAPrintedLimitIsAnAcceptedOne()
    {
        // 333,33 exactly: the floor rounds down and the ceiling up, because a figure the POS shows as
        // the limit has to be one the server takes. Rounding to nearest leaves a kuruş that reads as
        // allowed and is refused.
        Assert.Equal(333.33m, SalePolicy.FloorUnder(1000m, 66.667m));
        Assert.Equal(1666.67m, SalePolicy.CeilingOver(1000m, 66.667m));
    }

    // ── What the refusal is allowed to say ────────────────────────────────

    [Fact]
    public void TheSellersOwnFloorIsQuotedBack_BecauseTheCounterCouldAlreadyComputeIt()
    {
        // label × (1 − latitude), which `SellerLimits` prints client-side from the same two numbers.
        // Quoting it discloses nothing and saves the seller retyping until something sticks — which is
        // the whole point, since the floor moves with the metal and their screen is a snapshot.
        var ruling = SalePolicy.ForSale(11_220.29m, Label, Cost, 10m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Equal(11_220.30m, ruling.Limit);
    }

    [Fact]
    public void UnderTheCost_TheLimitIsWithheld_BecauseNamingItWouldBeNamingTheCost()
    {
        // A latitude wide enough that the floor (₺1.246,70) falls below the cost (₺9.590): the line that
        // actually binds is the cost, and the one number a seller must never be handed is the cost.
        var ruling = SalePolicy.ForSale(Cost - 1m, Label, Cost, 90m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Null(ruling.Limit);
    }

    [Fact]
    public void AnOwnerIsNeverQuotedALimit_BecauseTheOnlyLineTheyMeetIsTheCost()
    {
        var ruling = SalePolicy.ForSale(Cost - 0.01m, Label, Cost, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, ruling.Verdict);
        Assert.Null(ruling.Limit);
    }

    [Fact]
    public void AnUnpricedLine_QuotesNothing_BecauseThereIsNoLineToQuote()
    {
        Assert.Null(SalePolicy.ForSale(1m, label: null, cost: null, 0m, isOwner: false).Limit);
    }

    [Fact]
    public void AnAllowedLineCarriesNoLimit()
    {
        Assert.Null(SalePolicy.ForSale(Label, Label, Cost, 0m, isOwner: false).Limit);
    }

    [Fact]
    public void BuyingQuotesTheCeilingTheSameWay()
    {
        var ruling = SalePolicy.ForPurchase(Standard + 0.01m, Standard, MetalValue, 0m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Equal(Standard, ruling.Limit);
    }

    [Fact]
    public void OverTheMelt_TheLimitIsWithheldWhenTheMeltIsTheTighterLine()
    {
        // 50% latitude puts the ceiling at ₺15.561, well over the ₺10.647 the metal is worth — so the
        // melt is what refuses, and the ceiling would be a number that still gets rejected.
        var ruling = SalePolicy.ForPurchase(MetalValue + 1m, Standard, MetalValue, 50m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Null(ruling.Limit);
    }

    // ── The line that IS the cost, and who may be told it ──────────────────

    [Fact]
    public void TheQuestionCarriesTheLineItCrossed_SoTheOwnerKnowsWhatTheyAreAgreeingTo()
    {
        // "Bu satır mağazanın zararına" is not a question anybody can answer. ₺9.589 against a ₺9.590
        // cost is a lira; the same sentence covers five thousand. The figure is in hand at the verdict.
        var ruling = SalePolicy.ForSale(Cost - 1m, Label, Cost, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, ruling.Verdict);
        Assert.Equal(Cost, ruling.Crossed);
    }

    [Fact]
    public void BuyingCarriesTheMeltTheSameWay()
    {
        var ruling = SalePolicy.ForPurchase(MetalValue + 1m, Standard, MetalValue, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, ruling.Verdict);
        Assert.Equal(MetalValue, ruling.Crossed);
    }

    [Fact]
    public void NoRefusalEverCarriesTheCrossedLine_BecauseOnlyAnOwnerReachesTheVerdictThatDoes()
    {
        // The whole safety of `Crossed` is that one factory writes it and both policies reach that
        // factory under `isOwner` alone. A staff refusal that carried it would hand a seller the cost
        // on a screen a customer can read — the disclosure `Limit` is nullable to avoid.
        Assert.Null(SalePolicy.ForSale(Cost - 1m, Label, Cost, 90m, isOwner: false).Crossed);
        Assert.Null(SalePolicy.ForSale(11_220.29m, Label, Cost, 10m, isOwner: false).Crossed);
        Assert.Null(SalePolicy.ForPurchase(MetalValue + 1m, Standard, MetalValue, 50m, isOwner: false).Crossed);
        Assert.Null(SalePolicy.ForPurchase(Standard + 0.01m, Standard, MetalValue, 0m, isOwner: false).Crossed);
    }

    // ── The red line is money, so it is compared to the kuruş ─────────────────
    //
    // A zero-margin piece is labelled with its cost rounded to the kuruş. The cost itself carries four
    // more decimals, and a price at the label sat under it by what the rounding dropped.

    private const decimal CostRoundedDown = 16_301.3624m;
    private const decimal CostRoundedUp = 21_233.1393m;

    [Fact]
    public void AZeroMarginPieceAtItsLabel_WhoseCostRoundedDown_IsNotALoss_ForAnOwner()
    {
        var ruling = SalePolicy.ForSale(16_301.36m, CostRoundedDown, CostRoundedDown, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.Allowed, ruling.Verdict);
        Assert.Null(ruling.Crossed);
    }

    [Fact]
    public void AZeroMarginPieceAtItsLabel_WhoseCostRoundedDown_IsNotRefused_ForStaff()
    {
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForSale(16_301.36m, CostRoundedDown, CostRoundedDown, 0m, isOwner: false).Verdict
        );
    }

    [Fact]
    public void AKurusUnderTheCost_IsStillALoss_AndTheQuestionNamesTheCostInMoney()
    {
        var owner = SalePolicy.ForSale(16_301.35m, CostRoundedDown, CostRoundedDown, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, owner.Verdict);
        Assert.Equal(16_301.36m, owner.Crossed);

        Assert.Equal(
            PriceVerdict.Refused,
            SalePolicy.ForSale(16_301.35m, CostRoundedDown, CostRoundedDown, 0m, isOwner: false).Verdict
        );
    }

    [Fact]
    public void WhenTheCostRoundsUp_ThePriceAtTheLabelIsAllowed_AndAKurusUnderIsAskedAbout()
    {
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForSale(21_233.14m, CostRoundedUp, CostRoundedUp, 0m, isOwner: true).Verdict
        );

        var under = SalePolicy.ForSale(21_233.13m, CostRoundedUp, CostRoundedUp, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, under.Verdict);
        Assert.Equal(21_233.14m, under.Crossed);
    }

    [Fact]
    public void ARefusalQuotesItsLimit_WhenTheFloorIsAsHighAsTheCostInMoney()
    {
        // The floor is 16.301,36 and the cost 16.301,3624: the same kuruş, so the seller's own line is
        // the binding one and quoting it names nothing the label did not.
        var ruling = SalePolicy.ForSale(16_301.35m, 16_301.3624m, CostRoundedDown, 0m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Equal(16_301.36m, ruling.Limit);
    }

    /// <summary>
    /// The two lines a kuruş apart, the cost on top: a floor of 21.233,13 under a cost that is ₺21.233,14
    /// in money. A seller at their own floor is under the cost, and the line that refuses them is the
    /// cost — so the refusal names no figure. Quoting the floor would name a price that is still refused.
    /// </summary>
    [Fact]
    public void ASellerAtAFloorAKurusUnderTheCost_IsRefusedWithoutAFigure()
    {
        var ruling = SalePolicy.ForSale(21_233.13m, label: 21_233.13m, cost: CostRoundedUp, 0m, isOwner: false);

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Null(ruling.Limit);
    }

    [Fact]
    public void BuyingAtTheMeltInMoney_WhoseValueRoundedDown_IsAllowed_AndAKurusOverIsAskedAbout()
    {
        // 7.690,5621: the red line moved down to 7.690,56.
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForPurchase(7_690.56m, standard: null, metalValue: 7_690.5621m, 0m, isOwner: true).Verdict
        );

        var over = SalePolicy.ForPurchase(7_690.57m, standard: null, metalValue: 7_690.5621m, 0m, isOwner: true);

        Assert.Equal(PriceVerdict.NeedsConfirmation, over.Verdict);
        Assert.Equal(7_690.56m, over.Crossed);
    }

    [Fact]
    public void BuyingAtTheMelt_WhoseValueRoundedUp_IsAllowedAtTheRoundedFigure()
    {
        // 7.690,5661: the red line moved up to 7.690,57, so a purchase at 7.690,57 is no longer above it.
        // Before, 7.690,57 was over 7.690,5661 by a sliver.
        Assert.Equal(
            PriceVerdict.Allowed,
            SalePolicy.ForPurchase(7_690.57m, standard: null, metalValue: 7_690.5661m, 0m, isOwner: true).Verdict
        );
    }

    /// <summary>
    /// Buying, a refusal over the melt quotes the seller's own ceiling only when that ceiling is at or
    /// under the metal's worth <i>in money</i>. Metal worth 7.690,5661 is ₺7.690,57: a ceiling of 7.690,57
    /// is the same kuruş, so it is the binding line and is quoted — measured against the unrounded figure
    /// it sat a sliver over it, and the seller was refused with nothing to read.
    /// </summary>
    [Fact]
    public void ARefusedPurchaseQuotesItsCeiling_WhenTheCeilingIsNoHigherThanTheMeltInMoney()
    {
        var ruling = SalePolicy.ForPurchase(
            7_690.58m,
            standard: 7_690.57m,
            metalValue: 7_690.5661m,
            0m,
            isOwner: false
        );

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Equal(7_690.57m, ruling.Limit);
    }

    /// <summary>
    /// The mirror of it: metal worth 7.690,5621 is ₺7.690,56, a kuruş under the same ceiling. The melt is
    /// the tighter line, and quoting the ceiling would name a price that is still refused.
    /// </summary>
    [Fact]
    public void ARefusedPurchaseQuotesNothing_WhenItsCeilingIsAKurusOverTheMeltInMoney()
    {
        var ruling = SalePolicy.ForPurchase(
            7_690.57m,
            standard: 7_690.57m,
            metalValue: 7_690.5621m,
            0m,
            isOwner: false
        );

        Assert.Equal(PriceVerdict.Refused, ruling.Verdict);
        Assert.Null(ruling.Limit);
    }

    [Fact]
    public void AnAllowedLineCarriesNoCrossedLine_ForEitherSideAndEitherRole()
    {
        Assert.Null(SalePolicy.ForSale(Label, Label, Cost, 0m, isOwner: true).Crossed);
        Assert.Null(SalePolicy.ForPurchase(Standard, Standard, MetalValue, 0m, isOwner: true).Crossed);
        Assert.Null(PriceRuling.Allowed.Crossed);
    }
}
