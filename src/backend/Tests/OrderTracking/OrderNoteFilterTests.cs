using KuyumSmart.Application.OrderTracking.Orders.GetTrackedOrders;
using KuyumSmart.Domain.OrderTracking;
using KuyumSmart.Tests.TestSupport;

namespace KuyumSmart.Tests.OrderTracking;

/// <summary>
/// The list's "Sipariş notu": one of the tenant's ready-made order notes, found on an order whose note holds it as a
/// line of its own — what the note box's one-tap button adds. The note is free text, so the words are matched, not a
/// link to the list.
/// </summary>
[Collection(SqlServerCollection.Name)]
public class OrderNoteFilterTests(SqlServerFixture fixture)
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
    private const string Preview = "KARGO ÖNCESİ GÖRSEL ATILACAK";

    private static TrackedOrder Order(int number, string? note) =>
        TrackedOrder
            .Enter(
                number,
                Now.AddHours(-number),
                new OrderCustomer("Emel Acemi", "05321112233", "İstanbul", "Avcılar", "Merkez mah."),
                new OrderTerms(null, false, note, null),
                null,
                0m,
                null,
                [new OrderLineDraft(null, null, "Harf Kolye", null, 1, 1000m, new LineAttributes(Personalization: null))],
                1,
                Now
            )
            .Value;

    private async Task<FakeCurrentUser> TenantWithAsync(params string?[] notes)
    {
        var tenant = FakeCurrentUser.ATenant();
        await using var db = fixture.CreateContext(tenant);
        db.TrackedOrders.AddRange(notes.Select((note, i) => Order(i + 1, note)));
        await db.SaveChangesAsync();
        return tenant;
    }

    /// <summary>The numbers of the orders found, in order: "1,3" — "" for none.</summary>
    private async Task<string> NumbersAsync(FakeCurrentUser tenant, string? orderNote)
    {
        await using var read = fixture.CreateContext(tenant);
        var page = await new GetTrackedOrdersQueryHandler(read, new FixedTimeProvider(Now)).Handle(
            new GetTrackedOrdersQuery { OrderNote = orderNote },
            CancellationToken.None
        );
        Assert.True(page.IsSuccess);
        return string.Join(',', page.Value.Items.Select(o => o.Number).Order());
    }

    [RequiresDockerFact]
    public async Task ANoteIsFound_WhereverItsLineStands_AndHoweverTheLinesAreBroken()
    {
        var tenant = await TenantWithAsync(
            Preview,
            $"{Preview}\nTASARIM GÖRSELİ İLETİLECEK",
            $"BARKOD GÜNCELLENDİ\n{Preview}\nTASARIM GÖRSELİ İLETİLECEK",
            $"TASARIM GÖRSELİ İLETİLECEK\r\n{Preview}",
            $"BARKOD GÜNCELLENDİ\r\n{Preview}\r\nTASARIM GÖRSELİ İLETİLECEK",
            "TASARIM GÖRSELİ İLETİLECEK"
        );

        Assert.Equal("1,2,3,4,5", await NumbersAsync(tenant, Preview));
    }

    [RequiresDockerFact]
    public async Task ANote_IsAWholeLine_NeverTheWordsInsideAnother()
    {
        var tenant = await TenantWithAsync(
            "GÖRSEL ATILACAK",
            "KARGO ÖNCESİ GÖRSEL ATILACAK, ARA",
            "ACİL KARGO ÖNCESİ GÖRSEL ATILACAK",
            "Müşteriye söyle: KARGO ÖNCESİ GÖRSEL ATILACAK",
            null,
            Preview
        );

        Assert.Equal("6", await NumbersAsync(tenant, Preview));
    }

    [RequiresDockerFact]
    public async Task ANote_IsFoundByItsWords_WhateverTheListHoldsToday()
    {
        // The order holds the words it was given; the list's own text is not looked at.
        var tenant = await TenantWithAsync("100% GÖRSEL [ONAYLI]", "100X GÖRSEL ONAYLI", "100_ GÖRSEL ONAYLI");

        Assert.Equal("1", await NumbersAsync(tenant, "100% GÖRSEL [ONAYLI]"));
        Assert.Equal("", await NumbersAsync(tenant, "100_ GÖRSEL"));
    }

    [RequiresDockerFact]
    public async Task ABlankNote_AsksNothing_AndAnotherTenantsNoteIsNeverFound()
    {
        var tenant = await TenantWithAsync(Preview, null, "BARKOD GÜNCELLENDİ");
        await TenantWithAsync(Preview, Preview);

        Assert.Equal("1,2,3", await NumbersAsync(tenant, null));
        Assert.Equal("1,2,3", await NumbersAsync(tenant, "   "));
        Assert.Equal("1", await NumbersAsync(tenant, Preview));
    }
}
