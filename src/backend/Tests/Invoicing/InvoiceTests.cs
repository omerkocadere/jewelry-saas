using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>An order's invoice: claimed before anything is sent, settled by what PayFlex answers, never sent twice blind.</summary>
public class InvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static SpecialBasePlan Plan(decimal total = 10_000m) =>
        SpecialBasePlan
            .Create(
                TaxScheme.GoldSpecialBase,
                total,
                "TRY",
                20m,
                20m,
                [new InvoicedItem { Name = "Bileklik", Quantity = 1m }]
            )
            .Value;

    private static readonly SellerIdentity Seller = new() { Title = "Kuyumcu", TaxNumber = "1234567890" };

    private static readonly ShippingCarrier Carrier = new() { Title = "Kargo A.Ş.", TaxNumber = "9860008925" };

    private static readonly InvoiceSource TheOrder = InvoiceSource.Order(7, MarketplaceChannel.Ikas, "order-1", "1001");

    private static readonly InvoiceSource TheSale = InvoiceSource.Sale(7, 42, "2026-00042");

    /// <summary>An attempt through PayFlex institution 4242 — none for the demo, which sends nothing.</summary>
    private static InvoiceAttempt Attempt(
        InvoicingMode mode = InvoicingMode.PayFlexTest,
        bool buyerIsCompany = false,
        InvoiceOrigin origin = InvoiceOrigin.Manual,
        decimal total = 10_000m,
        DateTimeOffset? at = null
    ) =>
        new(
            InvoiceKind.EArchive,
            buyerIsCompany,
            origin,
            Plan(total),
            Seller,
            Carrier,
            mode == InvoicingMode.Simulation ? null : 4242,
            at ?? Now
        );

    private static Invoice Claim(InvoicingMode mode = InvoicingMode.PayFlexTest) =>
        Invoice.Claim(TheOrder, mode, Attempt(mode));

    [Fact]
    public void AClaim_IsTheFirstAttempt_PendingAndCarryingWhatWillBeInvoiced()
    {
        var invoice = Claim();

        Assert.Equal(7, invoice.TenantId);
        Assert.Equal(InvoiceStatus.Pending, invoice.Status);
        Assert.Equal(4242, invoice.PayFlexInstitutionId);
        Assert.Equal(1, invoice.Attempt);
        Assert.NotEqual(Guid.Empty, invoice.TrackNumber);
        Assert.Equal(10_000m, invoice.Total);
        Assert.Equal(1_666.67m, invoice.SpecialBase);
        Assert.Equal(333.33m, invoice.VatAmount);
        Assert.Equal(20m, invoice.LaborSharePercent);
        Assert.Equal("Bileklik", Assert.Single(invoice.Items).Name);
        Assert.Equal([8_000m, 1_666.67m], invoice.Plan.Lines.Select(l => l.Amount));
        Assert.Same(Seller, invoice.Seller);
    }

    [Fact]
    public void ASaleIsNamedOnItsInvoice_ByItsChannelWhenAnOrder_AndByItsNumberWhenAFis()
    {
        var order = Invoice.Claim(TheOrder, InvoicingMode.Simulation, Attempt(InvoicingMode.Simulation));
        var fis = Invoice.Claim(TheSale, InvoicingMode.Simulation, Attempt(InvoicingMode.Simulation));

        // The screens keep the number they have always shown; the invoice itself says whose number it is.
        Assert.Equal(("ikas-1001", "1001"), (order.NumberOnInvoice, order.SourceNumber));
        Assert.Equal(("2026-00042", "2026-00042"), (fis.NumberOnInvoice, fis.SourceNumber));
    }

    [Theory]
    [InlineData("1050-SenderUnit", "1050")]
    [InlineData("E26", "26")]
    [InlineData("1375", "1375")]
    public void ARefusedInvoice_ShowsTheCodePayFlexGave_ThoughFiledUnderOurs(string filed, string shown)
    {
        var invoice = Claim();
        invoice.MarkFailed(filed, "Kontrol başarısız.");

        var dto = InvoiceStateDto.From(invoice);

        // The screens decide by the filed code; the one they show as PayFlex's is PayFlex's own.
        Assert.Equal((filed, shown), (dto.ErrorCode, dto.PayFlexCode));
    }

    [Fact]
    public void NoInvoice_ShowsACodePayFlexNeverGave()
    {
        var neverArrived = Claim();
        neverArrived.MarkNeverArrived();
        var refusedWithoutCode = Claim();
        refusedWithoutCode.MarkFailed(null, "Kontrol başarısız.");
        var unissuable = Invoice.Unissuable(
            TheOrder,
            InvoicingMode.PayFlexTest,
            InvoiceOrigin.Automatic,
            InvoicingErrors.UnsupportedCurrency("USD"),
            Now
        );

        Assert.All(
            new[] { neverArrived, refusedWithoutCode, unissuable, Claim() },
            invoice => Assert.Null(InvoiceStateDto.From(invoice).PayFlexCode)
        );
    }

    [Fact]
    public void EveryChannel_HasANameForTheInvoice()
    {
        // A channel added without one would be refused only when its first order is invoiced.
        var tokens = Enum.GetValues<MarketplaceChannel>().Select(c => c.InvoiceToken()).ToList();

        Assert.All(tokens, token => Assert.False(string.IsNullOrWhiteSpace(token)));
        Assert.Equal(tokens.Count, tokens.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Sent_ThenIssued_KeepsWhatPayFlexToldUs()
    {
        var invoice = Claim();

        invoice.MarkSent("KGA2026000000001", 42, "https://view/1");
        invoice.MarkIssued(Now, invoiceNumber: null, viewUrl: null);

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal("KGA2026000000001", invoice.InvoiceNumber);
        Assert.Equal(42, invoice.ReferenceNumber);
        Assert.Equal("https://view/1", invoice.ViewUrl);
        Assert.Equal(Now, invoice.IssuedAt);
    }

    [Fact]
    public void ARetry_IsANewAttemptWithANewTrackNumber_AndForgetsTheRefusal()
    {
        var invoice = Claim();
        var first = invoice.TrackNumber;
        invoice.MarkChecked(Now.AddMinutes(5));
        invoice.MarkFailed("0002", "FATURA BİLGİSİ EKSİK");

        invoice.Retry(
            Attempt(buyerIsCompany: true, origin: InvoiceOrigin.Automatic, total: 5_000m, at: Now.AddHours(1))
        );

        Assert.Equal(InvoiceStatus.Pending, invoice.Status);
        Assert.Equal(2, invoice.Attempt);
        Assert.NotEqual(first, invoice.TrackNumber);
        // A new attempt is asked about from its own start, and has not been asked about yet.
        Assert.Equal(Now.AddHours(1), invoice.AttemptedAt);
        Assert.Null(invoice.CheckedAt);
        Assert.Null(invoice.ErrorCode);
        Assert.Null(invoice.ErrorMessage);
        Assert.Equal(5_000m, invoice.Total);
        Assert.Equal(InvoiceOrigin.Automatic, invoice.Origin);
        Assert.True(invoice.BuyerIsCompany);
    }

    [Fact]
    public void OnlyARefusal_IsRetried()
    {
        var invoice = Claim();
        Assert.Throws<InvalidOperationException>(() => invoice.Retry(Attempt()));

        invoice.MarkSent(null, null, null);
        Assert.Throws<InvalidOperationException>(() => invoice.Retry(Attempt()));

        invoice.MarkIssued(Now, null, null);
        Assert.Throws<InvalidOperationException>(() => invoice.Retry(Attempt()));
    }

    [Fact]
    public void OnlyAPendingAttempt_CanHaveNeverArrived()
    {
        var pending = Claim();
        pending.MarkNeverArrived();
        Assert.Equal(
            (InvoiceStatus.Failed, Invoice.NeverArrivedCode, (string?)null),
            (pending.Status, pending.ErrorCode, pending.ErrorMessage)
        );
        Assert.True(pending.IsUnresolved);

        // Accepted by PayFlex, it stands there numbered — whatever a later inquiry says.
        var sent = Claim();
        sent.MarkSent("KGA2026000000001", 42, null);
        Assert.Throws<InvalidOperationException>(() => sent.MarkNeverArrived());
    }

    [Fact]
    public void ASentInvoice_MayStillBeRefusedOnItsWay()
    {
        var invoice = Claim();
        invoice.MarkSent("KGA2026000000001", 42, null);

        invoice.MarkFailed("E10", "Zarf GİB'e iletilemedi");

        Assert.Equal(InvoiceStatus.Failed, invoice.Status);
    }

    [Fact]
    public void AnIssuedInvoice_CannotFailAfterwards()
    {
        var invoice = Claim();
        invoice.MarkIssued(Now, "KGA1", null);

        Assert.Throws<InvalidOperationException>(() => invoice.MarkFailed("0001", "x"));
    }

    [Theory]
    [InlineData("Alıcı 12345678901 kayıtlı değil", "Alıcı *** kayıtlı değil")]
    [InlineData("VKN 1234567890 hatalı", "VKN *** hatalı")]
    [InlineData("Satır 3, tutar 123456789", "Satır 3, tutar 123456789")]
    [InlineData("Uzun 123456789012 sayı", "Uzun 123456789012 sayı")]
    public void AReasonPayFlexGives_IsKeptWithoutIdentityNumbers(string reason, string kept) =>
        Assert.Equal(kept, Invoice.Masked(reason));

    [Fact]
    public void AReasonPayFlexGives_IsCutToItsColumn() =>
        Assert.Equal(Invoice.ErrorMessageMaxLength, Invoice.Masked(new string('x', 900)).Length);

    [Fact]
    public void TheDemo_NumbersItsInvoiceFromItsRow_InAShapeGibNeverIssues()
    {
        var invoice = Claim(InvoicingMode.Simulation);
        typeof(Invoice).GetProperty(nameof(Invoice.Id))!.SetValue(invoice, 123);

        invoice.IssueAsDemo(Now, 2026);

        Assert.Equal(InvoiceStatus.Issued, invoice.Status);
        Assert.Equal("DEMO-2026-000123", invoice.InvoiceNumber);
    }

    [Fact]
    public void AnUnissuableOrder_IsRecordedWithWhy_AndNoFigures()
    {
        var invoice = Invoice.Unissuable(
            TheOrder,
            InvoicingMode.PayFlexTest,
            InvoiceOrigin.Automatic,
            InvoicingErrors.UnsupportedCurrency("USD"),
            Now
        );

        Assert.Equal(InvoiceStatus.Unissuable, invoice.Status);
        Assert.Equal("Invoicing.Invoice.UnsupportedCurrency", invoice.ErrorCode);
        Assert.True(invoice.IsUnresolved);
        Assert.Empty(invoice.Plan.Lines);
        Assert.Null(invoice.PayFlexInstitutionId);
    }

    [Fact]
    public void AnUnissuableOrder_MayBeTriedAgain_OnceItCanBeInvoiced()
    {
        var invoice = Invoice.Unissuable(
            TheOrder,
            InvoicingMode.Simulation,
            InvoiceOrigin.Automatic,
            InvoicingErrors.NothingToInvoice,
            Now
        );

        invoice.Retry(Attempt(InvoicingMode.Simulation));

        Assert.Equal((InvoiceStatus.Pending, 2), (invoice.Status, invoice.Attempt));
        Assert.Equal(10_000m, invoice.Total);
    }

    [Fact]
    public void InvoicedElsewhere_IsOnlyForAnOrderLeftWithoutOne()
    {
        var refused = Claim();
        refused.MarkFailed("1200", "Alıcı hatalı");

        refused.MarkInvoicedElsewhere();

        Assert.Equal(InvoiceStatus.InvoicedElsewhere, refused.Status);
        Assert.False(refused.IsUnresolved);
        Assert.Throws<InvalidOperationException>(refused.MarkInvoicedElsewhere);
        Assert.Throws<InvalidOperationException>(Claim().MarkInvoicedElsewhere);
    }

    [Fact]
    public void AFisInvoice_IsNeverHeldNorMarkedInvoicedElsewhere()
    {
        // A fiş's screens know neither: held, it would read as settled there while it can still be issued.
        var fis = Invoice.Claim(TheSale, InvoicingMode.PayFlexTest, Attempt(InvoicingMode.PayFlexTest));
        fis.MarkFailed("1200", "Alıcı hatalı");

        Assert.Throws<InvalidOperationException>(fis.Defer);
        Assert.Throws<InvalidOperationException>(fis.MarkInvoicedElsewhere);
        Assert.Equal(InvoiceStatus.Failed, fis.Status);
    }

    [Fact]
    public void AMarkMadeByMistake_IsTakenBack_AsTheRowWas()
    {
        var refused = Claim();
        refused.MarkFailed("1200", "Alıcı hatalı");
        var unissuable = Invoice.Unissuable(
            TheOrder,
            InvoicingMode.Simulation,
            InvoiceOrigin.Automatic,
            InvoicingErrors.UnsupportedCurrency("USD"),
            Now
        );

        refused.MarkInvoicedElsewhere();
        unissuable.MarkInvoicedElsewhere();
        refused.UndoInvoicedElsewhere();
        unissuable.UndoInvoicedElsewhere();

        // Back on the list with what PayFlex said, or why it could not be invoiced — and nothing left to take back.
        Assert.Equal((InvoiceStatus.Failed, "1200", null), (refused.Status, refused.ErrorCode, refused.StatusBeforeElsewhere));
        Assert.Equal(
            (InvoiceStatus.Unissuable, "Invoicing.Invoice.UnsupportedCurrency"),
            (unissuable.Status, unissuable.ErrorCode)
        );
        Assert.True(refused.IsUnresolved && unissuable.IsUnresolved);
        Assert.Throws<InvalidOperationException>(refused.UndoInvoicedElsewhere);
        Assert.Throws<InvalidOperationException>(Claim().UndoInvoicedElsewhere);
    }

    [Fact]
    public void AnUnresolvedOrderInvoice_IsHeld_AndMayStillBeIssued()
    {
        var invoice = Claim();
        invoice.MarkFailed("1200", "Alıcı hatalı");

        invoice.Defer();

        // Held is off the owner's to-do list (not unresolved), yet an attempt may still be made on it.
        Assert.Equal(InvoiceStatus.Deferred, invoice.Status);
        Assert.False(invoice.IsUnresolved);
        Assert.True(invoice.Status.MayBeIssued());

        invoice.Retry(Attempt());

        Assert.Equal((InvoiceStatus.Pending, 2), (invoice.Status, invoice.Attempt));
    }

    [Fact]
    public void OnlyAnUnresolvedInvoice_IsHeld()
    {
        Assert.Throws<InvalidOperationException>(Claim().Defer);

        var held = Claim();
        held.MarkFailed("1200", "Alıcı hatalı");
        held.Defer();
        Assert.Throws<InvalidOperationException>(held.Defer);
    }

    [Fact]
    public void AHeldInvoice_MarkedElsewhere_ComesBackHeld()
    {
        var invoice = Claim();
        invoice.MarkFailed("1200", "Alıcı hatalı");
        invoice.Defer();

        invoice.MarkInvoicedElsewhere();
        Assert.Equal((InvoiceStatus.InvoicedElsewhere, InvoiceStatus.Deferred), (invoice.Status, invoice.StatusBeforeElsewhere));

        invoice.UndoInvoicedElsewhere();
        Assert.Equal((InvoiceStatus.Deferred, (InvoiceStatus?)null), (invoice.Status, invoice.StatusBeforeElsewhere));
    }

    [Fact]
    public void AClosureIsRecordedOnce_AndAChangeWarnsAgain()
    {
        var invoice = Claim();
        invoice.MarkIssued(Now, "KGA1", null);
        var (t1, t2, t3) = (Now.AddHours(1), Now.AddHours(2), Now.AddHours(3));

        invoice.RecordClosure(OrderClosure.PartiallyRefunded, t1);
        Assert.True(invoice.NeedsClosureWarning);
        Assert.Equal((OrderClosure.PartiallyRefunded, t1), (invoice.ChannelClosure, invoice.ChannelClosedAt));

        invoice.MarkClosureNotified(t1);
        invoice.RecordClosure(OrderClosure.PartiallyRefunded, t2);
        Assert.False(invoice.NeedsClosureWarning);
        Assert.Equal(t1, invoice.ChannelClosedAt);

        invoice.MarkClosureHandled(t2);
        Assert.False(invoice.InClosureTab);

        invoice.RecordClosure(OrderClosure.Refunded, t3);
        Assert.Equal(t3, invoice.ChannelClosedAt);
        Assert.Null(invoice.ClosureNotifiedAt);
        Assert.Null(invoice.ClosureHandledAt);
        Assert.True(invoice.NeedsClosureWarning);
        Assert.True(invoice.InClosureTab);
    }

    [Fact]
    public void AClosureHandledBeforeTheOwnerWasTold_IsNotNews()
    {
        var invoice = Claim();
        invoice.MarkIssued(Now, "KGA1", null);
        invoice.RecordClosure(OrderClosure.Cancelled, Now);

        invoice.MarkClosureHandled(Now);

        Assert.False(invoice.NeedsClosureWarning);
    }

    [Fact]
    public void AClosureOnAnInvoiceThatIsNotIssued_WarnsNobody()
    {
        var invoice = Claim();
        invoice.MarkFailed("1200", "Alıcı hatalı");

        invoice.RecordClosure(OrderClosure.Cancelled, Now);

        Assert.False(invoice.NeedsClosureWarning);
        Assert.False(invoice.InClosureTab);
        Assert.Throws<InvalidOperationException>(() => invoice.MarkClosureHandled(Now));
    }

    [Fact]
    public void AnOrderClosedWhole_NeedsNoInvoice_OneClosedInPartOrInvoicedStillDoes()
    {
        Invoice Unissuable(OrderClosure closure)
        {
            var invoice = Invoice.Unissuable(
                TheOrder,
                InvoicingMode.PayFlexTest,
                InvoiceOrigin.Automatic,
                InvoicingErrors.NothingToInvoice,
                Now
            );
            invoice.RecordClosure(closure, Now);
            return invoice;
        }

        Assert.True(Unissuable(OrderClosure.Refunded).NeedsNoInvoice);
        Assert.False(Unissuable(OrderClosure.PartiallyRefunded).NeedsNoInvoice);

        // An invoice that stands is the closure tab's business, not a missing one.
        var issued = Claim();
        issued.MarkIssued(Now, "KGA1", null);
        issued.RecordClosure(OrderClosure.Cancelled, Now);
        Assert.False(issued.NeedsNoInvoice);
    }

    [Theory]
    [InlineData(OrderClosure.Cancelled, true)]
    [InlineData(OrderClosure.Refunded, true)]
    [InlineData(OrderClosure.PartiallyCancelled, false)]
    [InlineData(OrderClosure.PartiallyRefunded, false)]
    public void OnlyAWholeOrderClosure_IsFull(OrderClosure closure, bool full) => Assert.Equal(full, closure.IsFull());

    [Fact]
    public void OnlyTheDemo_IssuesByItself() =>
        Assert.Throws<InvalidOperationException>(() => Claim(InvoicingMode.PayFlexTest).IssueAsDemo(Now, 2026));

    [Fact]
    public void AnOrdersInvoice_NamesItsChannelAndItsOrder()
    {
        var invoice = Claim();

        Assert.Equal(InvoiceSourceKind.ChannelOrder, invoice.SourceKind);
        Assert.Equal(
            (MarketplaceChannel.Ikas, "order-1", "1001"),
            (invoice.Channel, invoice.ExternalOrderId, invoice.SourceNumber)
        );
        Assert.Null(invoice.SaleDocumentId);
    }

    [Fact]
    public void ASaleInvoice_IsClaimedForItsFis_AndNamesNoChannel()
    {
        var invoice = Invoice.Claim(TheSale, InvoicingMode.Simulation, Attempt(InvoicingMode.Simulation));

        Assert.Equal(InvoiceSourceKind.SaleDocument, invoice.SourceKind);
        Assert.Equal((7, 42, "2026-00042"), (invoice.TenantId, invoice.SaleDocumentId, invoice.SourceNumber));
        Assert.Null(invoice.Channel);
        Assert.Null(invoice.ExternalOrderId);
        Assert.Equal(InvoiceStatus.Pending, invoice.Status);
    }

    [Fact]
    public void ASaleInvoice_IsNeverRecordedInAChannel()
    {
        var invoice = Invoice.Claim(TheSale, InvoicingMode.PayFlexLive, Attempt(InvoicingMode.PayFlexLive));
        invoice.MarkIssued(Now, "KGA2026000000001", null);

        Assert.Throws<InvalidOperationException>(() => invoice.MarkRecordedInChannel(Now));
        Assert.Null(invoice.ChannelRecordedAt);
    }

    [Fact]
    public void AnUnissuableSale_IsRecordedForItsFis()
    {
        var invoice = Invoice.Unissuable(
            TheSale,
            InvoicingMode.Simulation,
            InvoiceOrigin.Manual,
            InvoicingErrors.NothingToInvoice,
            Now
        );

        Assert.Equal((InvoiceSourceKind.SaleDocument, 42), (invoice.SourceKind, invoice.SaleDocumentId));
        Assert.Empty(invoice.Plan.Lines);
    }

    [Fact]
    public void ASpecialBaseInvoice_KeepsItsSchemeItsShareAndItsRate()
    {
        var plan = SpecialBasePlan.Create(TaxScheme.SilverSpecialBase, 10_000m, "TRY", 30m, 10m, []).Value;

        var invoice = Invoice.Claim(
            TheSale,
            InvoicingMode.Simulation,
            Attempt(InvoicingMode.Simulation) with
            {
                Plan = plan,
            }
        );

        Assert.Equal(
            (TaxScheme.SilverSpecialBase, 30m, 10m),
            (invoice.Scheme, invoice.LaborSharePercent, invoice.VatPercent)
        );
        Assert.Equal(plan.Lines, invoice.Plan.Lines);
    }

    [Fact]
    public void AStandardInvoice_KeepsItsItemsAndItsRate_AndHasNoShare()
    {
        var plan = StandardPlan
            .Create(
                "TRY",
                20m,
                [
                    new InvoicedItem
                    {
                        Name = "Saat",
                        Quantity = 1m,
                        Total = 12_000m,
                    },
                    new InvoicedItem
                    {
                        Name = "Kordon",
                        Quantity = 1m,
                        Total = 600m,
                    },
                ]
            )
            .Value;

        var invoice = Invoice.Claim(
            TheSale,
            InvoicingMode.Simulation,
            Attempt(InvoicingMode.Simulation) with
            {
                Plan = plan,
            }
        );

        Assert.Equal(
            (TaxScheme.Standard, 20m, 12_600m, 2_100m),
            (invoice.Scheme, invoice.VatPercent, invoice.Total, invoice.VatAmount)
        );
        Assert.Null(invoice.LaborSharePercent);
        Assert.Equal(0m, invoice.SpecialBase);
        // Rebuilt from what the row keeps — the items and the rate — the lines are the ones issued.
        Assert.Equal(plan.Lines, invoice.Plan.Lines);
        Assert.Equal(10_500m, invoice.Plan.TaxExclusive);
    }
}
