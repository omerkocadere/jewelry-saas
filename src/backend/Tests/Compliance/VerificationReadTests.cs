using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyVerifications;
using KuyumSmart.Application.Compliance.Identification.GetVerification;
using KuyumSmart.Application.Compliance.Identification.GetVerificationFile;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// Reading an identification back (md. 46: kept, and shown when asked): the records of a card, one record as it was
/// checked, and the signed form or signature it kept.
/// </summary>
/// <remarks>Each test has shops of its own and removes what it made — see <see cref="IdentificationGateTests"/>.</remarks>
[Collection(SqlServerCollection.Name)]
public class VerificationReadTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    private readonly List<int> _shops = [];
    private readonly List<int> _fisler = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await FisSeed.RemoveAsync(fixture, _fisler);
        await using var db = fixture.CreateContext();
        foreach (var shop in _shops)
        {
            await db.IdentityVerifications.IgnoreQueryFilters().Where(v => v.TenantId == shop).ExecuteDeleteAsync();
            await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == shop).ExecuteDeleteAsync();
        }
    }

    private async Task<(int Shop, int Card)> ShopWithACardAsync()
    {
        var shop = await ShopSeed.ShopAsync(fixture);
        _shops.Add(shop);

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var card = new Counterparty
        {
            TenantId = shop,
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            Role = CounterpartyRole.Customer,
            NationalId = "12345678950",
            Address = "Kapalıçarşı 1",
            City = "İstanbul",
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();
        return (shop, card.Id);
    }

    /// <summary>An identification of the card as it stands now, taken <paramref name="ago"/> before <see cref="Now"/>.</summary>
    private async Task<int> VerificationAsync(
        int shop,
        int card,
        IdentificationMethod method,
        TimeSpan ago,
        byte[]? evidence = null,
        string contentType = "image/jpeg",
        (byte[] Content, string ContentType)? documentFront = null,
        (byte[] Content, string ContentType)? documentBack = null
    )
    {
        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var counterparty = await db.Counterparties.SingleAsync(c => c.Id == card);

        var verification = IdentityVerification.Record(
            shop,
            card,
            IdentitySnapshot.Of(counterparty, method),
            method,
            evidence ?? Jpeg,
            contentType,
            PrivacyNotice.Version,
            1,
            "Ayşe Satıcı",
            Now - ago,
            documentFront,
            documentBack
        );
        db.IdentityVerifications.Add(verification);
        await db.SaveChangesAsync();
        return verification.Id;
    }

    private async Task<Counterparty> ReadCardAsync(int shop, int card)
    {
        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(shop));
        return await db.Counterparties.AsNoTracking().SingleAsync(c => c.Id == card);
    }

    /// <summary>Names the fiş that used the verification, as the gate does when it is spent.</summary>
    private async Task<string> UsedByAFisAsync(int shop, int verification)
    {
        var documentNo = $"S-{Guid.NewGuid():N}"[..12];
        var fis = await FisSeed.BareAsync(fixture, shop, documentNo, Now);
        _fisler.Add(fis);

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        await db
            .IdentityVerifications.Where(v => v.Id == verification)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.SaleDocumentId, fis));
        return documentNo;
    }

    [RequiresDockerFact]
    public async Task TheCardsRecords_AreListedNewestFirst_WithTheirFis()
    {
        var (shop, card) = await ShopWithACardAsync();
        var older = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.PrefilledFormSigned,
            TimeSpan.FromHours(2)
        );
        var newer = await VerificationAsync(shop, card, IdentificationMethod.HandwrittenForm, TimeSpan.FromHours(1));
        var documentNo = await UsedByAFisAsync(shop, older);

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var listed = await new GetCounterpartyVerificationsQueryHandler(db, user).Handle(
            new GetCounterpartyVerificationsQuery(card),
            CancellationToken.None
        );

        Assert.True(listed.IsSuccess, listed.IsFailure ? listed.Error.Code : null);
        Assert.Equal([newer, older], listed.Value.Select(v => v.Id));

        var unused = listed.Value[0];
        Assert.Equal(IdentificationMethod.HandwrittenForm, unused.Method);
        Assert.Equal("Ayşe Satıcı", unused.VerifiedByFullName);
        Assert.Equal(Now.AddHours(-1), unused.VerifiedAt);
        Assert.Null(unused.SaleDocumentId);
        Assert.Null(unused.SaleDocumentNo);
        Assert.Null(unused.CurrentAccountEntryId);

        var used = listed.Value[1];
        Assert.Equal(IdentificationMethod.PrefilledFormSigned, used.Method);
        Assert.Equal(documentNo, used.SaleDocumentNo);
        Assert.NotNull(used.SaleDocumentId);
    }

    [RequiresDockerFact]
    public async Task ARecord_ShowsTheIdentityAsChecked_NotAsTheCardIsToday()
    {
        var (shop, card) = await ShopWithACardAsync();
        var id = await VerificationAsync(shop, card, IdentificationMethod.PrefilledFormSigned, TimeSpan.FromMinutes(5));

        // The customer moves after the identification; the record is what was checked that day.
        await using (var change = fixture.CreateContext(FakeCurrentUser.OnTenant(shop)))
        {
            await change
                .Counterparties.Where(c => c.Id == card)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Address, "Başka Sokak 9"));
        }

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var read = await new GetVerificationQueryHandler(db, user).Handle(
            new GetVerificationQuery(id),
            CancellationToken.None
        );

        Assert.True(read.IsSuccess, read.IsFailure ? read.Error.Code : null);
        var record = read.Value;
        Assert.Equal("Kapalıçarşı 1", record.Identity.Address);
        Assert.Equal("Ahmet Örnek", record.Identity.FullName);
        Assert.Equal("12345678950", record.Identity.NationalId);
        Assert.Equal(card, record.Identity.CounterpartyId);
        Assert.Equal(IdentificationMethod.PrefilledFormSigned, record.Method);
        Assert.Equal("Ayşe Satıcı", record.VerifiedByFullName);
        Assert.Equal(Now.AddMinutes(-5), record.VerifiedAt);
        Assert.Equal(record.VerifiedAt, record.Identity.LastVerifiedAt);
        Assert.Equal(PrivacyNotice.Version, record.DisclosureVersion);
        Assert.Equal("image/jpeg", record.EvidenceContentType);
        // No document photo was taken: the screen reads that from the nulls and draws no section.
        Assert.Null(record.DocumentFrontContentType);
        Assert.Null(record.DocumentBackContentType);
    }

    [RequiresDockerFact]
    public async Task AHandwrittenFormsRecord_ShowsOnlyWhatWasTyped()
    {
        var (shop, card) = await ShopWithACardAsync();
        var id = await VerificationAsync(shop, card, IdentificationMethod.HandwrittenForm, TimeSpan.FromMinutes(5));

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var read = await new GetVerificationQueryHandler(db, user).Handle(
            new GetVerificationQuery(id),
            CancellationToken.None
        );

        var identity = read.Value.Identity;
        Assert.Equal("Ahmet Örnek", identity.FullName);
        Assert.Equal("12345678950", identity.NationalId);
        // The card holds an address, but nobody looked at it that day: the record does not claim it was checked.
        Assert.Null(identity.Address);
        Assert.Null(identity.City);
    }

    [RequiresDockerFact]
    public async Task TheDocumentImages_ComeBack_OnlyWhenTaken()
    {
        var (shop, card) = await ShopWithACardAsync();
        byte[] front = [0xFF, 0xD8, 0xFF, 0xE0, 7, 7];
        byte[] back = [0x25, 0x50, 0x44, 0x46, 8, 8];
        var withImages = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.PrefilledFormSigned,
            TimeSpan.FromMinutes(2),
            documentFront: (front, "image/jpeg"),
            documentBack: (back, "application/pdf")
        );
        var without = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.HandwrittenForm,
            TimeSpan.FromMinutes(1)
        );

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);

        var detail = await new GetVerificationQueryHandler(db, user).Handle(
            new GetVerificationQuery(withImages),
            CancellationToken.None
        );
        Assert.Equal("image/jpeg", detail.Value.DocumentFrontContentType);
        Assert.Equal("application/pdf", detail.Value.DocumentBackContentType);

        var handler = new GetVerificationFileQueryHandler(db, user);
        var first = await handler.Handle(
            new GetVerificationFileQuery(withImages, VerificationFile.DocumentFront),
            CancellationToken.None
        );
        Assert.Equal(front, first.Value.Content);
        Assert.Equal("image/jpeg", first.Value.ContentType);
        Assert.Equal($"kimlik-{withImages}-on-yuz.jpg", first.Value.FileName);

        var second = await handler.Handle(
            new GetVerificationFileQuery(withImages, VerificationFile.DocumentBack),
            CancellationToken.None
        );
        Assert.Equal(back, second.Value.Content);
        Assert.Equal("application/pdf", second.Value.ContentType);
        Assert.Equal($"kimlik-{withImages}-arka-yuz.pdf", second.Value.FileName);

        // The record that took none: no front, no back — not found, as a record that is not there.
        var noDetail = await new GetVerificationQueryHandler(db, user).Handle(
            new GetVerificationQuery(without),
            CancellationToken.None
        );
        Assert.Null(noDetail.Value.DocumentFrontContentType);
        Assert.Null(noDetail.Value.DocumentBackContentType);

        foreach (var missing in new[] { VerificationFile.DocumentFront, VerificationFile.DocumentBack })
        {
            var none = await handler.Handle(new GetVerificationFileQuery(without, missing), CancellationToken.None);
            Assert.Equal("Identification.Verification.NotFound", none.Error.Code);
        }

        // A file that is not one of the three.
        var unknown = await handler.Handle(
            new GetVerificationFileQuery(withImages, (VerificationFile)9),
            CancellationToken.None
        );
        Assert.Equal("Identification.Verification.NotFound", unknown.Error.Code);
    }

    [RequiresDockerFact]
    public async Task TheEvidence_ComesBackWithItsTypeAndAName()
    {
        var (shop, card) = await ShopWithACardAsync();
        byte[] pdf = [0x25, 0x50, 0x44, 0x46, 9, 9];
        var jpeg = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.PrefilledFormSigned,
            TimeSpan.FromMinutes(3)
        );
        var png = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.SignedOnScreen,
            TimeSpan.FromMinutes(2),
            [0x89, 0x50, 0x4E, 0x47, 4, 5, 6],
            "image/png"
        );
        var form = await VerificationAsync(
            shop,
            card,
            IdentificationMethod.HandwrittenForm,
            TimeSpan.FromMinutes(1),
            pdf,
            "application/pdf"
        );

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var handler = new GetVerificationFileQueryHandler(db, user);

        var first = await handler.Handle(
            new GetVerificationFileQuery(jpeg, VerificationFile.Evidence),
            CancellationToken.None
        );
        Assert.Equal(Jpeg, first.Value.Content);
        Assert.Equal("image/jpeg", first.Value.ContentType);
        Assert.Equal($"kimlik-{jpeg}-form.jpg", first.Value.FileName);

        var second = await handler.Handle(
            new GetVerificationFileQuery(png, VerificationFile.Evidence),
            CancellationToken.None
        );
        Assert.Equal("image/png", second.Value.ContentType);
        Assert.Equal($"kimlik-{png}-form.png", second.Value.FileName);

        var third = await handler.Handle(
            new GetVerificationFileQuery(form, VerificationFile.Evidence),
            CancellationToken.None
        );
        Assert.Equal(pdf, third.Value.Content);
        Assert.Equal("application/pdf", third.Value.ContentType);
        Assert.Equal($"kimlik-{form}-form.pdf", third.Value.FileName);
    }

    [RequiresDockerFact]
    public async Task EveryRecordOfACard_IsListed_HoweverManyThereAre()
    {
        var (shop, card) = await ShopWithACardAsync();
        var counterparty = await ReadCardAsync(shop, card);

        // A regular customer over some years: more than any page size would be.
        await using (var seed = fixture.CreateContext(FakeCurrentUser.OnTenant(shop)))
        {
            for (var i = 0; i < 105; i++)
            {
                seed.IdentityVerifications.Add(
                    IdentityVerification.Record(
                        shop,
                        card,
                        IdentitySnapshot.Of(counterparty, IdentificationMethod.HandwrittenForm),
                        IdentificationMethod.HandwrittenForm,
                        Jpeg,
                        "image/jpeg",
                        PrivacyNotice.Version,
                        1,
                        "Ayşe Satıcı",
                        Now.AddMinutes(-i)
                    )
                );
            }
            await seed.SaveChangesAsync();
        }

        var user = FakeCurrentUser.OnTenant(shop);
        await using var db = fixture.CreateContext(user);
        var listed = await new GetCounterpartyVerificationsQueryHandler(db, user).Handle(
            new GetCounterpartyVerificationsQuery(card),
            CancellationToken.None
        );

        // The oldest is still there: a record an auditor asks for is never cut off the end of a list.
        Assert.Equal(105, listed.Value.Count);
        Assert.Equal(Now.AddMinutes(-104), listed.Value[^1].VerifiedAt);
    }

    [RequiresDockerFact]
    public async Task AnImpersonatedSession_ReadsNothing_AsTheOwnersAccountInSomeoneElsesHands()
    {
        var (shop, card) = await ShopWithACardAsync();
        var id = await VerificationAsync(shop, card, IdentificationMethod.PrefilledFormSigned, TimeSpan.FromMinutes(1));

        var impersonated = new FakeCurrentUser { TenantId = shop, ImpersonatorId = 99 };
        await using var db = fixture.CreateContext(impersonated);

        var listed = await new GetCounterpartyVerificationsQueryHandler(db, impersonated).Handle(
            new GetCounterpartyVerificationsQuery(card),
            CancellationToken.None
        );
        var detail = await new GetVerificationQueryHandler(db, impersonated).Handle(
            new GetVerificationQuery(id),
            CancellationToken.None
        );
        var file = await new GetVerificationFileQueryHandler(db, impersonated).Handle(
            new GetVerificationFileQuery(id, VerificationFile.Evidence),
            CancellationToken.None
        );

        Assert.Equal(ComplianceErrors.NotWhileImpersonating, listed.Error);
        Assert.Equal(ComplianceErrors.NotWhileImpersonating, detail.Error);
        Assert.Equal(ComplianceErrors.NotWhileImpersonating, file.Error);
    }

    [RequiresDockerFact]
    public async Task AnotherShopsRecord_IsNotFound()
    {
        var (shopA, cardA) = await ShopWithACardAsync();
        var (shopB, _) = await ShopWithACardAsync();
        var recordOfA = await VerificationAsync(
            shopA,
            cardA,
            IdentificationMethod.PrefilledFormSigned,
            TimeSpan.FromMinutes(1)
        );

        // The id is the next integer, and the card's is as guessable: shop B asks for both.
        var user = FakeCurrentUser.OnTenant(shopB);
        await using var db = fixture.CreateContext(user);

        var detail = await new GetVerificationQueryHandler(db, user).Handle(
            new GetVerificationQuery(recordOfA),
            CancellationToken.None
        );
        Assert.Equal("Identification.Verification.NotFound", detail.Error.Code);

        var evidence = await new GetVerificationFileQueryHandler(db, user).Handle(
            new GetVerificationFileQuery(recordOfA, VerificationFile.Evidence),
            CancellationToken.None
        );
        Assert.Equal("Identification.Verification.NotFound", evidence.Error.Code);

        var listed = await new GetCounterpartyVerificationsQueryHandler(db, user).Handle(
            new GetCounterpartyVerificationsQuery(cardA),
            CancellationToken.None
        );
        Assert.Empty(listed.Value);
    }
}
