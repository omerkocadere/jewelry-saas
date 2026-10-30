using KuyumSmart.Application.Invoicing.Common;
using KuyumSmart.Application.Invoicing.GetInvoices;
using KuyumSmart.Domain.Invoicing;
using KuyumSmart.Domain.Marketplace;
using KuyumSmart.Domain.Tenants;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using static KuyumSmart.Tests.Invoicing.InvoicingTestData;

namespace KuyumSmart.Tests.Invoicing;

/// <summary>
/// The owner's invoice list: one row for each sale, the tenant's current mode's — read against a real server, because
/// the answer rests on a not-exists over the same table that the compiler does not check.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class GetInvoicesQueryTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private const int Tenant = 1;

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext();
        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();

        // No settings row, so the tenant invoices in the demo — the mode a tenant that never opened the settings is in.
        await db.InvoicingSettings.IgnoreQueryFilters().Where(s => s.TenantId == Tenant).ExecuteDeleteAsync();

        if (!await db.Tenants.AnyAsync())
        {
            db.Tenants.Add(new Tenant { Name = "Goldman" });
            await db.SaveChangesAsync();
        }
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        await db.Invoices.IgnoreQueryFilters().ExecuteDeleteAsync();
    }

    private static InvoiceSource Order(string id) => InvoiceSource.Order(Tenant, MarketplaceChannel.Ikas, id, id);

    private static Invoice Claim(
        string order,
        decimal total,
        InvoicingMode mode = InvoicingMode.Simulation,
        DateTimeOffset? at = null,
        InvoiceKind kind = InvoiceKind.EArchive
    ) =>
        Invoice.Claim(
            Order(order),
            mode,
            new InvoiceAttempt(
                kind,
                BuyerIsCompany: kind == InvoiceKind.EInvoice,
                InvoiceOrigin.Manual,
                SpecialBasePlan.Create(TaxScheme.GoldSpecialBase, total, "TRY", 20m, 20m, []).Value,
                Seller,
                new ShippingCarrier(),
                PayFlexInstitutionId: null,
                at ?? Now
            )
        );

    private async Task SeedAsync(Invoice invoice, bool issue = true)
    {
        await using var db = fixture.CreateContext();
        db.Invoices.Add(invoice);
        await db.SaveChangesAsync();

        if (!issue)
            return;

        if (invoice.Mode == InvoicingMode.Simulation)
            invoice.IssueAsDemo(Now, Now.Year);
        else
            invoice.MarkIssued(Now, "GIB2026000000001", viewUrl: null);

        await db.SaveChangesAsync();
    }

    private async Task<List<InvoiceListItemDto>> ReadAsync(GetInvoicesQuery? query = null)
    {
        await using var db = fixture.CreateContext();
        var handler = new GetInvoicesQueryHandler(db, new FakeCurrentUser());

        var page = (await handler.Handle(query ?? new GetInvoicesQuery(), CancellationToken.None)).Value;
        return [.. page.Items];
    }

    [RequiresDockerFact]
    public async Task TheNewestAttemptComesFirst()
    {
        await SeedAsync(Claim("o-old", 1_000m, at: Now.AddDays(-3)));
        await SeedAsync(Claim("o-new", 2_000m, at: Now));

        var rows = await ReadAsync();

        Assert.Equal(["o-new", "o-old"], rows.Select(r => r.SourceNumber));
    }

    [RequiresDockerFact]
    public async Task ASaleInvoicedInTheDemoAndThenForReal_IsOneRow_TheRealOne()
    {
        await SeedAsync(Claim("o-both", 10_000m));
        await SeedAsync(Claim("o-both", 10_250m, InvoicingMode.PayFlexLive));

        var rows = await ReadAsync();

        var row = Assert.Single(rows);
        Assert.Equal(InvoicingMode.PayFlexLive, row.Mode);
        Assert.Equal(10_250m, row.Total);
    }

    [RequiresDockerFact]
    public async Task AnotherModesInvoice_IsNotListedOnceTheTenantHasLeftThatMode()
    {
        await SeedAsync(Claim("o-test", 10_000m, InvoicingMode.PayFlexTest));

        Assert.Empty(await ReadAsync());
    }

    [RequiresDockerFact]
    public async Task TheStatusAndTheSourceNarrowTheList()
    {
        await SeedAsync(Claim("o-issued", 1_000m));
        await SeedAsync(Claim("o-pending", 2_000m), issue: false);

        var pending = await ReadAsync(new GetInvoicesQuery { Status = InvoiceStatus.Pending });
        var fisler = await ReadAsync(new GetInvoicesQuery { Source = InvoiceSourceKind.SaleDocument });
        var orders = await ReadAsync(new GetInvoicesQuery { Source = InvoiceSourceKind.ChannelOrder });

        Assert.Equal(["o-pending"], pending.Select(r => r.SourceNumber));
        Assert.Empty(fisler);
        Assert.Equal(2, orders.Count);
    }

    /// <summary>
    /// "Issued" is the one way to ask for an invoice that exists: PayFlex numbered a sent one too, whether or not GİB has
    /// it yet, so the owner is not made to tell the two apart.
    /// </summary>
    [RequiresDockerFact]
    public async Task IssuedReadsSentAndIssued()
    {
        var sent = Claim("o-sent", 1_000m, at: Now.AddDays(-2));
        sent.MarkSent("GIB2026000000002", referenceNumber: 2, viewUrl: null);
        await SeedAsync(sent, issue: false);
        await SeedAsync(Claim("o-issued", 2_000m, at: Now.AddDays(-1)));
        await SeedAsync(Claim("o-pending", 3_000m), issue: false);

        var issued = await ReadAsync(new GetInvoicesQuery { Status = InvoiceStatus.Issued });
        var pending = await ReadAsync(new GetInvoicesQuery { Status = InvoiceStatus.Pending });

        Assert.Equal(["o-issued", "o-sent"], issued.Select(r => r.SourceNumber));
        Assert.Equal(["o-pending"], pending.Select(r => r.SourceNumber));
    }

    /// <summary>"Sent" is not asked for: Issued already reads it, so the contract has one way to ask.</summary>
    [Fact]
    public void Sent_IsNotAStatusToAskFor_ButIssuedAndTheOthersAre()
    {
        var validator = new GetInvoicesQueryValidator(new FakeLocalizer());

        Assert.False(validator.Validate(new GetInvoicesQuery { Status = InvoiceStatus.Sent }).IsValid);
        foreach (var status in Enum.GetValues<InvoiceStatus>().Where(s => s != InvoiceStatus.Sent))
            Assert.True(validator.Validate(new GetInvoicesQuery { Status = status }).IsValid, status.ToString());
    }

    [RequiresDockerFact]
    public async Task TheKindNarrowsTheList_AndLeftOutReadsBoth()
    {
        await SeedAsync(Claim("o-archive", 1_000m));
        await SeedAsync(Claim("o-einvoice", 2_000m, kind: InvoiceKind.EInvoice));

        var archives = await ReadAsync(new GetInvoicesQuery { Kind = InvoiceKind.EArchive });
        var eInvoices = await ReadAsync(new GetInvoicesQuery { Kind = InvoiceKind.EInvoice });
        var both = await ReadAsync();

        Assert.Equal(["o-archive"], archives.Select(r => r.SourceNumber));
        Assert.Equal(["o-einvoice"], eInvoices.Select(r => r.SourceNumber));
        Assert.Equal(2, both.Count);
    }

    /// <summary>
    /// An unissuable row stores e-Arşiv only because the column takes a value — held for now, it still does — and one
    /// invoiced elsewhere keeps the kind of an attempt that never became the invoice: none is an invoice of that kind, so
    /// no filter brings it back. One held after a refusal was figured, and keeps its kind.
    /// </summary>
    [RequiresDockerFact]
    public async Task ASaleNeverSentFromHere_IsInNeitherKind_ButStaysListed()
    {
        await SeedAsync(Claim("o-archive", 1_000m));
        await SeedAsync(
            Invoice.Unissuable(
                Order("o-unissuable"),
                InvoicingMode.Simulation,
                InvoiceOrigin.Automatic,
                InvoicingErrors.NothingToInvoice,
                Now
            ),
            issue: false
        );

        var heldUnissuable = Invoice.Unissuable(
            Order("o-held-unissuable"),
            InvoicingMode.Simulation,
            InvoiceOrigin.Automatic,
            InvoicingErrors.UnsupportedCurrency("USD"),
            Now
        );
        heldUnissuable.Defer();
        await SeedAsync(heldUnissuable, issue: false);

        var heldRefused = Claim("o-held-refused", 3_000m);
        heldRefused.MarkFailed(code: null, reason: null);
        heldRefused.Defer();
        await SeedAsync(heldRefused, issue: false);

        var elsewhere = Claim("o-elsewhere", 2_000m, kind: InvoiceKind.EInvoice);
        elsewhere.MarkFailed(code: null, reason: null);
        elsewhere.MarkInvoicedElsewhere();
        await SeedAsync(elsewhere, issue: false);

        var archives = await ReadAsync(new GetInvoicesQuery { Kind = InvoiceKind.EArchive });
        var eInvoices = await ReadAsync(new GetInvoicesQuery { Kind = InvoiceKind.EInvoice });
        var all = await ReadAsync();

        Assert.Equal(["o-archive", "o-held-refused"], archives.Select(r => r.SourceNumber).Order());
        Assert.Empty(eInvoices);
        Assert.Equal(5, all.Count);
    }

    /// <summary>
    /// The search box finds an invoice by the end of its number — the digits a jeweler reads off the paper, or the whole
    /// number pasted, in any case. Its start is the tenant's prefix and the year, shared by every invoice, so it finds none.
    /// </summary>
    [RequiresDockerFact]
    public async Task TheSearchFindsAnInvoiceByTheEndOfItsNumber()
    {
        foreach (var (order, number) in new[] { ("o-9", "SUO2026000000009"), ("o-19", "SUO2026000000019") })
        {
            var invoice = Claim(order, 1_000m, InvoicingMode.PayFlexLive);
            await SeedAsync(invoice, issue: false);

            await using var db = fixture.CreateContext();
            db.Attach(invoice);
            invoice.MarkIssued(Now, number, viewUrl: null);
            await db.SaveChangesAsync();
        }
        await SeedAsync(Claim("o-pending", 2_000m, InvoicingMode.PayFlexLive), issue: false);

        async Task<string[]> Search(string term) =>
            [.. (await ReadAsync(new GetInvoicesQuery { SearchTerm = term })).Select(r => r.SourceNumber).Order()];

        Assert.Equal(["o-9"], await Search("0009"));
        Assert.Equal(["o-19", "o-9"], await Search("9"));
        Assert.Equal(["o-19"], await Search(" suo2026000000019 "));
        Assert.Empty(await Search("SUO2026"));
        Assert.Equal(3, (await ReadAsync()).Count);
    }

    /// <summary>
    /// A day is the tenant's, in Istanbul (UTC+3): the automatic run claims online orders' invoices around the clock,
    /// and one claimed at half past midnight belongs to the day the list prints it under, not to the UTC day before.
    /// </summary>
    [RequiresDockerFact]
    public async Task ADayIsTheTenantsDay_TheLastOneNamedIncluded()
    {
        // 00:30 on the 29th, 23:30 on the 29th and 00:30 on the 30th, tenant time — all three on the 28th or 29th in
        // UTC.
        var justAfterMidnight = new DateTimeOffset(2026, 9, 28, 21, 30, 0, TimeSpan.Zero);
        var lateEvening = new DateTimeOffset(2026, 9, 29, 20, 30, 0, TimeSpan.Zero);
        await SeedAsync(Claim("o-29th-early", 1_000m, at: justAfterMidnight));
        await SeedAsync(Claim("o-29th-late", 2_000m, at: lateEvening));
        await SeedAsync(Claim("o-30th", 3_000m, at: lateEvening.AddHours(1)));

        var the29th = await ReadAsync(
            new GetInvoicesQuery { From = new DateOnly(2026, 9, 29), To = new DateOnly(2026, 9, 29) }
        );
        var the30th = await ReadAsync(
            new GetInvoicesQuery { From = new DateOnly(2026, 9, 30), To = new DateOnly(2026, 9, 30) }
        );

        Assert.Equal(["o-29th-late", "o-29th-early"], the29th.Select(r => r.SourceNumber));
        Assert.Equal(["o-30th"], the30th.Select(r => r.SourceNumber));
    }
}
