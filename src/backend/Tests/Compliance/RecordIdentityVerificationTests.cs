using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;
using KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AppRoles = KuyumSmart.Domain.Common.Roles;

namespace KuyumSmart.Tests.Compliance;

/// <summary>
/// Recording an identification against a real server: what lands on the card, what is kept as the evidence, and what a
/// seller may and may not reach.
/// </summary>
/// <remarks>Each test has a tenant of its own and removes what it made — see <see cref="IdentificationGateTests"/>.</remarks>
[Collection(SqlServerCollection.Name)]
public class RecordIdentityVerificationTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 4, 5, 6];

    private readonly List<int> _tenants = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext();
        foreach (var tenant in _tenants)
        {
            await db.IdentityVerifications.IgnoreQueryFilters().Where(v => v.TenantId == tenant).ExecuteDeleteAsync();
            await db.Counterparties.IgnoreQueryFilters().Where(c => c.TenantId == tenant).ExecuteDeleteAsync();
        }
    }

    private async Task<(int Tenant, int Card)> TenantWithACardAsync(
        CounterpartyRole role = CounterpartyRole.Customer,
        CounterpartyType type = CounterpartyType.Individual,
        string? address = null
    )
    {
        var tenant = await TenantSeed.TenantAsync(fixture);
        _tenants.Add(tenant);

        await using var db = fixture.CreateContext(FakeCurrentUser.OnTenant(tenant));
        var card = new Counterparty
        {
            TenantId = tenant,
            FullName = "Ahmet Örnek",
            Type = type,
            Role = role,
            PhoneNumber = "+905551112233",
            Address = address,
        };
        db.Counterparties.Add(card);
        await db.SaveChangesAsync();
        return (tenant, card.Id);
    }

    private static IdentityDetailsDto Person(bool complete = true) =>
        complete
            ? new IdentityDetailsDto(
                new DateOnly(1980, 1, 1),
                false,
                null,
                null,
                IdentityDocumentType.NationalIdCard,
                "A12B34567",
                "Esnaf"
            )
            : new IdentityDetailsDto(null, false, null, null, IdentityDocumentType.NationalIdCard, "A12B34567", null);

    private static readonly RepresentativeDto NoRepresentative = new(
        null,
        null,
        null,
        new IdentityDetailsDto(null, false, null, null, null, null, null)
    );

    private static RecordIdentityVerificationCommand Command(
        int card,
        IdentificationMethod method = IdentificationMethod.PrefilledFormSigned,
        IdentityDetailsDto? details = null,
        string nationalId = "12345678950",
        byte[]? evidence = null,
        string contentType = "image/jpeg",
        CounterpartyType type = CounterpartyType.Individual
    ) =>
        new(
            card,
            type,
            "Ahmet Örnek",
            nationalId,
            null,
            null,
            "Kapalıçarşı 1",
            "İstanbul",
            "+905551112233",
            null,
            null,
            details ?? Person(),
            NoRepresentative,
            true,
            method,
            Convert.ToBase64String(evidence ?? Jpeg),
            contentType,
            PrivacyNotice.Version
        );

    private static RecordIdentityVerificationCommandHandler Handler(
        ApplicationDbContext db,
        FakeCurrentUser user,
        FakeScreening? screening = null
    ) =>
        new(
            db,
            user,
            new FixedTimeProvider(Now),
            new FakeLocalizer(),
            screening ?? FakeScreening.Passing(),
            NullLogger<RecordIdentityVerificationCommandHandler>.Instance
        );

    [RequiresDockerFact]
    public async Task ACompletePerson_IsRecorded_TheCardUpdated_AndTheSnapshotTaken()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        var screening = FakeScreening.Passing();
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user, screening).Handle(Command(card), CancellationToken.None);

        Assert.True(
            recorded.IsSuccess,
            recorded.IsFailure
                ? recorded.Error.Code + string.Join(',', recorded.Error.ValidationErrors?.Keys ?? [])
                : null
        );

        await using var read = fixture.CreateContext(user);
        var saved = await read.Counterparties.SingleAsync(c => c.Id == card);
        Assert.Equal(new DateOnly(1980, 1, 1), saved.Identity.BirthDate);
        Assert.Equal("Türkiye", saved.Identity.Nationality);
        Assert.Equal("Esnaf", saved.Identity.Occupation);
        Assert.Equal("12345678950", saved.NationalId);

        var verification = await read.IdentityVerifications.SingleAsync(v => v.Id == recorded.Value);
        Assert.Contains("12345678950", verification.Snapshot);
        Assert.Equal(Jpeg, verification.Evidence);
        Assert.Equal("image/jpeg", verification.EvidenceContentType);
        Assert.Equal(user.UserId, verification.VerifiedByUserId);
        Assert.Equal(PrivacyNotice.Version, verification.DisclosureVersion);
        Assert.Equal(Now, verification.VerifiedAt);
        Assert.Equal([(card, ScreeningTrigger.CardSaved)], screening.Calls);
    }

    [RequiresDockerFact]
    public async Task TheDocumentsFrontAndBack_AreKept_WhenGiven()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user)
            .Handle(
                Command(card) with
                {
                    DocumentFront = Convert.ToBase64String(Jpeg),
                    DocumentFrontContentType = "image/jpeg",
                    // A data-URL prefix is dropped, as it is for the evidence.
                    DocumentBack = "data:image/png;base64," + Convert.ToBase64String(Png),
                    DocumentBackContentType = "image/png",
                },
                CancellationToken.None
            );

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        await using var read = fixture.CreateContext(user);
        var verification = await read.IdentityVerifications.SingleAsync(v => v.Id == recorded.Value);
        Assert.Equal(Jpeg, verification.DocumentFront);
        Assert.Equal("image/jpeg", verification.DocumentFrontContentType);
        Assert.Equal(Png, verification.DocumentBack);
        Assert.Equal("image/png", verification.DocumentBackContentType);
        // The signed form is still the evidence; the document's images are beside it, not instead of it.
        Assert.Equal(Jpeg, verification.Evidence);
    }

    [RequiresDockerFact]
    public async Task WithoutTheDocumentImages_TheRecordIsStillTaken()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user).Handle(Command(card), CancellationToken.None);

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        await using var read = fixture.CreateContext(user);
        var verification = await read.IdentityVerifications.SingleAsync(v => v.Id == recorded.Value);
        Assert.Null(verification.DocumentFront);
        Assert.Null(verification.DocumentFrontContentType);
        Assert.Null(verification.DocumentBack);
        Assert.Null(verification.DocumentBackContentType);
    }

    [RequiresDockerFact]
    public async Task AHandwrittenForm_NeedsOnlyTheNameAndTheTcknTyped_AndLeavesTheRestOfTheCardAlone()
    {
        var (tenant, card) = await TenantWithACardAsync(address: "Eski Adres");
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user)
            .Handle(
                Command(
                    card,
                    IdentificationMethod.HandwrittenForm,
                    new IdentityDetailsDto(null, false, null, null, null, null, null)
                ) with
                {
                    Address = null,
                    City = null,
                    PhoneNumber = null,
                },
                CancellationToken.None
            );

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        await using var read = fixture.CreateContext(user);
        var saved = await read.Counterparties.SingleAsync(c => c.Id == card);
        Assert.Equal("12345678950", saved.NationalId);
        Assert.Null(saved.Identity.BirthDate);
        // The form in the photo carries the rest: what the card already held is not overwritten with the empty boxes.
        Assert.Equal("Eski Adres", saved.Address);
        Assert.Equal("+905551112233", saved.PhoneNumber);
    }

    [RequiresDockerFact]
    public async Task AHandwrittenForm_SnapshotsOnlyWhatWasTyped_NotTheRestOfTheCard()
    {
        // The snapshot is "the card as it was checked": on a blank form that is the name and the number — the address the card
        // happens to hold was not looked at, and must not be written down as if it had been.
        var (tenant, card) = await TenantWithACardAsync(address: "Eski Adres");
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user)
            .Handle(
                Command(
                    card,
                    IdentificationMethod.HandwrittenForm,
                    new IdentityDetailsDto(null, false, null, null, null, null, null)
                ) with
                {
                    Address = null,
                    City = null,
                    PhoneNumber = null,
                },
                CancellationToken.None
            );
        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);

        await using var read = fixture.CreateContext(user);
        var snapshot = (await read.IdentityVerifications.SingleAsync(v => v.Id == recorded.Value)).Snapshot;
        using var json = System.Text.Json.JsonDocument.Parse(snapshot);
        Assert.Equal("12345678950", json.RootElement.GetProperty("nationalId").GetString());
        Assert.Equal("Ahmet Örnek", json.RootElement.GetProperty("fullName").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, json.RootElement.GetProperty("address").ValueKind);
        Assert.DoesNotContain("Eski Adres", snapshot);
        Assert.DoesNotContain("905551112233", snapshot);
    }

    [RequiresDockerFact]
    public async Task AHandwrittenForm_OfAForeigner_NeedsNoTckn_AndRemembersThatTheyAreForeign()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user)
            .Handle(
                Command(
                    card,
                    IdentificationMethod.HandwrittenForm,
                    new IdentityDetailsDto(null, true, null, null, null, null, null),
                    nationalId: ""
                ),
                CancellationToken.None
            );

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);
        await using var read = fixture.CreateContext(user);
        var saved = await read.Counterparties.SingleAsync(c => c.Id == card);
        Assert.True(saved.Identity.IsForeignNational);
        Assert.Null(saved.NationalId);
    }

    [RequiresDockerFact]
    public async Task AnIncompletePerson_IsRefused_FieldByField_AndNothingIsWritten()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var refused = await Handler(db, user)
            .Handle(Command(card, details: Person(complete: false)), CancellationToken.None);

        Assert.Equal("Validation", refused.Error.Code);
        Assert.Equal(["Details.BirthDate", "Details.Occupation"], refused.Error.ValidationErrors!.Keys.Order());
        Assert.Equal(["Identification.Field.Missing"], refused.Error.ValidationErrors["Details.BirthDate"]);

        await using var read = fixture.CreateContext(user);
        Assert.Empty(await read.IdentityVerifications.Where(v => v.CounterpartyId == card).ToListAsync());
        var saved = await read.Counterparties.SingleAsync(c => c.Id == card);
        Assert.Null(saved.NationalId);
        Assert.Null(saved.Identity.BirthDate);
    }

    [RequiresDockerFact]
    public async Task AWrongTurkishNumber_IsRefused()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var refused = await Handler(db, user).Handle(Command(card, nationalId: "12345678901"), CancellationToken.None);

        Assert.Equal(["Identification.Field.NotATurkishIdNumber"], refused.Error.ValidationErrors!["NationalId"]);
    }

    [RequiresDockerFact]
    public async Task ADrawnSignature_IsKept()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var recorded = await Handler(db, user)
            .Handle(
                Command(card, IdentificationMethod.SignedOnScreen, evidence: Png, contentType: "image/png"),
                CancellationToken.None
            );

        Assert.True(recorded.IsSuccess, recorded.IsFailure ? recorded.Error.Code : null);
        await using var read = fixture.CreateContext(user);
        var verification = await read.IdentityVerifications.SingleAsync(v => v.Id == recorded.Value);
        Assert.Equal(Png, verification.Evidence);
        Assert.Equal("image/png", verification.EvidenceContentType);
        Assert.Equal(IdentificationMethod.SignedOnScreen, verification.Method);
    }

    [RequiresDockerFact]
    public async Task ATypeThatDisagreesWithTheCard_IsRefused()
    {
        var (tenant, card) = await TenantWithACardAsync(type: CounterpartyType.Individual);
        var user = FakeCurrentUser.OnTenant(tenant);
        await using var db = fixture.CreateContext(user);

        var refused = await Handler(db, user)
            .Handle(Command(card, type: CounterpartyType.Corporate), CancellationToken.None);

        Assert.Equal("Identification.TypeMismatch", refused.Error.Code);
    }

    [RequiresDockerFact]
    public async Task ASellerCannotIdentifyASupplierCard()
    {
        var (tenant, card) = await TenantWithACardAsync(role: CounterpartyRole.Wholesaler);
        var seller = new FakeCurrentUser { Role = AppRoles.StoreStaff, TenantId = tenant };
        await using var db = fixture.CreateContext(seller);

        var refused = await Handler(db, seller).Handle(Command(card), CancellationToken.None);

        Assert.Equal(CounterpartyErrors.NotFound(card).Code, refused.Error.Code);
    }

    [RequiresDockerFact]
    public async Task TheIdentityQuery_ReturnsTheCardsFields_AndTheLastVerification()
    {
        var (tenant, card) = await TenantWithACardAsync();
        var user = FakeCurrentUser.OnTenant(tenant);
        await using (var write = fixture.CreateContext(user))
            Assert.True((await Handler(write, user).Handle(Command(card), CancellationToken.None)).IsSuccess);

        await using var db = fixture.CreateContext(user);
        var read = await new GetCounterpartyIdentityQueryHandler(db, user).Handle(
            new GetCounterpartyIdentityQuery(card),
            CancellationToken.None
        );

        Assert.True(read.IsSuccess, read.IsFailure ? read.Error.Code : null);
        Assert.Equal(
            (card, "Ahmet Örnek", "12345678950"),
            (read.Value.CounterpartyId, read.Value.FullName, read.Value.NationalId)
        );
        Assert.Equal("Esnaf", read.Value.Details.Occupation);
    }
}
