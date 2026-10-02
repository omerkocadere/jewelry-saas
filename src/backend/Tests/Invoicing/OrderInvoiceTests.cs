using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>An order's invoice: claimed before anything is sent, settled by what PayFlex answers, never sent twice blind.</summary>
public class OrderInvoiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);

    private static SpecialBasePlan Plan(decimal total = 10_000m) =>
        SpecialBasePlan.Create(total, "TRY", 20m, [new InvoicedItem { Name = "Bileklik", Quantity = 1m }]).Value;

    private static readonly SellerIdentity Seller = new() { Title = "Kuyumcu", TaxNumber = "1234567890" };

    private static readonly ShippingCarrier Carrier = new() { Title = "Kargo A.Ş.", TaxNumber = "9860008925" };

    private static readonly ChannelOrder TheOrder = new(7, MarketplaceChannel.Ikas, "order-1", "1001");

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

    private static OrderInvoice Claim(InvoicingMode mode = InvoicingMode.PayFlexTest) =>
        OrderInvoice.Claim(TheOrder, mode, Attempt(mode));

    [Fact]
    public void AClaim_IsTheFirstAttempt_PendingAndCarryingWhatWillBeInvoiced()
    {
        var invoice = Claim();

        Assert.Equal(7, invoice.TenantId);
        Assert.Equal(OrderInvoiceStatus.Pending, invoice.Status);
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
    public void Sent_ThenIssued_KeepsWhatPayFlexToldUs()
    {
        var invoice = Claim();

        invoice.MarkSent("KGA2026000000001", 42, "https://view/1");
        invoice.MarkIssued(Now, invoiceNumber: null, viewUrl: null);

        Assert.Equal(OrderInvoiceStatus.Issued, invoice.Status);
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

        invoice.Retry(Attempt(buyerIsCompany: true, origin: InvoiceOrigin.Automatic, total: 5_000m, at: Now.AddHours(1)));

        Assert.Equal(OrderInvoiceStatus.Pending, invoice.Status);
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
        Assert.Equal((OrderInvoiceStatus.Failed, OrderInvoice.NeverArrivedCode, (string?)null), (pending.Status, pending.ErrorCode, pending.ErrorMessage));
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

        Assert.Equal(OrderInvoiceStatus.Failed, invoice.Status);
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
        Assert.Equal(kept, OrderInvoice.Masked(reason));

    [Fact]
    public void AReasonPayFlexGives_IsCutToItsColumn() =>
        Assert.Equal(OrderInvoice.ErrorMessageMaxLength, OrderInvoice.Masked(new string('x', 900)).Length);

    [Fact]
    public void TheDemo_NumbersItsInvoiceFromItsRow_InAShapeGibNeverIssues()
    {
        var invoice = Claim(InvoicingMode.Simulation);
        typeof(OrderInvoice).GetProperty(nameof(OrderInvoice.Id))!.SetValue(invoice, 123);

        invoice.IssueAsDemo(Now, 2026);

        Assert.Equal(OrderInvoiceStatus.Issued, invoice.Status);
        Assert.Equal("DEMO-2026-000123", invoice.InvoiceNumber);
    }

    [Fact]
    public void AnUnissuableOrder_IsRecordedWithWhy_AndNoFigures()
    {
        var invoice = OrderInvoice.Unissuable(
            TheOrder,
            InvoicingMode.PayFlexTest,
            InvoiceOrigin.Automatic,
            InvoicingErrors.UnsupportedCurrency("USD"),
            Now
        );

        Assert.Equal(OrderInvoiceStatus.Unissuable, invoice.Status);
        Assert.Equal("Invoicing.Order.UnsupportedCurrency", invoice.ErrorCode);
        Assert.True(invoice.IsUnresolved);
        Assert.Empty(invoice.Plan.Lines);
        Assert.Null(invoice.PayFlexInstitutionId);
    }

    [Fact]
    public void AnUnissuableOrder_MayBeTriedAgain_OnceItCanBeInvoiced()
    {
        var invoice = OrderInvoice.Unissuable(TheOrder, InvoicingMode.Simulation, InvoiceOrigin.Automatic, InvoicingErrors.NothingToInvoice, Now);

        invoice.Retry(Attempt(InvoicingMode.Simulation));

        Assert.Equal((OrderInvoiceStatus.Pending, 2), (invoice.Status, invoice.Attempt));
        Assert.Equal(10_000m, invoice.Total);
    }

    [Fact]
    public void InvoicedElsewhere_IsOnlyForAnOrderLeftWithoutOne_AndIsFinal()
    {
        var refused = Claim();
        refused.MarkFailed("1200", "Alıcı hatalı");

        refused.MarkInvoicedElsewhere();

        Assert.Equal(OrderInvoiceStatus.InvoicedElsewhere, refused.Status);
        Assert.False(refused.IsUnresolved);
        Assert.Throws<InvalidOperationException>(refused.MarkInvoicedElsewhere);
        Assert.Throws<InvalidOperationException>(Claim().MarkInvoicedElsewhere);
    }

    [Fact]
    public void OnlyTheDemo_IssuesByItself() =>
        Assert.Throws<InvalidOperationException>(() => Claim(InvoicingMode.PayFlexTest).IssueAsDemo(Now, 2026));
}
