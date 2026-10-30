# MASAK 2/4 — Kimlik tespiti: uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** TL karşılığı 370.000 TL ve üstü olan satış fişi ve cari tahsilat/ödeme, müşterinin kimlik bilgileri
tamamlanıp imzası alınmadan bitmesin. Eşiğin altındaki işlemler, aynı müşterinin önceki aynı tür işlemleriyle
toplamı eşiği geçiyorsa satıcıya "bunlar bağlantılı mı?" diye sorulsun. Cevap "evet" ise kimlik alınır, "hayır" ise
cevap kaydedilip işlem geçer.

**Architecture:**
- **Kart:** Kimlik bilgileri müşteri kartında durur. Kişi için `IdentityDetails` eklenir, şirket için ticaret sicil
  bilgileri ve `Representative`.
- **Tespit:** Her tespit bir `IdentityVerification` satırıdır. İçinde şunlar vardır:
  - o anki bilgilerin anlık kopyası,
  - yöntem (ekran, dolu form, boş form),
  - kanıt: ekran imzasının görüntüsü ya da imzalı formun fotoğrafı,
  - aydınlatma metninin sürümü.

  8 yıl saklanır (md. 46).
- **İşlemin TL karşılığı:** Fiş ve cari hareket kendi TL karşılığını ve tarafını (verdik/aldık) kayda yazar.
  Fişte bu, kur kilidiyle aynı kurdan hesaplanır.
- **Kapı:** `IdentificationGate` eşiği ayardan okur ve karar verir. Kart müşteri değilse (toptancı, atölye) kapı hiç
  sormaz. Gerekirse
  409 döner, yanında bir `identification` uzantısı taşır (eşik, tutar, bağlantılı işlemler).
- **İstemci akışı:** İstemci 409'u görünce kimlik penceresini açar. Pencere `RecordIdentityVerification` ile
  tespiti yazar, istemci aynı komutu `IdentityVerificationId` (ve gerekirse `LinkedAnswer`) ile yeniden gönderir.
  Bu, kasadaki "zarara satış" onayıyla aynı desendir.

**Tech Stack:** .NET 10 / C# 14 (Minimal API, MediatR, EF Core 10 complex types, FluentValidation, xUnit v2,
Testcontainers) · Angular 22 zoneless (signals, rxResource, Signal Forms, PrimeNG 22, Tailwind v4, Transloco, Vitest) · Orval.

**Spec:** `docs/compliance/MASAK-KVKK.md`. İlgili bölümler:
- "Kimlik tespiti — ne zaman / hangi bilgiler"
- "Uygulama tasarımı → 1. Müşteri kimlik alanları, 2. Eşik motoru, 8. Aydınlatma"
- "Açık sorular → Kararlaştırılanlar (12.10.2026)"

Çelişki görürsen belge kazanır; durup sor.

**Seri:** 1 (liste, bitti, `f7ff9edf`) → **2 (bu)** → 3 ŞİB notu → 4 saklama, güvenlik, denetim. KNSK ertelendi.

## Kapsam kararları (sahip, 12.10.2026) — bunların dışına çıkma

- **Kimlik yalnız iki kapıda:** satış fişi (satış, hurda alımı, takas) ve cari **tahsilat/ödeme**. Toptancıdan mal alışı
  (`StockPurchase`) bu fazda **yok**.
- **Başkası adına işlem** (ikinci kişinin kimliği, vekâletname — md. 14/2, 17) **yok**.
- **KNSK yok.**
- **Kimlik kartının görüntüsü alınmaz** (md. 6/2: görüntü *ya da* bilgilerin kaydı). Saklanan tek görüntü, müşterinin
  imzaladığı formun fotoğrafıdır (aşağıda 2. ve 3. yol).
- **NFC ve MRZ okuma yok.**
  - PWA kimlik çipini okuyamaz: Web NFC yalnız Android Chrome'da var ve yalnız NDEF etiketleri okur, ISO-DEP/APDU
    yoktur; iOS'ta hiç yok.
  - Bilgiler elle girilir.
  - Kamerayla MRZ okuma ileride bir kolaylık olabilir; ehliyette MRZ yoktur.
- **Kabul edilen belgeler** (md. 6/2):
  - T.C. vatandaşı: nüfus cüzdanı/kimlik kartı, **sürücü belgesi**, pasaport.
  - Yabancı: pasaport, ikamet belgesi.
- **İmza zorunludur** (md. 6/1 "imza örneği"; SMS ile imzasız istisna yalnız finansal kuruluşlar için, md. 16). Satıcı
  her işlemde **üç yoldan birini** seçer. Bir işlemde yalnız biri kullanılır:
  1. **Ekranda imza.**
     - Satıcı bilgileri kimlik belgesinden sisteme yazar.
     - Müşteri ekranda parmağıyla imzalar.
     - Çizilen imzanın "imza örneği" sayılması avukata sorulacak bir noktadır.
  2. **Dolu form.**
     - Satıcı bilgileri sisteme yazar.
     - Sistem bu bilgilerle dolu A4 formu basar, müşteri ıslak imza atar.
     - Formun fotoğrafı çekilip eklenir.
  3. **Boş form.**
     - Müşteri basılı boş formu elle doldurup imzalar, fotoğrafı eklenir.
     - Sisteme yalnız ad ve TC yazılır (şirkette unvan ve VKN). TC, liste kontrolü için gerekir; sistem el yazısını
       okuyamaz.
     - Formun belgeyle tutup tutmadığını satıcı kontrol eder ve kutuyu işaretler: "Kimliğin aslını gördüm, form doğru
       ve eksiksiz".
- **Kimlik yalnız müşteri kartında istenir** (`CounterpartyRole.Customer`). Toptancı ve atölye kartına yapılan fiş ya da
  cari tahsilat/ödeme kimlik istemez.
- **Tutar ve taraf:**
  - Fişte işlem tutarı iki taraftan büyüğüdür: verdiğimiz ile aldığımız.
  - Cari harekette tutar, hareketin kendisidir.
  - Döviz ve gram TL'ye o anki kurla çevrilir.
- **Eşik tek bir ayardır: 370.000 TL** (`IdentificationOptions.ThresholdTry`).
  - Sistem yayında değil, eski fiş yoktur; tarihli eşik tablosu tutulmaz.
  - Cumhurbaşkanı Kararı değişirse ayar değişir.
  - Fiş, kesildiği andaki eşiği kendi satırına yazar (`IdentificationThresholdTry`); denetimde "o gün eşik neydi"
    sorusu böyle cevaplanır.
- **Bağlantılı işlem kuralı:**
  - Sabit gün dayatılmaz. Geriye bakış bir uygulama ayarıdır, varsayılan 30 gün.
  - Satıcı "hayır" derse cevap kaydedilir, işlem geçer.
  - Daha önce kimlik tespitine bağlanmış işlemler toplama girmez.
- **Kartsız işlem eşiği geçemez.**
- **Her eşik üstü işlemde yeniden tespit yapılır.** Kayıtlı bilgiler gösterilir, satıcı "aslını gördüm" der, imza
  yeniden alınır.
- **Aydınlatma:**
  - İlk sürümde tek standart metin vardır, mağazanın unvanı ve adresi içine yazılır. Mağaza bu metni düzenleyemez.
  - Gösterilen metnin sürümü tespite yazılır.
  - Açık rıza kutusu yoktur (KVKK Kurul 2026/347).

## Global Constraints

- Dal `develop`. Yeni dal, worktree, stash yok. **Commit ve push yalnız kullanıcı açıkça "commit et" dediyse.**
  - Commit izni yoksa "Commit" adımı atlanır.
  - İzin varsa yalnız adı yazılı yollar `git add` edilir. `git add -A` ve `git add .` yasak.
  - Mesaj İngilizce, sonu `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
  - `docs/superpowers/` git'ten çıkarıldı (`f6803a2b`). Plan dosyaları commit'e girmez.
- Başlarken `git status` oku. Başka oturumların dosyalarına dokunma.
- 5122'deki backend `src/backend/*/bin`'i kilitler.
  - Derleme ve test `--artifacts-path src/backend/Tests/bin/<boş klasör>` (`<alt>`) ile yapılır.
  - Kullanımdaki klasörlere dokunma. `ls src/backend/Tests/bin` ile boş bir ad seç.
- Docker açık olmalı. Beklenen 0 skipped; yalnız canlı PayFlex isteyen 7 `PayFlexTestEnvironmentTests` hariç.
- `src/angular/src/app/core/api/` elle düzenlenmez. Görev 8 yeniden üretir. Tarif:
  - Hafızadaki `build-while-backend-runs` ve `shared-dev-servers-5122-4201` notlarına uy.
  - Çalışma ağacından derlenmiş ikinci örnek, atılabilir Docker SQL kabı, 5123 portu.
  - `ASPNETCORE_ENVIRONMENT=Development` zorunlu. Logda `Hosting environment: Development` görülmeden istek atma.
  - Kazıma orval config'i kullan.
- **Kimlik verisi loglanmaz:**
  - TC, VKN, belge no, doğum tarihi, adres, ad ve imza hiçbir `ILogger` çağrısına girmez.
  - Hata mesajlarına ve `Error.Extensions`'a da girmez. Uzantıda yalnız tutar, tarih, fiş numarası ve kimlik (id) olur.
  - Doğrulayıcı mesajlarında `{PropertyValue}` yok.
- **İmza ve kimlik verisi S3'e, CDN'e, loglara, AI sağlayıcılarına gitmez.** Yalnız veritabanında durur
  (`IdentityVerification.Evidence`). Veritabanı yurt içinde.
- Ürün metninde "mağaza", asla "dükkân". Metinler üç dilde, düz anahtar:
  - backend `AppTranslations.{tr,en,de}.json`
  - frontend `public/assets/i18n/{tr-TR,en-US,de-DE}.json`, alfabetik
- **Aydınlatma metni:**
  - Yalnız Türkçedir (yasal metin, müşteri Türkiye'de). Backend'de bir sabittir; i18n'e konmaz.
  - Kapanış raporunda kullanıcıya "metin avukata okutulmalı" denir.
- Mobil önce: kimlik penceresi ve bağlantılı işlem sorusu 375×667'de, tek elle doldurulabilir olmalı. Birincil düğme
  ekranın altında sabit durur.
- Geriye uyumluluk yazılmaz. Yeni sütunların eski satırlar için varsayılanı migration'da verilir, kodda düşülmez.
- **Doğrulama çıtası:**
  - `dotnet build src/backend/Api --artifacts-path <alt>` hatasız.
  - `dotnet test src/backend/Tests --artifacts-path <alt>` yeşil.
  - `cd src/angular; npm run lint` yeni uyarı yok.
  - `npx ng test --watch=false` yeşil.
  - `npx ng build --output-path <scratch>/ngbuild` başarılı.

## Görev sırası

B1 → B2 → B3 → B4 → B5 → B6 → F4'ün backend adımı → B7 → 8 → F1 → F2 → F3 → F4'ün ön yüz adımı → 13. Sıra
bağlayıcıdır. F4 bir DTO değiştirdiği için backend adımı istemci üretiminden (8) önce gelir.

## Review Focus

- **Kimlik penceresi doldurulduktan sonra sunucu zarara satış onayı istiyor.**
  - Beklenen: satıcı "evet" der, fiş aynı `IdentityVerificationId` ile yeniden gider ve geçer. İkinci kez kimlik
    sorulmaz. Tespit, reddedilen denemede tüketilmez (işlem geri alındı).
  - → B6'da `ARefusedAttempt_DoesNotUseUpTheVerification`, F2'de "keeps the verification across the below-cost question".
- **Satıcı pencereyi doldurup müşteriyi değiştiriyor.**
  - Beklenen: eski tespit yeni müşteri için kullanılamaz. Sunucu `Identification.VerificationUnusable` döner, istemci
    pencereyi yeni müşteri için açar.
  - → B4'te `AVerificationForAnotherCard_IsUnusable`, F2'de "drops the verification when the customer changes".
- **Dolar fiş, kur yok.**
  - Beklenen: eşik hesaplanamıyor, `Identification.RateUnavailable` (503) döner. Fiş yazılmaz, sessizce TL
    sayılmaz.
  - → B3'te `ADollarFis_WithoutAConversionRate_IsRefused`.
- **Tespit 30 dakikadan eski** (satıcı pencereyi doldurdu, müşteri gitti, yarım saat sonra döndü).
  - Beklenen: kullanılamaz, yeniden alınır.
  - → B4'te `AnOldVerification_IsUnusable`.
- **Gram altınla cari tahsilat.**
  - Beklenen: gram, has altın kuruyla TL'ye çevrilir. 400 gr tahsilat eşiği geçer.
  - → B3'te `AGoldCollection_IsValuedAtTheGramRate`.

---

### Task B1: Alan modeli, yapılandırma, migration

**Files:**
- Create: `src/backend/Domain/Counterparties/IdentityDocumentType.cs`
- Create: `src/backend/Domain/Counterparties/IdentityDetails.cs`
- Create: `src/backend/Domain/Counterparties/RepresentativeIdentity.cs`
- Modify: `src/backend/Domain/Counterparties/Counterparty.cs`
- Create: `src/backend/Domain/Compliance/IdentityVerification.cs`
- Create: `src/backend/Domain/Compliance/IdentificationMethod.cs`
- Create: `src/backend/Domain/Compliance/LinkedAnswer.cs`
- Create: `src/backend/Domain/Compliance/TransactionSide.cs`
- Create: `src/backend/Domain/Compliance/IdentificationStamp.cs`
- Modify: `src/backend/Domain/Sales/SaleDocument.cs` (beş alan + `Complete(...)` parametresi)
- Modify: `src/backend/Domain/CurrentAccounts/CurrentAccountEntry.cs` (üç alan + bir metot)
- Modify: `src/backend/Infrastructure/Data/Configurations/CounterpartyConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/IdentityVerificationConfiguration.cs`
- Modify: `src/backend/Infrastructure/Data/Configurations/SaleDocumentConfiguration.cs`
- Modify: `src/backend/Infrastructure/Data/Configurations/CurrentAccountEntryConfiguration.cs`
- Modify: `IApplicationDbContext.cs`, `ApplicationDbContext.cs` (`IdentityVerifications`)
- Test: `src/backend/Tests/Compliance/IdentityVerificationTests.cs`
- Migration: `AddIdentityVerification`

**Interfaces:**
- Produces:
  - `IdentityDocumentType { NationalIdCard = 1, DriversLicence = 2, Passport = 3, ResidencePermit = 4 }`
  - `sealed record IdentityDetails` (`BirthDate`, `IsForeignNational`, `Nationality`, `BirthPlace`, `DocumentType`,
    `DocumentNumber`, `Occupation`)
  - `sealed record RepresentativeIdentity` (`FullName`, `NationalId`, `Address`, `Details`)
  - `Counterparty`'ye: `Identity`, `Representative`, `TradeRegistryNumber`, `ActivitySubject`
  - `IdentityVerification : BaseAuditableEntity<int>, ITenantEntity`:
    - `static Record(...)`
    - `MarkUsedBySale(int)`, `MarkUsedByEntry(int)`
    - `IsUsable(int counterpartyId, DateTimeOffset now, TimeSpan validFor)`
  - Enum'lar:
    - `IdentificationMethod { SignedOnScreen = 1, PrefilledFormSigned = 2, HandwrittenForm = 3 }`
    - `LinkedAnswer { Linked = 1, NotLinked = 2 }`
    - `TransactionSide { Gave = 1, Received = 2 }`
  - `readonly record struct IdentificationStamp(decimal AmountTry, TransactionSide Side, decimal ThresholdTry, LinkedAnswer? LinkedAnswer, int? VerificationId)`
  - `SaleDocument` alanları: `IdentificationAmountTry`, `IdentificationSide`, `IdentificationThresholdTry`,
    `LinkedAnswer`, `IdentityVerificationId`
  - `SaleDocument.Complete(..., IdentificationStamp identification, string? notes = null, Guid? rateLockId = null)`.
    Yeni parametre `context`'ten sonra, `notes`'tan önce gelir.
  - `CurrentAccountEntry` alanları: `IdentificationAmountTry` (decimal?), `LinkedAnswer`, `IdentityVerificationId`,
    ve `StampIdentification(IdentificationStamp)` metodu

- [ ] **Step 1: Write the failing test**

`src/backend/Tests/Compliance/IdentityVerificationTests.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class IdentityVerificationTests
{
    private static readonly DateTimeOffset At = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    private static readonly byte[] Photo = [0xFF, 0xD8, 0xFF, 0xE0];

    private static IdentityVerification Verification() =>
        IdentityVerification.Record(1, 7, "{\"fullName\":\"x\"}", IdentificationMethod.HandwrittenForm, Photo, "image/jpeg", "2026-10-12", 11, "Ayşe Satıcı", At);

    [Fact]
    public void AFreshVerification_IsUsable_ForItsOwnCardOnly()
    {
        var verification = Verification();

        Assert.True(verification.IsUsable(7, At.AddMinutes(29), ValidFor));
        Assert.False(verification.IsUsable(8, At.AddMinutes(1), ValidFor));
    }

    [Fact]
    public void AnOldVerification_IsNotUsable() =>
        Assert.False(Verification().IsUsable(7, At.AddMinutes(31), ValidFor));

    [Fact]
    public void AUsedVerification_IsNotUsableAgain()
    {
        var verification = Verification();
        verification.MarkUsedBySale(42);

        Assert.False(verification.IsUsable(7, At.AddMinutes(1), ValidFor));
        Assert.Equal(42, verification.SaleDocumentId);
    }

    [Fact]
    public void TheEvidence_IsKeptWithItsType()
    {
        byte[] png = [0x89, 0x50, 0x4E, 0x47];

        var verification = IdentityVerification.Record(1, 7, "{}", IdentificationMethod.SignedOnScreen, png, "image/png", "2026-10-12", 11, "Ayşe", At);

        Assert.Equal(png, verification.Evidence);
        Assert.Equal("image/png", verification.EvidenceContentType);
        Assert.Equal(IdentificationMethod.SignedOnScreen, verification.Method);
    }
}
```

- [ ] **Step 2: Run to verify failure**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.IdentityVerificationTests"`
Expected: build FAIL.

- [ ] **Step 3: Domain types**

`IdentityDocumentType.cs`:

```csharp
namespace KuyumSmart.Domain.Counterparties;

/// <summary>The document an identity was checked against (Tedbirler Yön. md. 6/2). Stored as int; only appended.</summary>
/// <remarks>A Turkish citizen: nüfus cüzdanı / kimlik kartı, sürücü belgesi or passport. A foreigner: passport or ikamet belgesi.</remarks>
public enum IdentityDocumentType
{
    NationalIdCard = 1,
    DriversLicence = 2,
    Passport = 3,
    ResidencePermit = 4,
}
```

`IdentityDetails.cs` (komşu `SellerIdentity` gibi `sealed record`):

```csharp
namespace KuyumSmart.Domain.Counterparties;

/// <summary>What Tedbirler Yön. md. 6/1 asks of a person beyond the card's name, number, address and phone.</summary>
/// <remarks>Empty until the person's first identification: a sale under the threshold asks for none of it.</remarks>
public sealed record IdentityDetails
{
    public DateOnly? BirthDate { get; init; }

    /// <summary>Not a Turkish citizen: no TCKN is required, a birth place is.</summary>
    public bool IsForeignNational { get; init; }

    /// <summary>As the document says it, for a foreigner. A Turkish citizen's is "Türkiye", written on save.</summary>
    public string? Nationality { get; init; }

    public string? BirthPlace { get; init; }

    public IdentityDocumentType? DocumentType { get; init; }

    public string? DocumentNumber { get; init; }

    /// <summary>İş ve meslek — required by md. 6/1.</summary>
    public string? Occupation { get; init; }
}
```

`RepresentativeIdentity.cs`:

```csharp
namespace KuyumSmart.Domain.Counterparties;

/// <summary>The person who acts for a company card: md. 7/1 asks the md. 6 information of them.</summary>
public sealed record RepresentativeIdentity
{
    public string? FullName { get; init; }

    public string? NationalId { get; init; }

    public string? Address { get; init; }

    public IdentityDetails Details { get; init; } = new();
}
```

`Counterparty.cs`'e, `// ── KVKK` bölümünden önce:

```csharp
    // ── Identification (MASAK) ────────────────────────────────────────────────

    /// <summary>A person's identification beyond the card's own fields. See <see cref="IdentityDetails"/>.</summary>
    public IdentityDetails Identity { get; set; } = new();

    /// <summary>A company's ticaret sicil numarası (md. 7/1).</summary>
    public string? TradeRegistryNumber { get; set; }

    /// <summary>A company's faaliyet konusu (md. 7/1).</summary>
    public string? ActivitySubject { get; set; }

    /// <summary>Who acts for a company card. Empty on a person's card.</summary>
    public RepresentativeIdentity Representative { get; set; } = new();
```

`IdentificationMethod.cs`, `LinkedAnswer.cs`, `TransactionSide.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>How the identity was recorded and the signature (md. 6/1 "imza örneği") taken. Stored as int; only appended.</summary>
public enum IdentificationMethod
{
    /// <summary>The seller typed the fields from the document; the customer signed on the screen. Evidence: the drawn signature.</summary>
    SignedOnScreen = 1,

    /// <summary>The seller typed the fields; the customer wet-signed the form printed with them. Evidence: a photo of that form.</summary>
    PrefilledFormSigned = 2,

    /// <summary>The customer filled in and signed a blank form by hand; only the name and the TCKN/VKN were typed.
    /// Evidence: a photo of that form — md. 6/2 accepts an image of the information in place of recording it.</summary>
    HandwrittenForm = 3,
}
```

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>The seller's answer to "are these transactions linked?" (MASAK SSS 44). Stored as int; only appended.</summary>
public enum LinkedAnswer
{
    Linked = 1,
    NotLinked = 2,
}
```

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>Which way a transaction moved value, from the tenant's side — what "the same kind" means for linking.</summary>
public enum TransactionSide
{
    /// <summary>The tenant handed over more than it took: a sale, a payment out.</summary>
    Gave = 1,

    /// <summary>The tenant took more than it handed over: scrap bought, a collection.</summary>
    Received = 2,
}
```

`IdentificationStamp.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>What a transaction records about its identification: its value in lira, its side, the threshold it was
/// judged against, the seller's answer about linked transactions, and the verification it used.</summary>
public readonly record struct IdentificationStamp(
    decimal AmountTry,
    TransactionSide Side,
    decimal ThresholdTry,
    LinkedAnswer? LinkedAnswer,
    int? VerificationId
);
```

`IdentityVerification.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>One identification (kimlik tespiti): the card's identity as it was checked, the signature, the notice shown.</summary>
/// <remarks>
/// <para><b>Kept eight years from the last transaction</b> (md. 46). The card may change later; the snapshot is what
/// was checked that day.</para>
/// <para><b>Taken before the transaction, used by one.</b> md. 5/2: identification is completed before the transaction.
/// So the counter records it first and the fiş or the account entry then names it. Usable once, for its own card, and
/// only for a short while — a verification taken for a customer who walked off is not lying around for the next one.</para>
/// </remarks>
public class IdentityVerification : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    /// <summary>The card's identity fields as checked, JSON. Encrypted in phase 4.</summary>
    public string Snapshot { get; set; } = string.Empty;

    public IdentificationMethod Method { get; set; }

    /// <summary>The drawn signature, or the photo of the signed form. Kept in the database (in Turkey) — never object storage.</summary>
    public byte[] Evidence { get; set; } = [];

    /// <summary><c>image/png</c>, <c>image/jpeg</c> or <c>application/pdf</c>.</summary>
    public string EvidenceContentType { get; set; } = string.Empty;

    /// <summary>The privacy notice's version shown to the customer (KVKK md. 10).</summary>
    public string DisclosureVersion { get; set; } = string.Empty;

    public DateTimeOffset VerifiedAt { get; set; }

    public int VerifiedByUserId { get; set; }

    public string VerifiedByFullName { get; set; } = string.Empty;

    public int? SaleDocumentId { get; private set; }

    public int? CurrentAccountEntryId { get; private set; }

    public bool IsUsed => SaleDocumentId is not null || CurrentAccountEntryId is not null;

    public static IdentityVerification Record(
        int tenantId,
        int counterpartyId,
        string snapshot,
        IdentificationMethod method,
        byte[] evidence,
        string evidenceContentType,
        string disclosureVersion,
        int userId,
        string userFullName,
        DateTimeOffset at
    ) =>
        new()
        {
            TenantId = tenantId,
            CounterpartyId = counterpartyId,
            Snapshot = snapshot,
            Method = method,
            Evidence = evidence,
            EvidenceContentType = evidenceContentType,
            DisclosureVersion = disclosureVersion,
            VerifiedAt = at,
            VerifiedByUserId = userId,
            VerifiedByFullName = userFullName,
        };

    public bool IsUsable(int counterpartyId, DateTimeOffset now, TimeSpan validFor) =>
        !IsUsed && CounterpartyId == counterpartyId && now - VerifiedAt <= validFor;

    public void MarkUsedBySale(int saleDocumentId) => SaleDocumentId = saleDocumentId;

    public void MarkUsedByEntry(int currentAccountEntryId) => CurrentAccountEntryId = currentAccountEntryId;
}
```

`SaleDocument.cs`:
- Diğer alanların biçimiyle (`{ get; private set; }` ya da dosya ne kullanıyorsa) beş alan ekle:

```csharp
    /// <summary>The fiş's value in lira for identification: the larger of what the tenant gave and took, at the fiş's rates.</summary>
    public decimal IdentificationAmountTry { get; private set; }

    public TransactionSide IdentificationSide { get; private set; }

    /// <summary>The identification threshold in force on the fiş's day.</summary>
    public decimal IdentificationThresholdTry { get; private set; }

    /// <summary>The seller's answer when earlier fişler of the customer reached the threshold together with this one.</summary>
    public LinkedAnswer? LinkedAnswer { get; private set; }

    public int? IdentityVerificationId { get; private set; }
```

- `Complete(...)` imzasına `SaleDocumentContext context`'ten sonra `IdentificationStamp identification` ekle. Gövdede
  beş alanı ondan doldur.
- `grep -rn "SaleDocument.Complete(" src/backend` ile bütün çağıranları bul. Handler ve testler var; hepsine bir
  damga geçir. Testlerde `new IdentificationStamp(0, TransactionSide.Gave, 370_000, null, null)` yeterli.

`CurrentAccountEntry.cs`:
- Üç alan ekle: `decimal? IdentificationAmountTry`, `LinkedAnswer? LinkedAnswer`, `int? IdentityVerificationId`.
  Hepsi `private set`.
- Şu metodu ekle:

```csharp
    /// <summary>Records a hand-posted collection's or payment's identification. A fiş's own entry carries none — the fiş does.</summary>
    public void StampIdentification(IdentificationStamp stamp)
    {
        IdentificationAmountTry = stamp.AmountTry;
        LinkedAnswer = stamp.LinkedAnswer;
        IdentityVerificationId = stamp.VerificationId;
    }
```

- [ ] **Step 4: Configurations**

`CounterpartyConfiguration.cs`. Karmaşık tip deseni `InvoicingSettingsConfiguration.ConfigureSeller` ile aynıdır:

```csharp
        builder.Property(c => c.TradeRegistryNumber).HasMaxLength(50);
        builder.Property(c => c.ActivitySubject).HasMaxLength(200);
        builder.ComplexProperty(c => c.Identity, identity => ConfigureDetails(identity));
        builder.ComplexProperty(
            c => c.Representative,
            representative =>
            {
                representative.Property(r => r.FullName).HasMaxLength(200);
                representative.Property(r => r.NationalId).HasMaxLength(11);
                representative.Property(r => r.Address).HasMaxLength(500);
                representative.ComplexProperty(r => r.Details, details => ConfigureDetails(details));
            }
        );
```

```csharp
    private static void ConfigureDetails(ComplexPropertyBuilder<IdentityDetails> details)
    {
        details.Property(d => d.Nationality).HasMaxLength(100);
        details.Property(d => d.BirthPlace).HasMaxLength(100);
        details.Property(d => d.DocumentNumber).HasMaxLength(50);
        details.Property(d => d.Occupation).HasMaxLength(200);
    }
```

`FullName` ve `Address`'in mevcut uzunluklarını oku. Yukarıdaki 200/500 onlarla aynı olmalı, farklıysa mevcudu kullan.

`IdentityVerificationConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class IdentityVerificationConfiguration : IEntityTypeConfiguration<IdentityVerification>
{
    public void Configure(EntityTypeBuilder<IdentityVerification> builder)
    {
        builder.Property(v => v.Snapshot).IsRequired();
        builder.Property(v => v.Evidence).IsRequired();
        builder.Property(v => v.EvidenceContentType).HasMaxLength(50).IsUnicode(false).IsRequired();
        builder.Property(v => v.DisclosureVersion).HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(v => v.VerifiedByFullName).HasMaxLength(200).IsRequired();
        builder.Ignore(v => v.IsUsed);
        builder.HasOne<Counterparty>().WithMany().HasForeignKey(v => v.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(v => new { v.TenantId, v.CounterpartyId, v.VerifiedAt });
    }
}
```

`SaleDocumentConfiguration.cs`:

```csharp
        builder.Property(d => d.IdentificationAmountTry).HasPrecision(18, 2);
        builder.Property(d => d.IdentificationThresholdTry).HasPrecision(18, 2);
        builder.HasOne<IdentityVerification>().WithMany().HasForeignKey(d => d.IdentityVerificationId).OnDelete(DeleteBehavior.Restrict);

        // "Earlier fişler of this customer, of the same side, not yet identified" — the linked-transaction question.
        builder
            .HasIndex(d => new { d.TenantId, d.CounterpartyId, d.OccurredAt })
            .HasFilter("[CounterpartyId] IS NOT NULL")
            .IncludeProperties(d => new { d.Status, d.IdentificationSide, d.IdentificationAmountTry, d.IdentityVerificationId, d.DocumentNo });
```

Mevcut `(TenantId, CounterpartyId)` indeksi bunun öneki olur. Gereksizleştiyse onu kaldır ve migration'da düştüğünü
gör. Bunu yalnız başka sorguların (`GetCounterparty360`) yeni indeksi kullanabildiği doğrulanırsa yap.

`CurrentAccountEntryConfiguration.cs`: `IdentificationAmountTry` için `HasPrecision(18, 2)`; `IdentityVerificationId`
için `IdentityVerification`'a `Restrict` FK.

DbSet: `DbSet<IdentityVerification> IdentityVerifications`.

- [ ] **Step 5: Migration** — B1 Step 7'nin plan 1'deki tarifiyle: `dotnet ef migrations add AddIdentityVerification --no-build …`.
      Oku:
  - `SaleDocuments.IdentificationSide` NOT NULL, mevcut satırlar için `defaultValue: 1` (Gave) olmalı.
  - `IdentificationAmountTry` ve `IdentificationThresholdTry` için `defaultValue: 0m` olmalı.
  - EF böyle üretmediyse migration'a `defaultValue` ekle. Model tarafında varsayılan yoktur; eski test satırları
    yalnız bir kez dolar.

  Sonra `has-pending-model-changes` → "No changes".

- [ ] **Step 6: Run** — `FullyQualifiedName~Compliance.IdentityVerificationTests` PASS; bütün testler yeşil.
- [ ] **Step 7: Commit** (izin varsa) — `feat(compliance): the identity a card carries and a verification record`

---

### Task B2: Kimlik eksikleri ve TCKN doğrulaması

**Files:**
- Create: `src/backend/Domain/Counterparties/TurkishIdNumber.cs`
- Create: `src/backend/Application/Compliance/Identification/IdentityRequirements.cs`
- Test: `src/backend/Tests/Compliance/TurkishIdNumberTests.cs`, `src/backend/Tests/Compliance/IdentityRequirementsTests.cs`

**Interfaces:**
- Produces:
  - `TurkishIdNumber.IsValid(string?) : bool`
  - `IdentityRequirements.Problems(Counterparty card, IdentificationMethod method) : IReadOnlyList<IdentityProblem>`.
    `HandwrittenForm` için yalnız kart kimliğini ister: kişide ad ve TC (yabancıda yalnız ad), şirkette unvan ve VKN.
    Gerisi formdadır.
  - `record IdentityProblem(string Field, IdentityProblemKind Kind)`
  - `enum IdentityProblemKind { Missing, NotATurkishIdNumber, DocumentNotAccepted }`
  - `Field`, komutun C# yolunu verir: `NationalId`, `Details.BirthDate`, `Representative.Details.DocumentNumber`.
    `CustomResults` bunları JSON yoluna çevirir.

- [ ] **Step 1: Failing tests**

`TurkishIdNumberTests.cs`:

```csharp
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Compliance;

public class TurkishIdNumberTests
{
    [Theory]
    [InlineData("10000000146")] // a well-known valid test number
    [InlineData("12345678950")]
    public void AValidNumber_Passes(string number) => Assert.True(TurkishIdNumber.IsValid(number));

    [Theory]
    [InlineData("12345678901")] // wrong check digits
    [InlineData("02345678950")] // first digit zero
    [InlineData("1234567895")]  // ten digits
    [InlineData("1234567895a")]
    [InlineData(null)]
    [InlineData("")]
    public void AnInvalidNumber_Fails(string? number) => Assert.False(TurkishIdNumber.IsValid(number));
}
```

`12345678950`'nin geçerli olduğunu algoritmayla elle doğrula:
- d10 = ((1+3+5+7+9)·7 − (2+4+6+8)) mod 10 = (175 − 20) mod 10 = 5
- d11 = (1+2+…+9+5) mod 10 = 50 mod 10 = 0

Yani 12345678950 geçerlidir.

`IdentityRequirementsTests.cs`:

```csharp
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Tests.Compliance;

public class IdentityRequirementsTests
{
    private static Counterparty CompletePerson() =>
        new()
        {
            FullName = "Ahmet Örnek",
            Type = CounterpartyType.Individual,
            NationalId = "12345678950",
            Address = "Kapalıçarşı 1",
            Identity = new IdentityDetails
            {
                BirthDate = new DateOnly(1980, 1, 1),
                DocumentType = IdentityDocumentType.NationalIdCard,
                DocumentNumber = "A12B34567",
                Occupation = "Esnaf",
            },
        };

    private static Counterparty CompleteCompany() =>
        new()
        {
            FullName = "Örnek Kuyumculuk Ltd. Şti.",
            Type = CounterpartyType.Corporate,
            TaxNumber = "1234567890",
            TaxOffice = "Beyazıt",
            Address = "Kapalıçarşı 2",
            PhoneNumber = "+905551112233",
            TradeRegistryNumber = "123456",
            ActivitySubject = "Kuyumculuk",
            Representative = new RepresentativeIdentity
            {
                FullName = "Ayşe Temsilci",
                NationalId = "10000000146",
                Address = "Fatih",
                Details = CompletePerson().Identity,
            },
        };

    private const IdentificationMethod Typed = IdentificationMethod.SignedOnScreen;

    [Fact]
    public void ACompletePerson_HasNoProblems() => Assert.Empty(IdentityRequirements.Problems(CompletePerson(), Typed));

    [Fact]
    public void ACompleteCompany_HasNoProblems() => Assert.Empty(IdentityRequirements.Problems(CompleteCompany(), Typed));

    [Fact]
    public void AHandwrittenForm_NeedsOnlyTheNameAndTheNumberTyped()
    {
        var person = new Counterparty { FullName = "Ahmet Örnek", Type = CounterpartyType.Individual, NationalId = "12345678950" };
        var company = new Counterparty { FullName = "Örnek Ltd.", Type = CounterpartyType.Corporate, TaxNumber = "1234567890" };

        Assert.Empty(IdentityRequirements.Problems(person, IdentificationMethod.HandwrittenForm));
        Assert.Empty(IdentityRequirements.Problems(company, IdentificationMethod.HandwrittenForm));
        Assert.Equal(
            "NationalId",
            Assert.Single(IdentityRequirements.Problems(new Counterparty { FullName = "A B", Type = CounterpartyType.Individual }, IdentificationMethod.HandwrittenForm)).Field
        );
    }

    [Fact]
    public void AnEmptyPerson_IsMissingEveryRequiredField()
    {
        var fields = IdentityRequirements.Problems(new Counterparty { FullName = "A", Type = CounterpartyType.Individual }, Typed)
            .Select(p => p.Field)
            .ToHashSet();

        Assert.Equal(
            ["NationalId", "Address", "Details.BirthDate", "Details.DocumentType", "Details.DocumentNumber", "Details.Occupation"],
            fields.Order()
        );
    }

    [Fact]
    public void AForeigner_NeedsNationalityAndBirthPlace_NotATurkishNumber()
    {
        var foreigner = CompletePerson();
        foreigner.NationalId = null;
        foreigner.Identity = foreigner.Identity with { IsForeignNational = true, DocumentType = IdentityDocumentType.Passport };

        var fields = IdentityRequirements.Problems(foreigner, Typed).Select(p => p.Field).ToHashSet();

        Assert.Equal(["Details.BirthPlace", "Details.Nationality"], fields.Order());
    }

    [Fact]
    public void ATurkishCitizen_CannotShowAResidencePermit()
    {
        var person = CompletePerson();
        person.Identity = person.Identity with { DocumentType = IdentityDocumentType.ResidencePermit };

        var problem = Assert.Single(IdentityRequirements.Problems(person, Typed));
        Assert.Equal(("Details.DocumentType", IdentityProblemKind.DocumentNotAccepted), (problem.Field, problem.Kind));
    }

    [Fact]
    public void AWrongTurkishNumber_IsNamed()
    {
        var person = CompletePerson();
        person.NationalId = "12345678901";

        var problem = Assert.Single(IdentityRequirements.Problems(person, Typed));
        Assert.Equal(("NationalId", IdentityProblemKind.NotATurkishIdNumber), (problem.Field, problem.Kind));
    }

    [Fact]
    public void ACompanyWithoutARepresentative_IsMissingTheirFields()
    {
        var company = CompleteCompany();
        company.Representative = new RepresentativeIdentity();

        var fields = IdentityRequirements.Problems(company, Typed).Select(p => p.Field).ToHashSet();

        Assert.Contains("Representative.FullName", fields);
        Assert.Contains("Representative.NationalId", fields);
        Assert.Contains("Representative.Details.BirthDate", fields);
    }
}
```

- [ ] **Step 2: Run to verify failure** — build FAIL.

- [ ] **Step 3: Implement**

`TurkishIdNumber.cs`:

```csharp
namespace KuyumSmart.Domain.Counterparties;

/// <summary>The TC Kimlik No check: eleven digits, the first not zero, the last two check digits.</summary>
public static class TurkishIdNumber
{
    public static bool IsValid(string? number)
    {
        if (number is not { Length: 11 } || !number.All(char.IsAsciiDigit) || number[0] == '0')
            return false;

        var d = number.Select(c => c - '0').ToArray();
        var odd = d[0] + d[2] + d[4] + d[6] + d[8];
        var even = d[1] + d[3] + d[5] + d[7];
        var tenth = ((odd * 7 - even) % 10 + 10) % 10;
        var eleventh = (d[..10].Sum()) % 10;
        return d[9] == tenth && d[10] == eleventh;
    }
}
```

`IdentityRequirements.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Identification;

public enum IdentityProblemKind
{
    Missing,
    NotATurkishIdNumber,
    DocumentNotAccepted,
}

public sealed record IdentityProblem(string Field, IdentityProblemKind Kind);

/// <summary>What a card still lacks before it can be identified (Tedbirler Yön. md. 6/1, 7/1).</summary>
/// <remarks>
/// <para>A person: name, TCKN (a Turkish citizen) or nationality and birth place (a foreigner), birth date, the
/// document's type and number, address, occupation. Phone and e-mail are "varsa" — not required.</para>
/// <para>A company: title, VKN, tax office, ticaret sicil no, faaliyet konusu, address, phone — and the representative as a
/// person.</para>
/// <para>Field names are the command's C# paths, so the problems land on the right boxes.</para>
/// </remarks>
public static class IdentityRequirements
{
    private static readonly IdentityDocumentType[] Citizen =
        [IdentityDocumentType.NationalIdCard, IdentityDocumentType.DriversLicence, IdentityDocumentType.Passport];

    private static readonly IdentityDocumentType[] Foreigner =
        [IdentityDocumentType.Passport, IdentityDocumentType.ResidencePermit];

    public static IReadOnlyList<IdentityProblem> Problems(Counterparty card, IdentificationMethod method)
    {
        var problems = new List<IdentityProblem>();
        if (method == IdentificationMethod.HandwrittenForm)
        {
            // The form in the photo carries the rest (md. 6/2: an image of the information in place of recording it).
            // The name and the number are typed because the freeze-list check reads them; it cannot read handwriting.
            Require(problems, "FullName", card.FullName);
            if (card.Type == CounterpartyType.Corporate)
                Require(problems, "TaxNumber", card.TaxNumber);
            else if (!card.Identity.IsForeignNational)
                NationalId(problems, string.Empty, card.NationalId);
            return problems;
        }

        if (card.Type == CounterpartyType.Corporate)
        {
            Require(problems, "FullName", card.FullName);
            Require(problems, "TaxNumber", card.TaxNumber);
            Require(problems, "TaxOffice", card.TaxOffice);
            Require(problems, "TradeRegistryNumber", card.TradeRegistryNumber);
            Require(problems, "ActivitySubject", card.ActivitySubject);
            Require(problems, "Address", card.Address);
            Require(problems, "PhoneNumber", card.PhoneNumber);
            Person(problems, "Representative.", card.Representative.FullName, card.Representative.NationalId, card.Representative.Address, card.Representative.Details);
        }
        else
        {
            Person(problems, string.Empty, card.FullName, card.NationalId, card.Address, card.Identity);
        }

        return problems;
    }

    private static void Person(
        List<IdentityProblem> problems,
        string prefix,
        string? fullName,
        string? nationalId,
        string? address,
        IdentityDetails details
    )
    {
        Require(problems, prefix + "FullName", fullName);
        Require(problems, prefix + "Address", address);

        if (details.IsForeignNational)
        {
            Require(problems, prefix + "Details.Nationality", details.Nationality);
            Require(problems, prefix + "Details.BirthPlace", details.BirthPlace);
        }
        else
            NationalId(problems, prefix, nationalId);

        if (details.BirthDate is null)
            problems.Add(new(prefix + "Details.BirthDate", IdentityProblemKind.Missing));

        if (details.DocumentType is not { } document)
            problems.Add(new(prefix + "Details.DocumentType", IdentityProblemKind.Missing));
        else if (!(details.IsForeignNational ? Foreigner : Citizen).Contains(document))
            problems.Add(new(prefix + "Details.DocumentType", IdentityProblemKind.DocumentNotAccepted));

        Require(problems, prefix + "Details.DocumentNumber", details.DocumentNumber);
        Require(problems, prefix + "Details.Occupation", details.Occupation);
    }

    private static void NationalId(List<IdentityProblem> problems, string prefix, string? nationalId)
    {
        if (string.IsNullOrWhiteSpace(nationalId))
            problems.Add(new(prefix + "NationalId", IdentityProblemKind.Missing));
        else if (!TurkishIdNumber.IsValid(nationalId))
            problems.Add(new(prefix + "NationalId", IdentityProblemKind.NotATurkishIdNumber));
    }

    private static void Require(List<IdentityProblem> problems, string field, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            problems.Add(new(field, IdentityProblemKind.Missing));
    }
}
```

`AnEmptyPerson` testinin beklediği alanlar: `FullName` "A" dolu olduğundan `FullName` problem değildir. `NationalId`,
`Address` ve dört `Details.*` alanı. Test listesi buna göre yazıldı.

- [ ] **Step 4: Run** — iki test sınıfı PASS.
- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): what a card lacks before it can be identified`

---

### Task B3: TL karşılığı ve eşik ayarı

**Files:**
- Create: `src/backend/Application/Common/Options/IdentificationOptions.cs`
- Create: `src/backend/Application/Compliance/Identification/LiraValuation.cs`
- Modify: `src/backend/Domain/Compliance/ComplianceErrors.cs` (`RateUnavailable`)
- Modify: `src/backend/Infrastructure/Configuration/OptionsServiceExtensions.cs`, `src/backend/Application/DependencyInjection.cs`
- Test: `src/backend/Tests/Compliance/LiraValuationTests.cs`

**Interfaces:**
- Produces:
  - `IdentificationOptions`:
    - `SectionName = "Identification"`
    - `ThresholdTry = 370_000`
    - `LinkedLookbackDays = 30`
    - `VerificationValidFor = 30 dk`
    - `MaxEvidenceBytes = 5_000_000`
  - `LiraValuation` (Scoped):
    - `FactorAsync(DisplayCurrency currency, CancellationToken) : Task<decimal?>` — TRY için 1
    - `OfFis(SaleTotals totals, IEnumerable<SaleDocumentTender> tenders, decimal factor) : (decimal AmountTry, TransactionSide Side)`, statik
    - `OfEntryAsync(SettlementUnit unit, decimal amount, CancellationToken) : Task<decimal?>`
  - `ComplianceErrors.RateUnavailable`:
    `Error.ServiceUnavailable("Identification.RateUnavailable", "The transaction's value in lira cannot be worked out: no exchange rate.")`

- [ ] **Step 1: Failing tests**

`LiraValuationTests.cs` (birim; `StubExchangeRateService`). Oku: kurucusunda `pairs` yoksa
`GetConversionRatesAsync` `NotSupportedException` atar. Testlerde `pairs` ver ya da sınıfı alt sınıflayıp
`GetConversionRatesAsync`'i ez. Mevcut testlerin nasıl yaptığına bak (`grep -rn "GetConversionRatesAsync" src/backend/Tests`).

```csharp
    [Fact] public async Task ALiraFis_HasFactorOne()
    // FactorAsync(TRY) == 1, conversion hiç çağrılmaz.

    [Fact] public async Task ADollarFis_UsesTheConversionFactor()
    // stub USD→TRY 41,50 → FactorAsync(USD) == 41,50m.

    [Fact] public async Task ADollarFis_WithoutAConversionRate_IsNull()
    // stub USD → null → FactorAsync(USD) == null.

    [Fact] public void AFis_IsTheLargerSide_InLira()
    // totals ItemsTotal 300_000, tenders: biri LineAmount 100_000 ChargedAmount 100_000, biri LineAmount 250_000 ChargedAmount 255_000
    // → received 355_000 > given 300_000 → (355_000, Received). factor 1.

    [Fact] public void ADollarSale_IsConvertedAndRounded()
    // ItemsTotal 10_000 USD, tenders 10_000, factor 41,5 → (415_000, Gave).

    [Fact] public async Task AGoldCollection_IsValuedAtTheGramRate()
    // OfEntryAsync(PureGoldGram, 400, ...) gram kuru 3_500 TRY → 1_400_000.

    [Fact] public async Task ACurrencyWithoutARate_IsNull()
    // OfEntryAsync(GBP, 100) → null (GBP'nin DisplayCurrency karşılığı yok).
```

`SaleDocumentTender` kurucusu/fabrikası testte zor kuruluyorsa `OfFis`'i `(decimal itemsTotal, IEnumerable<(decimal line, decimal charged)> tenders, decimal factor)`
alan saf bir yardımcıya böl ve testi ona yaz. Handler `tenders.Select(t => (t.LineAmount, t.ChargedAmount))`
geçirir.

- [ ] **Step 2: Run to verify failure** — build FAIL.

- [ ] **Step 3: Implement**

`IdentificationOptions.cs`:

```csharp
using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>How identification at the threshold behaves — product choices, not law (the law sets no number for either).</summary>
public sealed class IdentificationOptions
{
    public const string SectionName = "Identification";

    /// <summary>The amount from which a transaction needs identification (Tedbirler Yön. md. 5/1-b): 370.000 TL since
    /// Cumhurbaşkanı Kararı 11845 (RG 07.10.2026). A new decree changes this setting; each fiş records the value it was
    /// judged against.</summary>
    [Range(1, 100_000_000)]
    public decimal ThresholdTry { get; init; } = 370_000m;

    /// <summary>The largest signature image or form photo accepted. The counter scales photos down before sending.</summary>
    [Range(100_000, 20_000_000)]
    public int MaxEvidenceBytes { get; init; } = 5_000_000;

    /// <summary>How far back the counter looks for earlier transactions of the customer to ask "are these linked?".
    /// MASAK SSS 44: there is no fixed window; this is only how far the question reaches.</summary>
    [Range(1, 365)]
    public int LinkedLookbackDays { get; init; } = 30;

    /// <summary>How long a verification taken at the counter stays usable for its transaction.</summary>
    [Range(typeof(TimeSpan), "00:05:00", "02:00:00")]
    public TimeSpan VerificationValidFor { get; init; } = TimeSpan.FromMinutes(30);
}
```

`LiraValuation.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Sales;
using KuyumSmart.Domain.Valuables;

namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>A transaction's value in lira, for the identification threshold — the law's figure is in TL.</summary>
/// <remarks>
/// <para><b>At the transaction's own rates.</b> A fiş is rate-locked (RateLockBehaviour pins this scope's rate service),
/// so its factor is the rate it was priced at. An account entry is not locked and reads the current rate.</para>
/// <para><b>No rate, no guess.</b> A dollar fiş whose dollar rate is missing has no lira value; the caller refuses
/// rather than treating dollars as lira.</para>
/// </remarks>
public sealed class LiraValuation(IExchangeRateService exchangeRates)
{
    public async Task<decimal?> FactorAsync(DisplayCurrency currency, CancellationToken cancellationToken)
    {
        if (currency == DisplayCurrency.TRY)
            return 1m;

        var factors = await exchangeRates.GetConversionRatesAsync(DisplayCurrency.TRY, cancellationToken);
        return factors.GetValueOrDefault(currency);
    }

    /// <summary>The larger of what the tenant gave (every item line) and took (every tender, at what it was charged),
    /// in lira. A residual left on the account is on the larger side already: it is what the smaller side lacks.</summary>
    public static (decimal AmountTry, TransactionSide Side) OfFis(
        decimal itemsTotal,
        IEnumerable<(decimal Line, decimal Charged)> tenders,
        decimal factor
    )
    {
        var received = tenders.Sum(t => Math.Max(t.Line, t.Charged));
        var side = itemsTotal >= received ? TransactionSide.Gave : TransactionSide.Received;
        return (Math.Round(Math.Max(itemsTotal, received) * factor, 2, MidpointRounding.AwayFromZero), side);
    }

    public async Task<decimal?> OfEntryAsync(SettlementUnit unit, decimal amount, CancellationToken cancellationToken)
    {
        if (unit.IsMetal())
        {
            var gram = await exchangeRates.GetMetalGramRateAsync(unit, DisplayCurrency.TRY, cancellationToken);
            return gram is null ? null : Math.Round(amount * gram.Price, 2, MidpointRounding.AwayFromZero);
        }

        if (unit.ToDisplayCurrency() is not { } currency)
            return null;

        var factor = await FactorAsync(currency, cancellationToken);
        return factor is null ? null : Math.Round(amount * factor.Value, 2, MidpointRounding.AwayFromZero);
    }
}
```

`MetalRate`'in fiyat alanının adını `IExchangeRateService.cs`'teki tipte oku (`Price` değilse düzelt).
`SaleDocumentTender.ChargedAmount` kart dışı ödemelerde dolu mu, oku. Boşsa (`0`) `Math.Max` bunu zaten karşılar.

Kayıtlar:
- `AddValidatedOptions<IdentificationOptions>(IdentificationOptions.SectionName)`
- `services.AddScoped<LiraValuation>();`

Çeviri `Identification.RateUnavailable`:

| Dil | Metin |
|---|---|
| tr | İşlemin TL karşılığı hesaplanamadı: döviz kuru alınamıyor. Biraz sonra tekrar deneyin. |
| en | The transaction's value in lira cannot be worked out: no exchange rate. Try again shortly. |
| de | Der Lira-Wert des Vorgangs kann nicht berechnet werden: kein Wechselkurs. Bitte gleich erneut versuchen. |

- [ ] **Step 4: Run** — PASS.
- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): a transaction's value in lira`

---

### Task B4: Kimlik kapısı ve 409'un uzantısı

**Files:**
- Create: `src/backend/Domain/Compliance/IdentificationDemand.cs`
- Create: `src/backend/Domain/Compliance/IdentificationErrors.cs`
- Create: `src/backend/Application/Compliance/Identification/IdentificationGate.cs`
- Modify: `src/backend/Api/Extensions/OpenApiExtensions.cs` (`DescribeProblemExtensions`'a `identification`)
- Modify: `AppTranslations.{tr,en,de}.json`
- Test: `src/backend/Tests/Compliance/IdentificationGateTests.cs`

**Interfaces:**
- Produces:
  - `enum IdentifiedSource { Fis = 1, CurrentAccountEntry = 2 }`
  - `enum IdentificationReason { Amount = 1, Linked = 2 }`
  - `sealed record LinkedTransaction(IdentifiedSource Source, int Id, string? Number, DateTimeOffset OccurredAt, decimal AmountTry)`
  - `sealed record IdentificationDemand(decimal ThresholdTry, decimal AmountTry, IdentificationReason Reason, IReadOnlyList<LinkedTransaction> Linked)`
  - `IdentificationErrors`:
    - `Required(IdentificationDemand)`: 409, `"Identification.Required"`, uzantı `identification`
    - `LinkedQuestion(IdentificationDemand)`: 409, `"Identification.LinkedQuestion"`, uzantı `identification`
    - `CustomerRequired`: 409, `"Identification.CustomerRequired"`
    - `VerificationUnusable(IdentificationDemand)`: 409, `"Identification.VerificationUnusable"`, uzantı `identification`
  - `IdentificationGate.CheckAsync(IdentificationRequest, CancellationToken) : Task<Result<IdentificationPass>>`
  - `record IdentificationRequest(int TenantId, int? CounterpartyId, IdentifiedSource Source, TransactionSide Side, decimal AmountTry, DateTimeOffset OccurredAt, int? VerificationId, LinkedAnswer? LinkedAnswer)`
  - `record IdentificationPass(IdentificationStamp Stamp, IdentityVerification? Verification)`. `Verification` izlenen
    (tracked) satırdır; çağıran, işlem satırı yazıldıktan sonra `MarkUsedBy…` der.

- [ ] **Step 1: Failing tests** — `IdentificationGateTests` (SQL; `TenantSeed` ve `FakeCurrentUser`). Kurulum:
  - bir tenant ve bir kişi kartı;
  - gerekiyorsa önceki fişler. `SaleDocument`'ı doğrudan yazmak zor olabilir. O zaman `CompleteSaleTransactionTests`'teki
    yardımcıyla gerçek fiş kes ya da `ExecuteUpdate` ile `IdentificationAmountTry`'yi ayarla.

```csharp
    [RequiresDockerFact] public async Task UnderTheThreshold_WithNoHistory_Passes()
    // 100_000 → başarı; Stamp(100_000, Gave, 370_000, null, null).

    [RequiresDockerFact] public async Task AtTheThreshold_WithoutAVerification_DemandsOne()
    // 370_000 → Identification.Required; Extensions["identification"] is IdentificationDemand(370_000, 370_000, Amount, []).

    [RequiresDockerFact] public async Task AtTheThreshold_WithoutACustomer_IsRefused()
    // CounterpartyId null, 400_000 → Identification.CustomerRequired.

    [RequiresDockerFact] public async Task AtTheThreshold_WithAFreshVerification_PassesAndHandsItBack()
    // IdentityVerification.Record(..., VerifiedAt = now-5dk) kaydet → başarı; Verification aynı satır, Stamp.VerificationId = id.

    [RequiresDockerFact] public async Task AnOldVerification_IsUnusable()
    // VerifiedAt = now-31dk → Identification.VerificationUnusable.

    [RequiresDockerFact] public async Task AVerificationForAnotherCard_IsUnusable()

    [RequiresDockerFact] public async Task AUsedVerification_IsUnusable()

    [RequiresDockerFact] public async Task EarlierSameSideTransactions_ReachingTheThreshold_AskTheLinkedQuestion()
    // önceki iki fiş (Gave, 150_000 ve 120_000, 10 gün önce), şimdiki 110_000 Gave → Identification.LinkedQuestion;
    // demand.Reason Linked, AmountTry 110_000, Linked iki satır (OccurredAt sıralı), ThresholdTry 370_000.

    [RequiresDockerFact] public async Task NotLinked_Passes_AndIsRecorded()
    // aynı kurulum + LinkedAnswer NotLinked → başarı; Stamp.LinkedAnswer NotLinked, VerificationId null.

    [RequiresDockerFact] public async Task Linked_DemandsAVerification_ThenPassesWithIt()
    // LinkedAnswer Linked, VerificationId null → Identification.Required (Reason Linked); taze tespitle → başarı.

    [RequiresDockerFact] public async Task TheOtherSide_AndOldOnes_AndIdentifiedOnes_DoNotCount()
    // önceki: Received 300_000 (diğer taraf), Gave 300_000 ama 40 gün önce, Gave 300_000 ama IdentityVerificationId dolu,
    // Gave 300_000 ama Status Cancelled → şimdiki 100_000 Gave geçer, soru yok.

    [RequiresDockerFact] public async Task AnAccountEntry_LooksAtEarlierEntriesOfItsOwnType()
    // önceki Collection entry IdentificationAmountTry 300_000, şimdiki Received 100_000 CurrentAccountEntry → LinkedQuestion;
    // önceki Payment entry sayılmaz.

    [RequiresDockerFact] public async Task ASupplierCard_IsNeverAsked()
    // kart Role = Wholesaler, 900_000 → başarı, VerificationId null; Role = Workshop aynı.
```

- [ ] **Step 2: Run to verify failure.**

- [ ] **Step 3: Implement**

`IdentificationDemand.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

public enum IdentifiedSource
{
    Fis = 1,
    CurrentAccountEntry = 2,
}

public enum IdentificationReason
{
    /// <summary>The transaction alone reaches the threshold.</summary>
    Amount = 1,

    /// <summary>It reaches it with earlier ones the seller said are linked.</summary>
    Linked = 2,
}

/// <summary>An earlier transaction of the customer counted toward the threshold. No name, no number but the fiş's.</summary>
public sealed record LinkedTransaction(IdentifiedSource Source, int Id, string? Number, DateTimeOffset OccurredAt, decimal AmountTry);

/// <summary>What the counter is told when a transaction needs identification, or the linked-transaction question.</summary>
public sealed record IdentificationDemand(
    decimal ThresholdTry,
    decimal AmountTry,
    IdentificationReason Reason,
    IReadOnlyList<LinkedTransaction> Linked
);
```

`IdentificationErrors.cs` (`SaleErrors.PriceBelowCostNeedsConfirmation`'ın deseni):

```csharp
namespace KuyumSmart.Domain.Compliance;

public static class IdentificationErrors
{
    public static Error Required(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.Required",
            "This transaction needs the customer's identity and signature first."
        ) with { Extensions = new Dictionary<string, object?> { ["identification"] = demand } };

    public static Error LinkedQuestion(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.LinkedQuestion",
            "Together with the customer's earlier transactions this reaches the identification threshold: say whether they are linked."
        ) with { Extensions = new Dictionary<string, object?> { ["identification"] = demand } };

    public static Error VerificationUnusable(IdentificationDemand demand) =>
        Error.Conflict(
            "Identification.VerificationUnusable",
            "The identification taken cannot be used for this transaction; take it again."
        ) with { Extensions = new Dictionary<string, object?> { ["identification"] = demand } };

    public static readonly Error CustomerRequired = Error.Conflict(
        "Identification.CustomerRequired",
        "A transaction of this amount must name the customer."
    );
}
```

`IdentificationGate.cs`:

```csharp
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;
using KuyumSmart.Domain.CurrentAccounts;
using KuyumSmart.Domain.Sales;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.Identification;

public sealed record IdentificationRequest(
    int TenantId,
    int? CounterpartyId,
    IdentifiedSource Source,
    TransactionSide Side,
    decimal AmountTry,
    DateTimeOffset OccurredAt,
    int? VerificationId,
    LinkedAnswer? LinkedAnswer
);

/// <param name="Verification">Tracked; the caller marks it used once its transaction row has an id.</param>
public sealed record IdentificationPass(IdentificationStamp Stamp, IdentityVerification? Verification);

/// <summary>Decides whether a transaction may go through as far as identification goes (Tedbirler Yön. md. 5, 22).</summary>
/// <remarks>
/// <para><b>At or over the threshold:</b> a customer must be named and a usable verification of that customer given —
/// otherwise the transaction does not happen (md. 22/1). No owner override.</para>
/// <para><b>Under it:</b> if the customer's earlier transactions of the same side, within the lookback and not yet
/// identified, reach the threshold together with this one, the seller is asked whether they are linked. "Linked" makes
/// it a threshold transaction; "not linked" lets it through and is recorded.</para>
/// <para>Database reads only: called inside the transaction that writes the fiş or the entry, which may be replayed.</para>
/// </remarks>
public sealed class IdentificationGate(
    IApplicationDbContext context,
    TimeProvider timeProvider,
    IOptions<IdentificationOptions> options
)
{
    public async Task<Result<IdentificationPass>> CheckAsync(IdentificationRequest request, CancellationToken cancellationToken)
    {
        var day = DateOnly.FromDateTime(request.OccurredAt.AtTenant().DateTime);
        var threshold = options.Value.ThresholdTry;

        // Identification is asked of the tenant's customers only — never of a wholesaler or a workshop it trades with
        // (owner's decision, 12.10.2026). The card is read for its role alone.
        if (request.CounterpartyId is { } cardId)
        {
            var role = await context
                .Counterparties.Where(c => c.Id == cardId)
                .Select(c => (CounterpartyRole?)c.Role)
                .FirstOrDefaultAsync(cancellationToken);
            if (role is { } known && known != CounterpartyRole.Customer)
                return new IdentificationPass(new IdentificationStamp(request.AmountTry, request.Side, threshold, null, null), null);
        }

        var reason = request.AmountTry >= threshold ? IdentificationReason.Amount : (IdentificationReason?)null;
        IReadOnlyList<LinkedTransaction> linked = [];

        if (reason is null && request.CounterpartyId is { } counterpartyId && request.LinkedAnswer != LinkedAnswer.NotLinked)
        {
            linked = await EarlierAsync(request, counterpartyId, day, cancellationToken);
            if (linked.Sum(t => t.AmountTry) + request.AmountTry >= threshold)
            {
                var question = new IdentificationDemand(threshold, request.AmountTry, IdentificationReason.Linked, linked);
                if (request.LinkedAnswer is null)
                    return Result.Failure<IdentificationPass>(IdentificationErrors.LinkedQuestion(question));
                reason = IdentificationReason.Linked;
            }
        }

        if (reason is null)
            return new IdentificationPass(
                new IdentificationStamp(request.AmountTry, request.Side, threshold, request.LinkedAnswer, null),
                null
            );

        if (request.CounterpartyId is not { } customer)
            return Result.Failure<IdentificationPass>(IdentificationErrors.CustomerRequired);

        var demand = new IdentificationDemand(threshold, request.AmountTry, reason.Value, linked);
        if (request.VerificationId is not { } verificationId)
            return Result.Failure<IdentificationPass>(IdentificationErrors.Required(demand));

        var verification = await context.IdentityVerifications.FirstOrDefaultAsync(v => v.Id == verificationId, cancellationToken);
        if (verification is null || !verification.IsUsable(customer, timeProvider.GetUtcNow(), options.Value.VerificationValidFor))
            return Result.Failure<IdentificationPass>(IdentificationErrors.VerificationUnusable(demand));

        return new IdentificationPass(
            new IdentificationStamp(request.AmountTry, request.Side, threshold, request.LinkedAnswer, verification.Id),
            verification
        );
    }

    private async Task<IReadOnlyList<LinkedTransaction>> EarlierAsync(
        IdentificationRequest request,
        int counterpartyId,
        DateOnly day,
        CancellationToken cancellationToken
    )
    {
        var from = day.AddDays(-options.Value.LinkedLookbackDays).AtTenantMidnight();

        if (request.Source == IdentifiedSource.Fis)
            return await context
                .SaleDocuments.Where(d =>
                    d.CounterpartyId == counterpartyId
                    && d.Status == SaleDocumentStatus.Completed
                    && d.IdentificationSide == request.Side
                    && d.IdentityVerificationId == null
                    && d.OccurredAt >= from
                )
                .OrderBy(d => d.OccurredAt)
                .ThenBy(d => d.Id)
                .Select(d => new LinkedTransaction(IdentifiedSource.Fis, d.Id, d.DocumentNo, d.OccurredAt, d.IdentificationAmountTry))
                .ToListAsync(cancellationToken);

        var entryType = request.Side == TransactionSide.Received ? CurrentAccountEntryType.Collection : CurrentAccountEntryType.Payment;
        return await context
            .CurrentAccountEntries.Where(e =>
                e.CurrentAccount!.CounterpartyId == counterpartyId
                && e.EntryType == entryType
                && e.IdentificationAmountTry != null
                && e.IdentityVerificationId == null
                && e.OccurredAt >= from
            )
            .OrderBy(e => e.OccurredAt)
            .ThenBy(e => e.Id)
            .Select(e => new LinkedTransaction(IdentifiedSource.CurrentAccountEntry, e.Id, null, e.OccurredAt, e.IdentificationAmountTry!.Value))
            .ToListAsync(cancellationToken);
    }
}
```

Okuman gerekenler:
- `CurrentAccountEntry`'nin hesabına gezinme özelliğinin adını (`CurrentAccount`) ve `OccurredAt`'in adını oku. Farklıysa
  `Join` ile yaz.
- `AtTenantMidnight` `DateOnlyExtensions`'tadır, imzasını oku.
- `IApplicationDbContext`'te `CurrentAccountEntries` DbSet'inin adını doğrula.

Kayıt: `services.AddScoped<IdentificationGate>();`.

`OpenApiExtensions.DescribeProblemExtensions`: `losses`'ın tanımlandığı yerin yanına `identification`'ı ekle.
- Nesnedir, alanları `thresholdTry` (number), `amountTry` (number), `reason` (string enum: `Amount`/`Linked`) ve
  `linked`'dir.
- `linked` bir dizidir. Her öğe şu alanları taşır: `source` (string enum), `id` (integer), `number` (string|null),
  `occurredAt` (date-time) ve `amountTry` (number).
- `losses`'ın şema yazma biçimini birebir taklit et. Böylece Orval `HttpValidationProblemDetails.identification`'ı
  üretir.

Çeviriler:

| Anahtar | tr | en | de |
|---|---|---|---|
| `Identification.Required` | Bu tutardaki işlemde müşterinin kimlik bilgileri ve imzası alınmalıdır. | This transaction needs the customer's identity and signature first. | Für diesen Vorgang sind Ausweisdaten und Unterschrift des Kunden erforderlich. |
| `Identification.LinkedQuestion` | Müşterinin önceki işlemleriyle birlikte kimlik tespiti tutarına ulaşılıyor. İşlemlerin bağlantılı olup olmadığını belirtin. | Together with the customer's earlier transactions this reaches the identification amount. Say whether they are linked. | Zusammen mit früheren Vorgängen des Kunden wird der Identifizierungsbetrag erreicht. Geben Sie an, ob sie zusammenhängen. |
| `Identification.VerificationUnusable` | Alınan kimlik tespiti bu işlem için kullanılamıyor. Yeniden alın. | The identification taken cannot be used for this transaction. Take it again. | Die erfasste Identifizierung kann für diesen Vorgang nicht verwendet werden. Bitte neu erfassen. |
| `Identification.CustomerRequired` | Bu tutardaki işlemde müşteri seçilmelidir. | A transaction of this amount must name the customer. | Bei diesem Betrag muss ein Kunde ausgewählt werden. |

- [ ] **Step 4: Run** — gate testleri ve `Common` testleri (OpenApiContractTests, ErrorTranslationTests) PASS.
- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): the identification gate and the linked-transaction question`

---

### Task B5: Aydınlatma metni, kimlik okuma, tespit kaydı, uç noktalar

**Files:**
- Create: `src/backend/Application/Compliance/Identification/PrivacyNotice.cs`
- Create: `src/backend/Application/Compliance/Identification/IdentityDtos.cs`
- Create: `src/backend/Application/Compliance/Identification/IdentitySnapshot.cs`
- Create: `src/backend/Application/Compliance/Identification/Evidence.cs`
- Create: `src/backend/Application/Compliance/Identification/GetPrivacyNotice/GetPrivacyNoticeQuery.cs`
- Create: `src/backend/Application/Compliance/Identification/GetCounterpartyIdentity/GetCounterpartyIdentityQuery.cs`
- Create: `src/backend/Application/Compliance/Identification/RecordIdentityVerification/RecordIdentityVerificationCommand.cs`
- Create: `src/backend/Application/Compliance/Identification/RecordIdentityVerification/RecordIdentityVerificationCommandValidator.cs`
- Create: `src/backend/Api/Endpoints/Identification.cs`
- Modify: `AppTranslations.{tr,en,de}.json`
- Test: `src/backend/Tests/Compliance/RecordIdentityVerificationTests.cs`, `src/backend/Tests/Compliance/PrivacyNoticeTests.cs`

**Interfaces:**
- Produces (AnyTenantRole; operationId = metot adı):
  - `GET /api/Identification/privacy-notice` → `PrivacyNoticeDto(string Version, string Text)` (`GetPrivacyNotice`)
  - `GET /api/Identification/counterparties/{counterpartyId}` → `CounterpartyIdentityDto` (`GetCounterpartyIdentity`)
  - `POST /api/Identification/verifications` → `int`, 201 (`RecordIdentityVerification`)
  - DTO'lar:
    - `IdentityDetailsDto(DateOnly? BirthDate, bool IsForeignNational, string? Nationality, string? BirthPlace, IdentityDocumentType? DocumentType, string? DocumentNumber, string? Occupation)`
    - `RepresentativeDto(string? FullName, string? NationalId, string? Address, IdentityDetailsDto Details)`
    - `CounterpartyIdentityDto(int CounterpartyId, CounterpartyType Type, string FullName, string? NationalId, string? TaxNumber, string? TaxOffice, string? Address, string? City, string? PhoneNumber, string? TradeRegistryNumber, string? ActivitySubject, IdentityDetailsDto Details, RepresentativeDto Representative, DateTimeOffset? LastVerifiedAt)`
  - `RecordIdentityVerificationCommand(int CounterpartyId, CounterpartyType Type, string FullName, string? NationalId, string? TaxNumber, string? TaxOffice, string? Address, string? City, string? PhoneNumber, string? TradeRegistryNumber, string? ActivitySubject, IdentityDetailsDto Details, RepresentativeDto Representative, bool OriginalDocumentSeen, IdentificationMethod Method, string Evidence, string EvidenceContentType, string DisclosureVersion) : ICommand<int>, ITenantScoped`. `Evidence` base64'tür (bir `data:…;base64,` öneki gelirse atılır).

**Neden ayrı bir uç nokta grubu.** Plan 1'in `Compliance` grubu yalnız sahibindir. Kimliği tezgâhtaki satıcı alır, bu
yüzden `Identification` grubu `AnyTenantRolePolicy`'dir. Kart görünürlüğü `CounterpartyAccess.VisibleTo` /
`EnsureVisibleAsync` ile handler'da denetlenir: satıcı tedarikçi kartını göremez. Kimlik alanlarını kimin
**görebileceğinin** daraltılması ve görüntüleme kaydı 4. fazdadır.

- [ ] **Step 1: Failing tests**

`PrivacyNoticeTests` (birim; `PrivacyNotice.Compose`):
- `TheNotice_NamesTheTenantAndTheLegalGround`: `Compose(new TenantIdentity("Örnek Kuyumculuk", "Kapalıçarşı 1, Fatih/İstanbul", "0212 000 00 00", "a@b.c"))`
  sonucu şunları içerir: `"Örnek Kuyumculuk"`, `"5549"`, `"8 yıl"`, `"md. 11"`, `"açık rızanız alınmaz"`.
  Ayrıca `{` içermez; bütün yer tutucular dolmuş olmalı.
- `ATenantWithoutAnAddress_SaysSoPlainly`: adres null ise metin `"adres: mağazadan öğrenilebilir"` içerir. Boş bir
  `"Adres: "` satırı kalmaz.

`RecordIdentityVerificationTests` (SQL):

```csharp
    [RequiresDockerFact] public async Task ACompletePerson_IsRecorded_TheCardUpdated_AndTheSnapshotTaken()
    // kart: ad + telefon; komut tam kişi bilgisi + PrefilledFormSigned + küçük bir JPEG + DisclosureVersion = PrivacyNotice.Version
    // → id döner; kartta Identity.BirthDate vb. dolu, Identity.Nationality "Türkiye"; tespit satırı: Snapshot JSON'da "12345678950"
    // var, Evidence baytları gönderilenle aynı, EvidenceContentType "image/jpeg", VerifiedByUserId = kullanıcı;
    // FakeScreening.Calls = [(tenant, id, CardSaved)] (TC değişti).

    [RequiresDockerFact] public async Task AHandwrittenForm_NeedsOnlyTheNameAndTheTcknTyped()
    // kart yalnız ad; komut HandwrittenForm, NationalId 12345678950, Details boş, form fotoğrafı → id döner;
    // kartın Identity alanları boş kalır, NationalId yazıldı.

    [RequiresDockerFact] public async Task AnIncompletePerson_IsRefused_FieldByField_AndNothingIsWritten()
    // BirthDate ve Occupation boş → FieldValidation; anahtarlar "Details.BirthDate" ve "Details.Occupation"; tespit yok, kart değişmedi.

    [RequiresDockerFact] public async Task AWrongTurkishNumber_IsRefused()

    [RequiresDockerFact] public async Task ADrawnSignature_IsKept()
    // SignedOnScreen + geçerli küçük bir PNG (base64) → Evidence baytları eşit, EvidenceContentType "image/png".

    [RequiresDockerFact] public async Task ATypeThatDisagreesWithTheCard_IsRefused()
    // kart Individual, komut Corporate → Identification.TypeMismatch.

    [RequiresDockerFact] public async Task ASellerCannotIdentifyASupplierCard()
    // StoreStaff kullanıcısı, kart Wholesaler → Counterparty.Get.NotFound (EnsureVisibleAsync'in cevabı).

    [RequiresDockerFact] public async Task TheIdentityQuery_ReturnsTheCardsFields_AndTheLastVerification()
```

Doğrulayıcı testleri `RecordIdentityVerificationCommandValidatorTests`'te, saf birim olarak:
- `Evidence` boş → hata
- `EvidenceContentType` `image/png`, `image/jpeg`, `application/pdf` dışında → hata
- baytların imzası türüyle uyuşmuyor (PNG `89 50 4E 47`, JPEG `FF D8 FF`, PDF `25 50 44 46`) → hata
- `SignedOnScreen` ve PNG dışında bir tür → hata
- `MaxEvidenceBytes`'tan büyük → hata
- `OriginalDocumentSeen` false → hata
- `DisclosureVersion` eski → hata
- `Type` enum dışı → hata

- [ ] **Step 2: Run to verify failure.**

- [ ] **Step 3: The privacy notice**

`PrivacyNotice.cs`. Metin KVKK md. 10'un istediği başlıkları taşır. **Kullanıcıya teslimde "avukata okutulmalı"
denir.**

```csharp
namespace KuyumSmart.Application.Compliance.Identification;

/// <summary>Who the tenant is, as the notice names it — from the invoicing seller block when it is filled in.</summary>
public sealed record TenantIdentity(string Name, string? Address, string? Phone, string? Email);

/// <summary>The privacy notice (aydınlatma metni, KVKK md. 10) shown when a customer is identified for MASAK.</summary>
/// <remarks>
/// <para>One standard text for every tenant in this first version; the tenant's own name and address are written into it.
/// Its <see cref="Version"/> is recorded on every verification, so the tenant can show which text a customer was given.</para>
/// <para>No consent box: the processing rests on a legal obligation (KVKK md. 5/2-a and ç), and the Board's 2026/347
/// decision says a notice must then not be dressed up as a consent.</para>
/// <para>Turkish only — the text is a legal one and the customer is in Turkey. Change the text, change the version.</para>
/// </remarks>
public static class PrivacyNotice
{
    public const string Version = "2026-10-12";

    public static string Compose(TenantIdentity tenant)
    {
        var contact = string.Join(
            ", ",
            new[] { tenant.Address ?? "adres: mağazadan öğrenilebilir", tenant.Phone, tenant.Email }.Where(s => !string.IsNullOrWhiteSpace(s))
        );

        return $"""
            KİŞİSEL VERİLERİN İŞLENMESİNE İLİŞKİN AYDINLATMA METNİ

            Veri sorumlusu: {tenant.Name} ({contact}).

            İşlenen veriler: Ad, soyad veya unvan; T.C. kimlik numarası; doğum tarihi; uyruk; yabancılar için doğum yeri; kimlik belgesinin türü ve numarası; adres; iş ve meslek; varsa telefon ve e-posta; imza örneği. Tüzel kişilerde ticaret sicil numarası, vergi kimlik numarası, faaliyet konusu ve temsile yetkili kişinin aynı bilgileri.

            Amaç ve hukuki sebep: Bu bilgiler, 5549 sayılı Suç Gelirlerinin Aklanmasının Önlenmesi Hakkında Kanun ve Suç Gelirlerinin Aklanmasının ve Terörün Finansmanının Önlenmesine Dair Tedbirler Hakkında Yönetmelik uyarınca, kimlik tespiti gerektiren işlemlerde zorunlu olarak alınır. Hukuki sebep, 6698 sayılı Kanun md. 5/2-(a) "kanunlarda açıkça öngörülmesi" ve (ç) "veri sorumlusunun hukuki yükümlülüğünü yerine getirebilmesi için zorunlu olması"dır. Bu nedenle açık rızanız alınmaz.

            Toplama yöntemi: Bilgiler işlem sırasında, kimlik belgenizin aslı görülerek, mağaza çalışanı tarafından elektronik ortamda kaydedilir; imzanız ekranda ya da basılı formda alınır.

            Aktarım: Bilgileriniz yalnız kanunen yetkili kurum ve kuruluşlara (Mali Suçları Araştırma Kurulu, denetim elemanları ve yargı mercileri) talep hâlinde aktarılır. Mağazanın kullandığı yazılımın sağlayıcısı (KuyumSmart) bilgileri veri işleyen olarak, yalnız saklama amacıyla ve yurt içinde tutar. Bilgileriniz yurt dışına aktarılmaz.

            Saklama süresi: Kanun gereği son işlem tarihinden itibaren sekiz yıl saklanır, süre dolunca silinir ya da anonim hâle getirilir. Bu süre içinde silme talebi kanuni saklama yükümlülüğü nedeniyle karşılanamaz.

            Haklarınız: 6698 sayılı Kanun md. 11 uyarınca verilerinizin işlenip işlenmediğini öğrenme, bilgi talep etme, işlenme amacını öğrenme, aktarıldığı üçüncü kişileri bilme, eksik veya yanlış işlenmişse düzeltilmesini isteme, kanuni şartlar oluştuğunda silinmesini isteme, bu işlemlerin aktarılan kişilere bildirilmesini isteme, otomatik sistemlerle analiz sonucu aleyhinize bir sonuca itiraz etme ve kanuna aykırı işleme nedeniyle zarara uğramanız hâlinde zararın giderilmesini talep etme haklarına sahipsiniz. Başvurunuzu yazılı olarak veri sorumlusuna iletebilirsiniz.
            """;
    }
}
```

`GetPrivacyNoticeQuery`:
- Mağazanın kimliğini `InvoicingSettingsService` üzerinden `Seller`'dan okur. `IsComplete` ise
  `TenantIdentity(Title, $"{AddressLine}, {District}/{City}", Phone, Email)` kullanılır.
- Değilse `Tenant.Name`, `null`, `ContactPhone`, `ContactEmail` kullanılır.
- `PrivacyNoticeDto(PrivacyNotice.Version, PrivacyNotice.Compose(tenant))` döner.
- `ITenantScoped` ve `ICacheableQuery` değildir; metin kısa ve nadiren istenir.

- [ ] **Step 4: The identity read**

`GetCounterpartyIdentityQuery(int CounterpartyId) : IQuery<CounterpartyIdentityDto>, ITenantScoped`:
- `EnsureVisibleAsync` ile görünürlüğü denetler.
- Kartı ve son tespitin `VerifiedAt`'ini okur, DTO'yu kurar.

`IdentitySnapshot.cs`:
- `sealed record IdentitySnapshot(CounterpartyType Type, string FullName, string? NationalId, string? TaxNumber, string? TaxOffice, string? Address, string? City, string? PhoneNumber, string? TradeRegistryNumber, string? ActivitySubject, IdentityDetails Identity, RepresentativeIdentity Representative)`
- `static string Of(Counterparty card)` → `JsonSerializer.Serialize(...)` (web varsayılanları).

- [ ] **Step 5: The command**

`RecordIdentityVerificationCommandValidator`:
- Biçim kuralları: uzunluklar kart yapılandırmasıyla aynı. `Type` `IsInEnum`.
- `Details.DocumentType` dolu ise `IsInEnum`.
- `Details.BirthDate`, dolu ise bugünden önce olmalı.
- `OriginalDocumentSeen` `Equal(true)`, mesaj anahtarı `Identification.Validation.OriginalNotSeen`.
- `Method` `IsInEnum`.
- `Evidence`:
  - `NotEmpty` olmalı.
  - `Must(BeEvidenceOfItsType)` → `Identification.Validation.EvidenceInvalid`. Base64 çözülür (bir `data:…;base64,`
    öneki geldiyse atılır). `IdentificationOptions.MaxEvidenceBytes`'tan büyük olamaz. İlk baytlar
    `EvidenceContentType`'a uymalı: PNG `89 50 4E 47`, JPEG `FF D8 FF`, PDF `25 50 44 46`.
- `EvidenceContentType` şu üçünden biri olmalı: `image/png`, `image/jpeg`, `application/pdf`.
- `Method == SignedOnScreen` ise tür `image/png` olmalı (çizilen imza).
- `DisclosureVersion` `Equal(PrivacyNotice.Version)` → `Identification.Validation.DisclosureOutdated`.

**Tamlık doğrulayıcıda değildir.** Kart tipine bağlıdır ve handler'da `IdentityRequirements` ile denetlenir.

`RecordIdentityVerificationCommand` handler'ı.
- Kurucu: `IApplicationDbContext`, `ICurrentUser`, `TimeProvider`, `ILocalizer`, `IComplianceScreening`,
  `ILogger<…>`.

Akış:
1. Kartı `VisibleTo(currentUser)` ile izlenen olarak yükle. Yoksa `CounterpartyErrors.NotFound`.
2. `card.Type != request.Type` ise `Identification.TypeMismatch` döner (`IdentificationErrors`'a ekle):
   `Error.Conflict("Identification.TypeMismatch", "The card is not of the type the form was filled for.")`.
3. Telefonu `UpdateCounterpartyCommand` handler'ının yaptığı gibi işle: `CounterpartyPhoneNumber.TryNormalize`
   kullan, bozuk numarada `PhoneInvalid`, başka kartta varsa `PhoneAlreadyExists`. Kodu o handler'dan kopyala, ayrı
   bir yardımcıya taşı ve iki handler da onu çağırsın.
4. `identityChanged` hesapla: önceki `FullName`, `NationalId` ya da `TaxNumber`, isteğinkinden farklı mı (trim'li).
5. Alanları uygula:
   - `FullName`, `NationalId`, `TaxNumber`, `TaxOffice`, `Address`, `City`, `PhoneNumber`, `TradeRegistryNumber`,
     `ActivitySubject` trim'lenir; boşsa null olur.
   - `card.Identity = ToDetails(request.Details)`. Yabancı değilse `Nationality = "Türkiye"`, `BirthPlace` girildiyse
     korunur.
   - `card.Representative = card.Type == Corporate ? ToRepresentative(request.Representative) : new()`.
6. `IdentityRequirements.Problems(card, request.Method)` boş değilse:
   - Değişiklikleri geri almak için `context.ChangeTracker.Clear()` çağır.
   - Problemleri `Error.FieldValidation`'a çevirip döndür. Anahtar alan yoludur. Mesaj `localizer[...]`'dan gelir,
     türe göre anahtarlar:
     - `Identification.Field.Missing`
     - `Identification.Field.NotATurkishIdNumber`
     - `Identification.Field.DocumentNotAccepted`
7. Tespiti yaz:

   ```csharp
   IdentityVerification.Record(tenantId, card.Id, IdentitySnapshot.Of(card), request.Method,
       Evidence.Decode(request.Evidence), request.EvidenceContentType,
       request.DisclosureVersion, currentUser.UserId!.Value, currentUser.FullName, now)
   ```

   `Evidence.Decode` aynı klasörde küçük bir statik yardımcıdır: varsa `data:…;base64,` önekini atar ve
   `Convert.FromBase64String` döner. Doğrulayıcı da aynı yardımcıyı kullanır.

   Ardından `SaveChangesAsync`.
8. `identityChanged` ise `CardScreening`'in sessiz tarama yardımcısıyla (plan 1, `Counterparties/Common/CardScreening.cs`)
   `CardSaved` taraması yap.
9. Tespitin id'sini döndür.

Çeviriler (üç dil):

| Anahtar | tr |
|---|---|
| `Identification.Field.Missing` | Kimlik tespiti için bu alan zorunludur. |
| `Identification.Field.NotATurkishIdNumber` | Geçerli bir T.C. kimlik numarası değil. |
| `Identification.Field.DocumentNotAccepted` | Bu belge türü kabul edilmez: T.C. vatandaşı için nüfus cüzdanı, sürücü belgesi ya da pasaport; yabancı için pasaport ya da ikamet belgesi. |
| `Identification.Validation.OriginalNotSeen` | Kimlik belgesinin aslını gördüğünüzü onaylayın. |
| `Identification.Validation.EvidenceInvalid` | İmza ya da form fotoğrafı okunamadı. PNG, JPEG ya da PDF olmalı ve 5 MB'ı geçmemeli. |
| `Identification.Validation.DisclosureOutdated` | Aydınlatma metni güncellendi. Pencereyi kapatıp yeniden açın. |
| `Identification.TypeMismatch` | Kart türü formla uyuşmuyor. Pencereyi kapatıp yeniden açın. |

İngilizce ve Almanca karşılıklarını aynı anlamla yaz.

`src/backend/Api/Endpoints/Identification.cs`:

```csharp
using KuyumSmart.Application.Compliance.Identification;
using KuyumSmart.Application.Compliance.Identification.GetCounterpartyIdentity;
using KuyumSmart.Application.Compliance.Identification.GetPrivacyNotice;
using KuyumSmart.Application.Compliance.Identification.RecordIdentityVerification;

namespace KuyumSmart.Api.Endpoints;

/// <summary>Identification at the counter (kimlik tespiti): the privacy notice, a card's identity, and recording a verification.</summary>
public sealed class Identification : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var counter = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.AnyTenantRolePolicy);

        counter.MapGet(GetPrivacyNotice, "privacy-notice").Produces<PrivacyNoticeDto>(StatusCodes.Status200OK);

        counter
            .MapGet(GetCounterpartyIdentity, "counterparties/{counterpartyId:int}")
            .Produces<CounterpartyIdentityDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        counter
            .MapPost(RecordIdentityVerification, "verifications")
            .Produces<int>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    /// <summary>Get the privacy notice shown at identification</summary>
    internal static async Task<IResult> GetPrivacyNotice(ISender sender) =>
        (await sender.Send(new GetPrivacyNoticeQuery())).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Get a card's identity for identification</summary>
    internal static async Task<IResult> GetCounterpartyIdentity(int counterpartyId, ISender sender) =>
        (await sender.Send(new GetCounterpartyIdentityQuery(counterpartyId))).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Record an identification at the counter</summary>
    internal static async Task<IResult> RecordIdentityVerification(RecordIdentityVerificationCommand command, ISender sender) =>
        (await sender.Send(command)).Match(id => Results.Created($"/api/Identification/verifications/{id}", id), CustomResults.Problem);
}
```

- [ ] **Step 6: Run** — `FullyQualifiedName~Compliance` ve `FullyQualifiedName~Common` PASS.
- [ ] **Step 7: Commit** (izin varsa) — `feat(compliance): record an identification at the counter, with its notice and its signed evidence`

---

### Task B6: Fişe ve cari harekete bağla

**Files:**
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs`
- Modify: `src/backend/Application/CurrentAccounts/PostEntry/PostCurrentAccountEntryCommand.cs`
- Modify: bu iki handler'ı kuran testler (B'nin araştırmasındaki liste: `CompleteSaleTransactionTests`,
  `CompleteSaleRateTests`, `CompleteSaleMixedKindsTests`, `StoreKasaTests`, `StockPurchaseTests`,
  `SupplierCardVisibilityTests`)
- Test: `src/backend/Tests/Compliance/IdentificationWiringTests.cs`

**Interfaces:**
- Komutlara iki alan eklenir:
  - `CompleteSaleDocumentCommand`: sona `int? IdentityVerificationId = null, LinkedAnswer? LinkedAnswer = null`
  - `PostCurrentAccountEntryCommand`: sona `int? IdentityVerificationId = null, LinkedAnswer? LinkedAnswer = null`
  - Varsayılan değerler sona eklenebilmek içindir, istemci her zaman gönderir.
- Handler kurucularına `LiraValuation liraValuation`, `IdentificationGate identification` eklenir.

- [ ] **Step 1: Failing tests** — `IdentificationWiringTests` (SQL). Satış kurulumunu `CompleteSaleTransactionTests`'ten,
      cari kurulumunu `StoreKasaTests`'ten kopyala. Bir ürünü ya da nakit satırını eşik üstüne çıkar.

```csharp
    [RequiresDockerFact] public async Task ALargeFis_WithoutAVerification_IsRefused_AndNothingIsWritten()
    // 400_000 TRY fiş, müşterili → Identification.Required; SaleDocuments sayısı ve kasa hareketleri değişmedi.

    [RequiresDockerFact] public async Task ALargeFis_WithAVerification_IsWritten_AndUsesItUp()
    // tespit kaydet → fiş geçer; SaleDocument.IdentityVerificationId = id, IdentificationAmountTry 400_000, Side Gave,
    // IdentificationThresholdTry 370_000; tespit.SaleDocumentId = fiş id. Aynı tespitle ikinci fiş → VerificationUnusable.

    [RequiresDockerFact] public async Task ARefusedAttempt_DoesNotUseUpTheVerification()
    // tespit + fiyat politikasının reddedeceği bir fiş (CompleteSaleTransactionTests'te zarara satış örneği var) → hata;
    // tespit.SaleDocumentId null; düzeltilmiş fişle aynı tespit kullanılabilir.

    [RequiresDockerFact] public async Task ASmallFis_RecordsItsLiraValue()
    // 50_000 fiş → geçer, IdentificationAmountTry 50_000, IdentityVerificationId null.

    [RequiresDockerFact] public async Task ALargeFisWithoutACustomer_IsRefused()
    // tam ödenmiş 400_000 fiş, CounterpartyId null → Identification.CustomerRequired.

    [RequiresDockerFact] public async Task ADollarFis_WithoutAConversionRate_IsRefused()
    // Currency USD, stub conversion null → Identification.RateUnavailable; fiş yazılmadı.

    [RequiresDockerFact] public async Task ALargeCollection_WithoutAVerification_IsRefused()
    // 400_000 TRY Collection → Identification.Required; entry yok.

    [RequiresDockerFact] public async Task ALargeCollection_WithAVerification_IsPosted_AndStamped()

    [RequiresDockerFact] public async Task ACorrection_IsNeverAskedForIdentity()
    // Adjustment 900_000 → geçer, IdentificationAmountTry null.

    [RequiresDockerFact] public async Task APaymentToAWholesaler_IsNeverAskedForIdentity()
    // kart Role = Wholesaler, Payment 900_000 → geçer; entry'de IdentificationAmountTry dolu, IdentityVerificationId null.
```

- [ ] **Step 2: Run to verify failure.**

- [ ] **Step 3: Wire the fiş**

`CompleteSaleDocumentCommand`'a iki alan ekle (yukarıda).

`Handle`'da, screening bloğundan sonra ve rates `Declare` döngüsünden önce:

```csharp
        // The fiş's lira factor, read once and outside the transaction: under the rate lock, so it is the rate the
        // basket was priced at. A foreign-currency fiş without one cannot be judged against a threshold set in lira.
        var liraFactor = await liraValuation.FactorAsync(request.Currency, cancellationToken);
        if (liraFactor is null)
            return Result.Failure<int>(ComplianceErrors.RateUnavailable);
```

`WriteAsync`'te `var totals = SaleTotals.Of(items, tenders);` ve `CounterpartyRequiredForCredit` kontrolünden
**sonra**, `ResolveResidual`'dan önce:

```csharp
        // Identification (Tedbirler Yön. md. 5/1-b, 5/2, 22): judged on the built lines, before anything is written.
        var (amountTry, side) = LiraValuation.OfFis(totals.ItemsTotal, tenders.Select(t => (t.LineAmount, t.ChargedAmount)), liraFactor);
        var identified = await identification.CheckAsync(
            new IdentificationRequest(
                currentUser.TenantId!.Value,
                request.CounterpartyId,
                IdentifiedSource.Fis,
                side,
                amountTry,
                occurredAt,
                request.IdentityVerificationId,
                request.LinkedAnswer
            ),
            cancellationToken
        );
        if (identified.IsFailure)
            return Result.Failure<SaleWriteResult>(identified.Error);
```

Notlar:
- `liraFactor`'ı `WriteAsync`'e parametre olarak geçir; `WriteDrawerAsync`'in çağrısını güncelle.
- `SaleDocument.Complete(...)` çağrısına `identified.Value.Stamp`'i geçir.
- İlk `SaveChangesAsync`'ten (belgeye id verildikten) sonra şunu yaz:

```csharp
        identified.Value.Verification?.MarkUsedBySale(document.Id);
```

Son `SaveChangesAsync` bunu da yazar. İşlem reddedilirse (fiyat politikası) geri alınır ve tespit kullanılmamış kalır.

- [ ] **Step 4: Wire the account entry**

`PostCurrentAccountEntryCommand`'a iki alan ekle. Handler'da screening bloğundan sonra, yalnız `Collection` ve
`Payment` için:

```csharp
        decimal? amountTry = null;
        if (request.EntryType is CurrentAccountEntryType.Collection or CurrentAccountEntryType.Payment)
        {
            amountTry = await liraValuation.OfEntryAsync(request.Unit, request.Amount, cancellationToken);
            if (amountTry is null)
                return Result.Failure<int>(ComplianceErrors.RateUnavailable);
        }
```

`WriteAsync`'e `amountTry`'yi geçir. Orada entry oluşturulduktan sonra, kaydetmeden önce:

```csharp
        if (amountTry is { } lira)
        {
            var identified = await identification.CheckAsync(
                new IdentificationRequest(
                    currentUser.TenantId!.Value,
                    request.CounterpartyId,
                    IdentifiedSource.CurrentAccountEntry,
                    request.EntryType == CurrentAccountEntryType.Collection ? TransactionSide.Received : TransactionSide.Gave,
                    lira,
                    occurredAt,
                    request.IdentityVerificationId,
                    request.LinkedAnswer
                ),
                ct
            );
            if (identified.IsFailure)
                return Result.Failure<int>(identified.Error);
            entry.StampIdentification(identified.Value.Stamp);
            // after the save that gives the entry its id:
            // identified.Value.Verification?.MarkUsedByEntry(entry.Id); then save again (same transaction)
        }
```

Kayıt sırasını dosyadaki mevcut `SaveChangesAsync` noktalarına göre yerleştir. Entry'nin id'si ilk kayıttan sonra
gelir. `MarkUsedByEntry` ondan sonra çağrılır, ikinci kayıt aynı işlemin içindedir.

- [ ] **Step 5: Update the existing tests** — kurucu çağrılarına şunları ekle:
  - `new LiraValuation(<testin exchange-rate stub'ı>)`
  - `new IdentificationGate(db, <clock>, Options.Create(new IdentificationOptions()))`
  - Mevcut testlerin fişleri eşik altındadır, davranışları değişmez.
  - Döviz fişi kesen bir test varsa stub'ına `pairs` ver.

- [ ] **Step 6: Run** — `FullyQualifiedName~Compliance`, `~Sales`, `~Vaults`, `~StockPurchases`, `~Counterparties` PASS.
- [ ] **Step 7: Commit** (izin varsa) — `feat(compliance): a large fiş or collection waits for the customer's identification`

---

### Task B7: Backend bütün doğrulama

- [ ] `dotnet build src/backend/Api --artifacts-path <alt>` → 0 hata.
- [ ] Docker açık → `dotnet test src/backend/Tests --artifacts-path <alt>` → yeşil; skipped yalnız 7 PayFlex.
- [ ] `has-pending-model-changes` → "No changes".
- [ ] `git status` → yalnız bu planın dosyaları.

---

### Task 8: API istemcisini üret

Plan 1 Görev 12'nin tarifi, değişmeden. Beklenen yeni dosyalar:
- `core/api/identification/identification.service.ts`
- Modeller: `PrivacyNoticeDto`, `CounterpartyIdentityDto`, `IdentityDetailsDto`, `RepresentativeDto`,
  `RecordIdentityVerificationCommand`, `IdentityDocumentType`, `IdentificationMethod`, `LinkedAnswer`, `IdentificationReason`,
  `IdentifiedSource`, `IdentificationDemand` (ya da Orval'ın uzantı için verdiği ad)

Değişenler:
- `CompleteSaleDocumentCommand` ve `PostCurrentAccountEntryCommand`: yeni iki alan
- `HttpValidationProblemDetails`: `identification`

Ardından kullanıcıya hemen söyle: "5122 yeniden başlatılmalı. Başlatınca `AddIdentityVerification` KuyumSmartTest'e
uygulanır."

---

### Task F1: Ortak parçalar — kodlar, imza alanı, bağlantılı işlem sorusu, kimlik penceresi

**Files:**
- Create: `src/angular/src/app/shared/compliance/identification.ts` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/signature-pad/signature-pad.ts` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/evidence-photo/evidence-photo.ts` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/turkish-id.ts` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/linked-question-dialog/linked-question-dialog.ts` + `.html` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/identity-dialog/identity-dialog.ts` + `.html` + `.spec.ts`
- Create: `src/angular/src/app/shared/compliance/identity-dialog/identity-form-print.ts` + `.spec.ts`
- Modify: i18n dosyaları

Bunlar `shared/compliance/`'ta durur: üç tüketicisi var (kasa, hızlı satış, cari tahsilat). `@shared/ui` barrel'ına
**konmaz**; dosya yoluyla içe alınır.

**Interfaces:**
- `identification.ts`:
  - `IDENTIFICATION_REQUIRED = 'Identification.Required'`
  - `IDENTIFICATION_LINKED = 'Identification.LinkedQuestion'`
  - `IDENTIFICATION_UNUSABLE = 'Identification.VerificationUnusable'`
  - `type IdentificationAsk = { kind: 'identify' | 'linked'; demand: NonNullable<HttpValidationProblemDetails['identification']> }`
  - `identificationAsk(error: unknown): IdentificationAsk | null`. `Required` ve `Unusable` → `'identify'`,
    `LinkedQuestion` → `'linked'`.
  - `interface SealExtras { customerId: number | null; identityVerificationId: number | null; linkedAnswer: LinkedAnswer | null }`
  - `NO_EXTRAS: SealExtras`
- `app-signature-pad`: `value = model<string | null>(null)`, PNG data URL olarak.
- `app-evidence-photo`: `value = model<Evidence | null>(null)`, `interface Evidence { readonly data: string; readonly contentType: string }`.
  - `data` base64'tür, öneksiz.
  - Fotoğraf kamerayla çekilir ya da dosyadan seçilir. Resim istemcide küçültülür; PDF olduğu gibi geçer.
- `app-linked-question-dialog`:
  - girdiler: `visible` (model), `demand`, `busy`
  - çıktı: `answered: output<LinkedAnswer>()`
- `app-identity-dialog`:
  - girdiler: `visible` (model), `counterpartyId: input.required<number>()`, `demand` (gösterim için)
  - çıktı: `recorded: output<number>()`. Tespitin id'sini taşır.
- `printIdentityForm(doc: Document, model, notice: string, tenantName: string): void`

- [ ] **Step 1: `identification.ts` — failing spec, then code**

```ts
import { apiProblem } from '@core/interceptors/error/http-utils';
import type { HttpValidationProblemDetails, LinkedAnswer } from '@core/api/models';

export const IDENTIFICATION_REQUIRED = 'Identification.Required';
export const IDENTIFICATION_LINKED = 'Identification.LinkedQuestion';
export const IDENTIFICATION_UNUSABLE = 'Identification.VerificationUnusable';

export type IdentificationDemand = NonNullable<HttpValidationProblemDetails['identification']>;

/** What the counter must do next: take the customer's identity, or ask whether earlier transactions are linked. */
export interface IdentificationAsk {
  readonly kind: 'identify' | 'linked';
  readonly demand: IdentificationDemand;
}

export function identificationAsk(error: unknown): IdentificationAsk | null {
  const problem = apiProblem(error);
  if (!problem?.identification) return null;
  if (problem.code === IDENTIFICATION_LINKED) return { kind: 'linked', demand: problem.identification };
  if (problem.code === IDENTIFICATION_REQUIRED || problem.code === IDENTIFICATION_UNUSABLE)
    return { kind: 'identify', demand: problem.identification };
  return null;
}

/**
 * What a resent command carries after the counter answered: the verification taken and the seller's
 * linked answer — for one customer. Picking another customer drops them (a verification is that card's).
 */
export interface SealExtras {
  readonly customerId: number | null;
  readonly identityVerificationId: number | null;
  readonly linkedAnswer: LinkedAnswer | null;
}

export const NO_EXTRAS: SealExtras = { customerId: null, identityVerificationId: null, linkedAnswer: null };

/** The extras that still hold for `customerId` — none, once the customer changed. */
export function extrasFor(extras: SealExtras, customerId: number | null): SealExtras {
  return extras.customerId === customerId ? extras : NO_EXTRAS;
}
```

Spec örnekleri:
- 409 `Identification.Required` + `identification` → `kind 'identify'`
- `LinkedQuestion` → `'linked'`
- `Approval.Required` → null
- `identification`'sız 409 → null
- `extrasFor`, başka müşteri için `NO_EXTRAS` döner

- [ ] **Step 2: Signature pad — failing spec, then component**

Spec: jsdom'da canvas 2D bağlamı yoktur. `HTMLCanvasElement.prototype.getContext`'i `vi.fn()` ile, bir sahte bağlam
döndürecek şekilde ez; `toDataURL`'i de `'data:image/png;base64,AAA'` döndürecek şekilde ez. Testler:
- "emits the drawing as a PNG data URL when a stroke ends": `pointerdown`, `pointermove`, `pointerup` gönder →
  `value()` data URL olur.
- "clears back to null": temizle düğmesi → `value()` null olur.

```ts
import { afterNextRender, Component, ElementRef, inject, model, viewChild } from '@angular/core';
import { injectT } from '@core/i18n';
import { Button } from 'primeng/button';

/**
 * A signature drawn with a finger (md. 6/1 "imza örneği"). The value is the drawing as a PNG data URL,
 * or null while nothing is drawn. Sized to its box; `touch-none` keeps the page from scrolling under the
 * finger on a phone.
 */
@Component({
  selector: 'app-signature-pad',
  imports: [Button],
  template: `
    <div class="flex flex-col gap-2">
      <canvas
        #canvas
        class="h-40 w-full touch-none rounded-border border border-surface bg-white"
        [attr.aria-label]="t('identification.signature.pad')"
        (pointerdown)="start($event)"
        (pointermove)="draw($event)"
        (pointerup)="end()"
        (pointercancel)="end()"
      ></canvas>
      <p-button
        type="button"
        severity="secondary"
        size="small"
        icon="pi pi-eraser"
        [label]="t('identification.signature.clear')"
        (onClick)="clear()"
      />
    </div>
  `,
})
export class SignaturePad {
  protected readonly t = injectT();
  readonly value = model<string | null>(null);

  private readonly canvas = viewChild.required<ElementRef<HTMLCanvasElement>>('canvas');
  private drawing = false;
  private drawn = false;

  constructor() {
    afterNextRender(() => this.fit());
  }

  private get context(): CanvasRenderingContext2D | null {
    return this.canvas().nativeElement.getContext('2d');
  }

  /** Backs the canvas with device pixels, so the stroke is sharp on a phone. */
  private fit(): void {
    const canvas = this.canvas().nativeElement;
    const ratio = globalThis.devicePixelRatio || 1;
    canvas.width = canvas.clientWidth * ratio;
    canvas.height = canvas.clientHeight * ratio;
    const context = this.context;
    if (!context) return;
    context.scale(ratio, ratio);
    context.lineWidth = 2;
    context.lineCap = 'round';
    context.lineJoin = 'round';
    context.strokeStyle = '#000';
  }

  protected start(event: PointerEvent): void {
    const context = this.context;
    if (!context) return;
    this.canvas().nativeElement.setPointerCapture?.(event.pointerId);
    this.drawing = true;
    context.beginPath();
    context.moveTo(event.offsetX, event.offsetY);
  }

  protected draw(event: PointerEvent): void {
    const context = this.context;
    if (!this.drawing || !context) return;
    context.lineTo(event.offsetX, event.offsetY);
    context.stroke();
    this.drawn = true;
  }

  protected end(): void {
    if (!this.drawing) return;
    this.drawing = false;
    if (this.drawn) this.value.set(this.canvas().nativeElement.toDataURL('image/png'));
  }

  protected clear(): void {
    const canvas = this.canvas().nativeElement;
    this.context?.clearRect(0, 0, canvas.width, canvas.height);
    this.drawn = false;
    this.value.set(null);
  }
}
```

İmza beyaz zemin üstüne siyah çizilir. Koyu temada bile `bg-white` kalır, çünkü bu bir belgedir.

- [ ] **Step 3: Linked-question dialog**

`app-below-cost-dialog`'u şablon al (`shared/pricing/below-cost-dialog`). Pencere:
- Soruyu yazar.
- Önceki işlemleri listeler: tarih, fiş numarası (varsa), TL tutarı.
- Şimdiki işlemin tutarını ve eşiği yazar.
- İki düğme: "Bağlantılı değil" (secondary) ve "Bağlantılı" (primary).

`AppDialog`'un tek bir `submitAction`'ı vardır. İkinci düğme için `#dialogFooter` şablonunu kullan
(`AppDialog` bunu destekler).

```ts
import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, input, model, output } from '@angular/core';
import type { LinkedAnswer } from '@core/api/models';
import { injectT } from '@core/i18n';
import { AppDialog } from '@shared/ui';
import { Button } from 'primeng/button';
import type { IdentificationDemand } from '../identification';

/** "Are these transactions linked?" (MASAK SSS 44). The law sets no window; the seller answers, and the answer is kept. */
@Component({
  selector: 'app-linked-question-dialog',
  imports: [AppDialog, Button, CurrencyPipe, DatePipe],
  templateUrl: './linked-question-dialog.html',
})
export class LinkedQuestionDialog {
  protected readonly t = injectT();
  readonly visible = model<boolean>(false);
  readonly demand = input.required<IdentificationDemand>();
  readonly busy = input(false);
  readonly answered = output<LinkedAnswer>();

  protected answer(answer: LinkedAnswer): void {
    if (!this.busy()) this.answered.emit(answer);
  }
}
```

```html
<app-dialog [visible]="visible()" (visibleChange)="visible.set($event)" [title]="t('identification.linked.title')"
            icon="pi-link" width="max-w-md" [busy]="busy()">
  <div class="flex flex-col gap-3 pt-1 text-sm">
    <p>{{ t('identification.linked.question', { threshold: (demand().thresholdTry | currency: 'TRY' : 'symbol' : '1.0-0') }) }}</p>
    <ul class="flex flex-col gap-1">
      @for (row of demand().linked; track row.source + row.id) {
        <li class="flex justify-between gap-2 rounded-border border border-surface px-3 py-2">
          <span>{{ row.occurredAt | date: 'dd.MM.yyyy HH:mm' }} @if (row.number) { · {{ row.number }} }</span>
          <span class="font-medium tabular-nums">{{ row.amountTry | currency: 'TRY' : 'symbol' : '1.2-2' }}</span>
        </li>
      }
      <li class="flex justify-between gap-2 px-3 py-2 font-medium">
        <span>{{ t('identification.linked.thisOne') }}</span>
        <span class="tabular-nums">{{ demand().amountTry | currency: 'TRY' : 'symbol' : '1.2-2' }}</span>
      </li>
    </ul>
    <p class="text-muted-color">{{ t('identification.linked.help') }}</p>
  </div>
  <ng-template #dialogFooter>
    <div class="flex w-full flex-col-reverse gap-2 sm:flex-row sm:justify-end">
      <p-button severity="secondary" [label]="t('identification.linked.notLinked')" [disabled]="busy()" (onClick)="answer('NotLinked')" />
      <p-button [label]="t('identification.linked.linked')" icon="pi pi-id-card" [loading]="busy()" (onClick)="answer('Linked')" />
    </div>
  </ng-template>
</app-dialog>
```

Para biçimi için uygulamanın kendi para borusu varsa (`SettlementPipe` gibi) `CurrencyPipe` yerine onu kullan:
`below-cost-dialog.html`'e bak.

- [ ] **Step 4: Identity dialog**

**Model:**
- Kişi alanları ve şirket alanları.
- `originalSeen: boolean`
- `method: IdentificationMethod`. Varsayılan `'PrefilledFormSigned'`; her mağazada çalışır, bir yazıcı yeter.
- `evidence: Evidence | null` — imza ya da form fotoğrafı.

**Kaynaklar:**
- `rxResource` ile `getCounterpartyIdentity(counterpartyId)` (`suppressErrors()` + `app-load-error`).
- `getPrivacyNotice()`.
- Model, okunan kimlikle doldurulan bir `linkedSignal`'dir (`counterparty-form-dialog`'daki desen).

**Şema** (Signal Forms):
- `requiredWhenTouched`, alanın ekranda görünür olduğu koşullarda kullanılır.
  - **`HandwrittenForm`'da** yalnız ad ve TC istenir (şirkette unvan ve VKN, yabancıda yalnız ad). Diğer kutular hiç
    gösterilmez.
  - **Diğer iki yolda** zorunlu alanlar:
    - Kişi: ad, TC (yabancı değilse), doğum tarihi, belge türü, belge no, adres, meslek. Yabancıysa uyruk ve doğum yeri.
    - Şirket: unvan, VKN, vergi dairesi, sicil no, faaliyet konusu, adres, telefon ve temsilcinin kişi alanları.
  - Koşullu zorunluluk için `requiredWhen(path, () => cond, 'required')` kullan (`collection-dialog`'daki kullanım).
- TC için `pattern(path.nationalId, /^[0-9]{11}$/)` ve bir `validate` ile istemci tarafı TCKN denetimi:
  `shared/compliance/turkish-id.ts`'te `isValidTurkishId(s)`, backend'deki algoritmanın aynısı, kendi spec'iyle.
- `originalSeen`, `true` olmalı: `validate(path.originalSeen, ({ value }) => value() ? undefined : { kind: 'originalNotSeen' })`.
- `evidence` her yolda dolu olmalı: `validate(path.evidence, …)`, kind `evidenceMissing`.

**Gönderim:**

```ts
const sent = await submitForBody(field, (o) => this.api.recordIdentityVerification(command, o));
if (sent.failure) return sent.failure;
this.recorded.emit(sent.body);
this.visible.set(false);
```

`command`, modelden kurulur:
- `method`
- `evidence`: `evidence.data`, `evidenceContentType`: `evidence.contentType`
- `HandwrittenForm`'da `details` ve `representative` boş gönderilir; yalnız ad ve TC/VKN dolu.
- `disclosureVersion`: okunan metnin `version`'ı
- `type`: okunan kimliğin tipi

Sunucunun alan hataları `submitForBody` ile kutulara iner. Yollar `details.birthDate`,
`representative.details.documentNumber` gibidir; şema alan adları bunlarla **aynı** olmalı.

**Şablon** (375 px önce, tek sütun; `sm:` iki sütun):
1. Başlık bandı: "{{tutar}} — {{eşik}} TL ve üzeri işlemde kimlik bilgileri alınır." `demand` girdisinden.
2. **Yöntem** — en üstte bir `p-selectbutton`: "Dolu form" / "Boş form" / "Ekranda imza". Altındaki bölümler seçime
   göre değişir.
3. Kişi ya da şirket bölümleri. `HandwrittenForm`'da yalnız ad ve TC/VKN kutuları görünür. Belge türü `p-select`,
   doğum tarihi `p-datepicker`.
   - "Yabancı uyruklu" bir `p-toggleswitch`'tir. Açılınca TC kutusu gizlenir, uyruk ve doğum yeri görünür. Belge
     türü seçenekleri değişir: yabancı için pasaport ve ikamet belgesi, vatandaş için kimlik kartı, sürücü belgesi
     ve pasaport.
4. "Aydınlatma metni" — `p-panel [toggleable]="true" [collapsed]="true"`. İçinde metin `whitespace-pre-line`.
5. **İmza ve kanıt**, yönteme göre:
   - **Dolu form:** "Formu yazdır" düğmesi formu **girilen bilgilerle** basar (`printIdentityForm`, dolu satırlarla).
     Müşteri imzalar; `<app-evidence-photo>` ile fotoğrafı çekilir.
   - **Boş form:** "Boş formu yazdır" düğmesi aynı formu **boş satırlarla** basar; müşteri elle doldurur ve imzalar.
     Fotoğrafı `<app-evidence-photo>` ile çekilir.
   - **Ekranda imza:** `<app-signature-pad>`. Değeri modele `(valueChange)` ile yazılır:
     `{ data: dataUrl'nin base64 kısmı, contentType: 'image/png' }`.
   - Kanıt bileşenleri Signal Forms dışında kontrollerdir; değerleri modele `(valueChange)` ile yazılır.
6. "Kimliğin aslını gördüm, bilgiler doğru ve eksiksiz" — `p-checkbox` (`originalSeen`).
7. Kök `<app-field-error [field]="identityForm" />`.
8. Pencere alt çubuğu: `AppDialog`'un `submitFor="identityForm"`'u. Birincil düğme "Kaydet ve devam et".

Yükseklik telefonda ekranı aşar. `AppDialog`'un `height` girdisi ve iç kaydırma ile alt çubuk görünür kalmalı.
375×667'de doğrula.

**Yazdırma** (`identity-form-print.ts`):

```ts
/**
 * Prints the identification form — the fields, the notice and a signature line — in a window of its own,
 * so the app's print stylesheet (which prints the fiş) is not involved. Every value is escaped.
 */
export function printIdentityForm(doc: Document, rows: readonly (readonly [string, string])[], notice: string, title: string): void {
  const win = doc.defaultView?.open('', '_blank');
  if (!win) return;
  const escape = (s: string) =>
    s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
  win.document.write(`<!doctype html><html lang="tr"><head><meta charset="utf-8"><title>${escape(title)}</title>
<style>body{font:12pt system-ui,sans-serif;margin:14mm}h1{font-size:14pt}table{border-collapse:collapse;width:100%}
td{border:1px solid #000;padding:4px 6px;vertical-align:top}td:first-child{width:35%}pre{white-space:pre-wrap;font:9pt system-ui,sans-serif}
.sign{margin-top:16mm;display:flex;justify-content:space-between}.sign div{width:45%;border-top:1px solid #000;padding-top:4px}</style>
</head><body><h1>${escape(title)}</h1><table>${rows.map(([k, v]) => `<tr><td>${escape(k)}</td><td>${escape(v)}</td></tr>`).join('')}</table>
<pre>${escape(notice)}</pre><div class="sign"><div>Tarih</div><div>İmza</div></div></body></html>`);
  win.document.close();
  win.focus();
  win.print();
}
```

Boş form için aynı fonksiyon, değerleri boş dizgi olan satırlarla çağrılır. Satırların yüksekliği el yazısına yer
bırakmalı: stile `td{height:9mm}` ekle.

Spec: `doc.defaultView.open`'ı sahte bir pencereyle ez. Yazılan HTML'de `<script>` gibi bir değerin kaçışlı
(`&lt;script&gt;`) olduğunu ve `print`'in çağrıldığını doğrula.

**Kanıt fotoğrafı** (`evidence-photo.ts`):

```ts
import { DOCUMENT } from '@angular/common';
import { Component, inject, model, signal } from '@angular/core';
import { injectT } from '@core/i18n';
import { Button } from 'primeng/button';

/** A photo of the signed form, or a scanned PDF of it, as base64 without the data-URL prefix. */
export interface Evidence {
  readonly data: string;
  readonly contentType: string;
}

const MAX_SIDE = 2000;
const MAX_BYTES = 5_000_000;

/**
 * Takes the signed form's photo with the phone's camera (or a file / scanned PDF). A photo is scaled down
 * to 2000 px on its long side as a JPEG — a phone photo is several megabytes and the form stays legible
 * at this size; a PDF is passed as it is, up to 5 MB.
 */
@Component({
  selector: 'app-evidence-photo',
  imports: [Button],
  template: `
    <div class="flex flex-col gap-2">
      <input #file type="file" accept="image/*,application/pdf" capture="environment" class="hidden" (change)="pick(file)" />
      <p-button type="button" icon="pi pi-camera" severity="secondary"
                [label]="t(value() ? 'identification.evidence.retake' : 'identification.evidence.take')" (onClick)="file.click()" />
      @if (value(); as v) {
        @if (v.contentType === 'application/pdf') {
          <span class="text-sm"><i class="pi pi-file-pdf"></i> {{ t('identification.evidence.pdf') }}</span>
        } @else {
          <img [src]="'data:' + v.contentType + ';base64,' + v.data" class="max-h-48 w-auto rounded-border border border-surface" alt="" />
        }
      }
      @if (error(); as key) { <small class="text-error">{{ t(key) }}</small> }
    </div>
  `,
})
export class EvidencePhoto {
  private readonly document = inject(DOCUMENT);
  protected readonly t = injectT();
  readonly value = model<Evidence | null>(null);
  protected readonly error = signal<string | null>(null);

  protected async pick(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.error.set(null);
    try {
      this.value.set(file.type === 'application/pdf' ? await asIs(file) : await scaled(this.document, file));
    } catch {
      this.error.set('identification.evidence.unreadable');
    }
  }
}

async function asIs(file: File): Promise<Evidence> {
  if (file.size > MAX_BYTES) throw new Error('too large');
  return { data: await base64Of(file), contentType: 'application/pdf' };
}

async function scaled(doc: Document, file: File): Promise<Evidence> {
  const bitmap = await createImageBitmap(file);
  const ratio = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
  const canvas = doc.createElement('canvas');
  canvas.width = Math.round(bitmap.width * ratio);
  canvas.height = Math.round(bitmap.height * ratio);
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  const blob = await new Promise<Blob>((resolve, reject) =>
    canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('encode'))), 'image/jpeg', 0.85),
  );
  return { data: await base64Of(blob), contentType: 'image/jpeg' };
}

function base64Of(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}
```

Spec:
- `createImageBitmap` ve `HTMLCanvasElement.prototype.toBlob`'u ez; "scales a photo to a JPEG and emits it" testi.
- "passes a PDF as it is".
- "refuses a PDF over 5 MB": hata anahtarı görünür, değer null kalır.

**TCKN denetimi** (`turkish-id.ts`): `isValidTurkishId(value: string): boolean`, backend'deki `TurkishIdNumber`'ın
aynısı. Spec'i aynı örnek numaralarla yaz: `10000000146` ve `12345678950` geçerli, `12345678901` geçersiz.

**i18n** — üç dile, alfabetik:
- `identification.title`: "Kimlik tespiti"
- `identification.banner`: "{{amount}} — {{threshold}} ve üzeri işlemde müşterinin kimlik bilgileri ve imzası alınır."
- `identification.foreign`: "Yabancı uyruklu"
- `identification.field.*` — her alan:
  - `fullName`, `nationalId`, `birthDate`, `nationality`, `birthPlace`, `documentType`, `documentNumber`
  - `address`, `city`, `occupation`, `phone`, `taxNumber`, `taxOffice`, `tradeRegistryNumber`, `activitySubject`
  - `representative`
- `identification.document.NationalIdCard`: "Nüfus cüzdanı / kimlik kartı"
- `identification.document.DriversLicence`: "Sürücü belgesi"
- `identification.document.Passport`: "Pasaport"
- `identification.document.ResidencePermit`: "İkamet belgesi"
- `identification.notice`: "Aydınlatma metni"
- `identification.print`: "Formu yazdır"
- `identification.printBlank`: "Boş formu yazdır"
- `identification.method.PrefilledFormSigned`: "Dolu form"
- `identification.method.HandwrittenForm`: "Boş form"
- `identification.method.SignedOnScreen`: "Ekranda imza"
- `identification.evidence.take`: "İmzalı formun fotoğrafını çek"
- `identification.evidence.retake`: "Yeniden çek"
- `identification.evidence.pdf`: "PDF eklendi"
- `identification.evidence.unreadable`: "Dosya okunamadı. Fotoğraf ya da en fazla 5 MB PDF seçin."
- `identification.originalSeen`: "Kimliğin aslını gördüm, bilgiler doğru ve eksiksiz"
- `identification.signature.pad`: "İmza alanı"
- `identification.signature.clear`: "Temizle"
- `identification.submit`: "Kaydet ve devam et"
- `identification.linked.title`: "Bağlantılı işlemler"
- `identification.linked.question`: "Bu müşterinin aşağıdaki işlemleriyle toplam {{threshold}} tutarını geçiyor. Bu işlemler bağlantılı mı?"
- `identification.linked.thisOne`: "Bu işlem"
- `identification.linked.help`: "Bağlantılı derseniz müşterinin kimlik bilgileri alınır. Bağlantılı değil derseniz cevabınız kaydedilir ve işlem devam eder."
- `identification.linked.linked`: "Bağlantılı"
- `identification.linked.notLinked`: "Bağlantılı değil"
- `validation.originalNotSeen`: "Kimlik belgesinin aslını gördüğünüzü onaylayın."
- `validation.evidenceMissing`: "İmzayı alın ya da imzalı formun fotoğrafını ekleyin."
- `validation.turkishId`: "Geçerli bir T.C. kimlik numarası girin."

`validation.*` anahtarlarının mevcut biçimine bak (`requiredWhen`'in `kind`'ı `validation.{kind}` okur). İngilizce
ve Almancayı aynı anlamla yaz.

- [ ] **Step 5: Run** — `npx ng test --watch=false --include src/app/shared/compliance` PASS; `npm run lint` temiz.
- [ ] **Step 6: Commit** (izin varsa) — `feat(compliance): the identification dialog, the signature pad and the linked-transaction question`

---

### Task F2: Kasa ve hızlı satış

**Files:**
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts` + `.html` + spec
- Modify: `src/angular/src/app/features/products/quick-sale-dialog/quick-sale-dialog.ts` + `.html` + spec

**Kasa** (`pos-screen.ts`):

1. Alanlar:

```ts
  private readonly sealExtras = signal<SealExtras>(NO_EXTRAS);
  protected readonly identificationAsk = signal<IdentificationAsk | null>(null);
```

2. `complete(acceptLoss)` komutu kurarken:

```ts
      const extras = extrasFor(this.sealExtras(), this.draft.customer()?.id ?? null);
      // … command: { …, identityVerificationId: extras.identityVerificationId, linkedAnswer: extras.linkedAnswer }
```

Başarıda `this.sealExtras.set(NO_EXTRAS); this.identificationAsk.set(null);`.

3. `catch` içinde, `isApprovalRequired` dalından sonra:

```ts
      const ask = identificationAsk(error);
      if (ask) {
        this.belowCost.set(null);
        this.identificationAsk.set(ask);
        return;
      }
```

4. Cevaplar:

```ts
  protected onLinkedAnswer(answer: LinkedAnswer): void {
    const customerId = this.draft.customer()?.id ?? null;
    this.sealExtras.update((e) => ({ ...extrasFor(e, customerId), customerId, linkedAnswer: answer }));
    const ask = this.identificationAsk();
    if (answer === 'Linked' && ask) {
      this.identificationAsk.set({ kind: 'identify', demand: ask.demand });
      return;
    }
    this.identificationAsk.set(null);
    void this.complete();
  }

  protected onIdentified(verificationId: number): void {
    const customerId = this.draft.customer()?.id ?? null;
    this.sealExtras.update((e) => ({ ...extrasFor(e, customerId), customerId, identityVerificationId: verificationId }));
    this.identificationAsk.set(null);
    void this.complete();
  }

  protected onIdentificationVisible(visible: boolean): void {
    if (!visible) this.identificationAsk.set(null);
  }
```

5. `anyDialogOpen`'a `|| this.identificationAsk() !== null` ekle; tarayıcı (scanner) susar.

6. `draft.reset()` çağrılan yerlerde `sealExtras`'ı da sıfırla.

7. Zarara satış onayından sonraki `complete(true)` `sealExtras`'ı aynen taşır. Böylece kimlik ikinci kez sorulmaz.

`pos-screen.html`, below-cost diyaloğunun yanına:

```html
@if (identificationAsk(); as ask) {
  @if (ask.kind === 'linked') {
    <app-linked-question-dialog [visible]="true" (visibleChange)="onIdentificationVisible($event)"
                                [demand]="ask.demand" [busy]="isCompleting()" (answered)="onLinkedAnswer($event)" />
  } @else if (draft.customer(); as customer) {
    <app-identity-dialog [visible]="true" (visibleChange)="onIdentificationVisible($event)"
                         [counterpartyId]="customer.id" [demand]="ask.demand" (recorded)="onIdentified($event)" />
  }
}
```

Müşteri yokken `Identification.CustomerRequired` gelir. Global toast söyler ve `needsCustomer` zaten müşteri kutusunu
vurgular. Ek kod gerekmez.

Spec (pos-screen spec'ine, mevcut `RateLock.Expired` testlerinin kurulumuyla):
- "opens the identification dialog on Identification.Required and resends with the verification": ilk
  `completeSale` 409 + `identification` döner. `onIdentified(77)`. İkinci çağrının komutunda
  `identityVerificationId: 77` vardır.
- "asks the linked question and resends 'NotLinked' without a verification".
- "keeps the verification across the below-cost question": kimlik verildi, sonra `BELOW_COST` geldi, `complete(true)`.
  Komutta hem `acceptLoss: true` hem `identityVerificationId` vardır.
- "drops the verification when the customer changes": `onIdentified(77)`, ardından müşteri değişir, `complete()`.
  Komutta `identityVerificationId: null` vardır.

**Hızlı satış** (`quick-sale-dialog.ts`): aynı mantık.
- `send(field, accepting)`'in kurduğu komuta `extrasFor(...)` alanlarını ekle.
- `submitToApi`'nin `onUnhandled`'ında `identificationAsk(error)`'ı yakala, `identificationAsk` sinyaline yaz.
- Şablona aynı iki diyaloğu ekle, `customer()` sinyaliyle.
- `onIdentified` ve `onLinkedAnswer` `void this.send(this.saleForm)` ile yeniden gönderir. Yeniden gönderimde
  `acceptLoss`, mevcut `lossAnswer` mantığıyla korunur.
- Bu dosyada henüz `isApprovalRequired` yok. Aynı dalı buraya da ekle ve onay bekleyen müşteri için bir `p-message`
  göster (kasadaki `compliance.approvalHeld` metni).

- [ ] Step 1: failing specs → Step 2: implement → Step 3: run (`--include src/app/features/pos`, `--include src/app/features/products`) → Step 4: commit (izin varsa) — `feat(pos): take the customer's identification when a fiş reaches the threshold`

---

### Task F3: Cari tahsilat/ödeme

**Files:**
- Modify: `src/angular/src/app/features/counterparties/collection-dialog/collection-dialog.ts` + `.html` + `.spec.ts`

- `sealExtras` ve `identificationAsk` sinyalleri. Müşteri sabittir (`counterpartyId` girdisi).
- Gönderimde `postEntry(..., { ...command, identityVerificationId, linkedAnswer }, o)` kullanılır. `submitToApi`'ye
  `onUnhandled` ver; içinde `identificationAsk(error)` → sinyal, `isApprovalRequired(error)` → bir `approvalHeld`
  sinyali.
- Şablonda iki diyalog, iç içe `p-dialog` olarak. `AppDialog` bunu destekler; mevcut bir iç içe kullanım varsa onu
  örnek al.
- `onIdentified` ve `onLinkedAnswer` formu yeniden gönderir: `this.entryForm().submit()` ya da `FormRoot`'un submit
  yolu. `quick-sale-dialog`'daki `send` deseninde olduğu gibi, gönderimi bir metoda çıkarıp ikisinden de onu çağır.
- Pencere kapanınca `sealExtras` sıfırlanır.

Spec: "asks for identification on a large collection and resends with the verification".

- [ ] Step 1–4 (spec → kod → çalıştır → commit (izin varsa) — `feat(counterparties): take identification for a large collection or payment`)

---

### Task F4: Sahip için — fişte "kimlik tespiti yapıldı"

**Files:**
- Modify: `src/backend/Application/Sales/Common/SaleDtos.cs` (fiş detay DTO'suna
  `IdentificationAmountTry`, `IdentityVerified` bool, `LinkedAnswer`)
- Modify: `src/angular/src/app/features/pos/sale-detail/sale-detail.html`

Fiş detayında yalnız `isTenantAdmin()` için tek bir satır gösterilir:
- **"Kimlik tespiti yapıldı"** (tespit varsa)
- **"Bağlantılı değil olarak işaretlendi"** (`LinkedAnswer == NotLinked` ise)

Kimlik bilgisinin kendisi gösterilmez; o, 4. fazın görüntüleme kaydıyla gelir. Basılı fişte görünmez:
`data-print="hide"` ya da `print:hidden`, dosyadaki desene göre.

Bu görev bir DTO değişikliği içerir. Görev 8'den **önce** yapılmalıdır. Uygularken sırayı "B6 → F4'ün backend kısmı
→ B7 → 8" olarak çalıştır; ön yüz kısmı F3'ten sonra gelir.

- [ ] Backend test: fiş detayı sorgusu tespitli fişte `IdentityVerified: true` döner.
- [ ] Ön yüz: TenantAdmin'de satır görünür, StoreStaff'ta görünmez (spec).
- [ ] Commit (izin varsa) — `feat(sales): the owner sees that a fiş was identified`

---

### Task 13: Belgeler, 375 px kontrolü, bütün doğrulama

- [ ] **Docs:** `docs/compliance/MASAK-KVKK.md`'de "Uygulama tasarımı → 1, 2, 8" bölümlerine "Uygulandı" notu yaz:
  - tablo ve alan adları, uç noktalar;
  - eşik tablosu;
  - aydınlatma metninin sürümü ve "avukata okutulacak";
  - kapsam dışı bırakılanlar: toptancı alışı, başkası adına, KNSK, kimlik görüntüsü, NFC.

  Ardından `update-reference` skill'ini çalıştır.
- [ ] **Doğrulama:** Global Constraints'teki komutlar; çıktılar rapora.
- [ ] **375×667** (hafızadaki `browser-check-new-code-recipe`; throwaway DB, yeni API 5123, `ng serve` 4300):
  - **A — StoreStaff, 400.000 TL fiş, "Dolu form":**
    1. Kasada eşik üstü fişte kimlik penceresi açılır.
    2. Eksik alanla kayıt reddedilir, hatalar kutularda görünür.
    3. "Formu yazdır" dolu formu yeni pencerede açar.
    4. Bir fotoğraf eklenir (telefonda kamera açılır); fiş tamamlanır ve fiş detayına gidilir.
  - **B — aynı müşteri, 150.000 + 150.000 + 100.000 (aynı gün):** üçüncüde "bağlantılı mı?" sorulur.
    - "Bağlantılı değil" → fiş geçer.
    - Yeni bir fişte "Bağlantılı" → kimlik penceresi açılır.
  - **C — "Boş form":**
    1. Yalnız ad ve TC kutuları görünür; "Boş formu yazdır" boş satırlı formu açar.
    2. Fotoğraf eklenince kayıt geçer.
  - **C2 — "Ekranda imza":** parmakla imza atılır, kayıt geçer.
  - **C3 — toptancı kartına 900.000 TL ödeme:** kimlik sorulmaz.
  - **D — cari tahsilat 400.000 TL:** kimlik penceresi açılır, tahsilat geçer.
  - **E — TenantAdmin:** fiş detayında "Kimlik tespiti yapıldı" satırı görünür.
  - **F — ağ sekmesi:** 409 gövdesinde (`identification`) ad, TC ya da adres yoktur; yalnız tutarlar ve fiş numaraları
    vardır.

  Her senaryonun ekran görüntüsünü al.
- [ ] Kendi açtığın süreçleri ve kapları kapat; `git status` → yalnız bu planın dosyaları.
- [ ] Kapanış raporunda dokunulan **her** dosya adıyla sayılır. Kullanıcıya şu söylenir: "Aydınlatma metni
      (`PrivacyNotice.cs`) canlıya almadan önce avukata okutulmalı."
