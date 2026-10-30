# MASAK 1/4 — Dondurma listesi taraması: uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kimliği bilinen müşteriyle yapılan her işlem, bitmeden MASAK'ın malvarlığı dondurma listesine karşı
taransın. Eşleşme varsa işlem dursun, yalnız işletme sahibi incelesin ve karar versin. Liste 30 dakikada bir
yenilensin; cari bakiyesi açık müşteriler liste her değiştiğinde yeniden taransın.

**Architecture:** Liste MASAK'ın kendi arama uç noktasından tek istekte çekilir ve platform genelinde tek bir
tabloda tutulur (`FreezeListEntry`, tenant'sız). Her değişiklik bir `FreezeListVersion` satırı doğurur.
Eşleştirme bellekteki bir indeksle yapılır (`FreezeListIndex`): kart TC/VKN'si listedeki numaralarla birebir,
kart adı yalnız ne numarası ne doğum tarihi olan liste kayıtlarıyla. Tarama tek bir arayüzün arkasındadır
(`IComplianceScreening`). Fiş kapanışı, kart kaydı ve fatura kesimi onu çağırır. Eşleşme tenant'a özel bir
`FreezeListMatch` satırıdır. Sahip onu "başka kişi" ya da "aynı kişi" diye karara bağlar. Satıcıya yalnız
nötr bir `Approval.Required` hatası gider.

**Tech Stack:** .NET 10 / C# 14 (Minimal API, MediatR, EF Core 10 named query filters, Hangfire 1.8, xUnit v2,
Testcontainers MsSql) · Angular 22 zoneless (signals, rxResource, Signal Forms, PrimeNG 22, Tailwind v4,
Transloco, Vitest) · Orval.

**Spec:** `docs/compliance/MASAK-KVKK.md` — özellikle "3. Dondurma listesi taraması" ve "Açık sorular → Kararlaştırılanlar
(12.10.2026)". Plan o belgeden türetilmiştir; çelişki görürsen belge kazanır, durup sor.

**Seri:** Bu plan dört planın ilki. Sıra bağlayıcı: 1 (bu) → 2 kimlik tespiti
(`2026-10-12-masak-2-kimlik-tespiti.md`) → 3 KNSK ve ŞİB notu (`2026-10-12-masak-3-knsk-sib.md`) → 4 saklama, güvenlik,
denetim (`2026-10-12-masak-4-saklama-guvenlik.md`). Her plan kendi başına çalışan yazılım bırakır.

## Global Constraints

- Dal `develop`, çalışma ağacı repo kökü. Yeni dal, worktree, stash yok. **Commit ve push yalnız kullanıcı açıkça
  "commit et" dediyse.** Adımlardaki "Commit" adımı bu izin yoksa atlanır, değişiklik çalışma ağacında kalır.
  İzin varsa yalnız adı yazılı yollar `git add` edilir. `git add -A` ve `git add .` yok. Mesaj İngilizce, repo
  üslubunda, sonu `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Ortak çalışma ağacında başka oturumların işi olabilir. Başlarken `git status` oku. Sana ait olmayan dosyaya
  dokunma.
- Kullanıcının backend'i 5122'de çalışıyor ve `src/backend/*/bin`'i kilitliyor. Durdurma. Derleme ve test her
  zaman `--artifacts-path src/backend/Tests/bin/<boş klasör>` ile yapılır. Kullanımdaki `alt252` (5122'nin
  derlemesi) ve başka oturumların klasörleri dokunulmazdır. `ls src/backend/Tests/bin` ile boş bir ad seç
  (örn. `altm1`) ve plan boyunca onu kullan. Aşağıda bu klasöre `<alt>` denir.
- Docker Desktop açık olmalı. `[RequiresDockerFact]` testleri Docker kapalıyken **atlanır** ve atlanan test
  geçmiş sayılmaz. Beklenen: 0 skipped (canlı PayFlex kimliği isteyen 7 `PayFlexTestEnvironmentTests` hariç).
- `src/angular/src/app/core/api/` elle düzenlenmez. Görev 12 yeniden üretir. Tarif hafızadaki
  `build-while-backend-runs` ve `shared-dev-servers-5122-4201` notlarında. Kısaca:
  - İkinci örnek **çalışma ağacından** derlenir.
  - Atılabilir bir Docker SQL kabına bağlanır.
  - `ASPNETCORE_ENVIRONMENT=Development` ile 5123'te açılır. Logda `Hosting environment: Development`
    görülmeden istek atılmaz; aksi halde Production'da **prod veritabanına** bağlanır.
  - Kazıma (scratch) bir orval config'iyle üretilir.
- **Kimlik verisi loglanmaz.**
  - TC, VKN, ad ve liste kaydı hiçbir `ILogger` çağrısına, hata mesajına ve bildirim yüküne girmez.
  - Loglara yalnız sayılar ve kimlikler yazılır (counterpartyId, matchId, versionId).
  - Doğrulayıcı mesajlarında `{PropertyValue}` kullanılmaz.
- **Satıcıya liste görünmez.**
  - Satıcının göreceği her hata kodu ve metni nötrdür: `Approval.Required` — "Bu işlem için yönetici onayı
    gerekiyor."
  - "MASAK", "liste", "dondurma", "şüpheli" kelimeleri yalnız `TenantAdmin` ve `SuperAdmin` ekranlarında geçer.
- İnceleme uçları yalnız `TenantAdmin` içindir ve **impersonation oturumunu reddeder** (`ICurrentUser.ImpersonatorId is not null`).
- Ürün metninde "mağaza", asla "dükkân". Metinler üç dilde:
  - backend: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
  - frontend: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`
  - İkisi de düz anahtarlıdır ve frontend alfabetik sıralıdır.
- Mobil önce: her yeni ekran 375×667'de doğrulanır.
- Tek sunucu varsayımı: liste yenileme ve indeks önbelleği süreç belleğinde kilitlenir. Prod tek IIS süreci,
  test sitesi de öyle.
- Geriye uyumluluk yazılmaz (hafıza: `no-legacy-compat-fresh-system`).
- Doğrulama çıtası:
  - `dotnet build src/backend/Api --artifacts-path <alt>` hatasız.
  - `dotnet test src/backend/Tests --artifacts-path <alt>` yeşil, 0 skipped (yukarıdaki 7 hariç).
  - `cd src/angular` içinde `npm run lint` yeni uyarı vermez ve `npx ng test --watch=false` yeşil.
  - `npx ng build --output-path <scratch>/ngbuild` başarılı. `wwwroot`'a yazılmaz.

## Görev sırası

B1 → B2 → B3 → B4 → B5 → B6 → B7 → B8 → B9 → B10 → B11 → 12 → F1 → F2 → F3 → F4 → 17.

- B görevleri backend'dir.
- 12 API istemcisini üretir.
- F görevleri ön yüzdür.
- 17 dokümanlar, 375 px kontrolü ve bütünün doğrulanmasıdır.

Her görev bir öncekinin bıraktığı koda göre yazıldı.

## Review Focus

- **MASAK'a ulaşılamıyor.** Fiş kapanır, en fazla `Timeout` (3 sn) beklenir. Bir dakika içindeki sonraki fişler
  hiç beklemez. Sahibe tek bir "liste güncellenemedi" bildirimi gider, okunana kadar tekrar gitmez.
  → B4'te `AFailedFetch_IsTriedAgainOnlyAfterTheFreshnessWindow`, B6'da
  `AStaleList_TellsTheOwnerOnce_AndStillLetsTheSaleThrough`.
- **MASAK bozuk ya da yarım liste döndürüyor** (boş dizi, bilinmeyen yaptırım türü, önceki sayının %80'inin altı).
  Eski liste korunur, sürüm değişmez, bu bir başarısız çekim sayılır.
  → B4'te `ASuspiciouslyShortList_IsRefused_AndTheOldOneKept` ve
  `AnUnknownSanctionType_IsRefused_AndTheOldOneKept`.
- **Aynı müşteri için iki satış aynı anda taranıyor.** İki istek de aynı eşleşmeyi açmaya çalışır. Tek satır
  oluşur, ikisi de durur, sahibe bir bildirim gider.
  → B6'da `TwoScreeningsAtOnce_OpenOneReview`.
- **Tamamla isteği iki kez gidiyor** (telefon cevabı kaybetti) ve ilki yazıldıktan sonra kart eşleşiyor. İkinci
  istek yazılmış fişin kimliğiyle cevaplanır, ret verilmez.
  → B7'de `AFisAlreadyWrittenUnderItsLock_IsAnsweredWithoutScreening`.
- **Sahip "başka kişi" dedi, sonra kartın adı ya da TC'si değişti, ya da liste kaydı güncellendi.** Yeni bir
  inceleme açılır ve satış yine durur.
  → B6'da `ARememberedFalseMatch_IsAskedAgain_WhenTheCardsNumberChanges` ve
  `…_WhenTheListEntryChanges`.

---

### Task B1: Alan modeli, EF yapılandırması, migration

**Files:**
- Create: `src/backend/Domain/Compliance/FreezeListSection.cs`
- Create: `src/backend/Domain/Compliance/FreezeListEntry.cs`
- Create: `src/backend/Domain/Compliance/FreezeListVersion.cs`
- Create: `src/backend/Domain/Compliance/FreezeListStatus.cs`
- Create: `src/backend/Domain/Compliance/ScreeningTrigger.cs`
- Create: `src/backend/Domain/Compliance/FreezeListScreening.cs`
- Create: `src/backend/Domain/Compliance/FreezeListMatchKind.cs`
- Create: `src/backend/Domain/Compliance/FreezeListMatchStatus.cs`
- Create: `src/backend/Domain/Compliance/FreezeListMatchDecision.cs`
- Create: `src/backend/Domain/Compliance/FreezeListMatch.cs`
- Create: `src/backend/Domain/Compliance/ComplianceErrors.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/FreezeListEntryConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/FreezeListVersionConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/FreezeListStatusConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/FreezeListScreeningConfiguration.cs`
- Create: `src/backend/Infrastructure/Data/Configurations/FreezeListMatchConfiguration.cs`
- Modify: `src/backend/Application/Common/Interfaces/IApplicationDbContext.cs` (DbSet'ler)
- Modify: `src/backend/Infrastructure/Data/ApplicationDbContext.cs` (DbSet'ler)
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
- Create: `src/backend/Tests/Compliance/FreezeListMatchTests.cs`
- Migration: `AddFreezeListScreening`

**Interfaces:**
- Produces:
  - `FreezeListEntry`, `FreezeListVersion`, `FreezeListStatus` (tenant'sız)
  - `FreezeListScreening`, `FreezeListMatch` (`ITenantEntity`)
  - `FreezeListMatch.Open(...)`, `FreezeListMatch.Decide(...)`, `FreezeListMatch.Holds`
  - `ComplianceErrors.ApprovalRequired | MatchNotFound(int) | MatchAlreadyDecided | NotWhileImpersonating`
  - DbSet adları: `FreezeListEntries`, `FreezeListVersions`, `FreezeListStatuses`, `FreezeListScreenings`,
    `FreezeListMatches`

- [ ] **Step 1: Write the failing test**

`src/backend/Tests/Compliance/FreezeListMatchTests.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListMatchTests
{
    private static readonly DateTimeOffset Seen = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private static FreezeListEntry Entry() =>
        new()
        {
            SourceNumber = 41,
            Section = FreezeListSection.Domestic,
            FullName = "AHMET ÖRNEK",
            IdentityText = "12345678901",
        };

    private static FreezeListMatch AnOpenMatch() =>
        FreezeListMatch.Open(7, 3, Entry(), FreezeListMatchKind.Number, "entry-fp", "card-fp", Seen);

    [Fact]
    public void AnOpenedMatch_IsPending_Holds_AndCopiesTheEntryAsItRead()
    {
        var match = AnOpenMatch();

        Assert.Equal(FreezeListMatchStatus.Pending, match.Status);
        Assert.True(match.Holds);
        Assert.Equal(7, match.TenantId);
        Assert.Equal(3, match.CounterpartyId);
        Assert.Equal(41, match.EntrySourceNumber);
        Assert.Equal("AHMET ÖRNEK", match.EntryFullName);
        Assert.Equal("12345678901", match.EntryIdentityText);
        Assert.Equal(Seen, match.FirstSeenAt);
    }

    [Fact]
    public void AFalseMatch_StopsHolding_AndKeepsWhoSaidSoAndWhy()
    {
        var match = AnOpenMatch();
        var at = Seen.AddMinutes(5);

        var decided = match.Decide(FreezeListMatchDecision.FalsePositive, "  Doğum yılı farklı ", 11, "Ayşe Sahip", at);

        Assert.True(decided.IsSuccess);
        Assert.Equal(FreezeListMatchStatus.FalsePositive, match.Status);
        Assert.False(match.Holds);
        Assert.Equal("Doğum yılı farklı", match.DecisionReason);
        Assert.Equal(11, match.DecidedByUserId);
        Assert.Equal("Ayşe Sahip", match.DecidedByFullName);
        Assert.Equal(at, match.DecidedAt);
    }

    [Fact]
    public void AConfirmedMatch_KeepsHolding()
    {
        var match = AnOpenMatch();

        match.Decide(FreezeListMatchDecision.Confirmed, null, 11, "Ayşe Sahip", Seen);

        Assert.Equal(FreezeListMatchStatus.Confirmed, match.Status);
        Assert.True(match.Holds);
    }

    [Fact]
    public void ADecidedMatch_CannotBeDecidedAgain()
    {
        var match = AnOpenMatch();
        match.Decide(FreezeListMatchDecision.Confirmed, null, 11, "Ayşe Sahip", Seen);

        var again = match.Decide(FreezeListMatchDecision.FalsePositive, "vazgeçtim", 11, "Ayşe Sahip", Seen);

        Assert.True(again.IsFailure);
        Assert.Equal(ComplianceErrors.MatchAlreadyDecided, again.Error);
        Assert.Equal(FreezeListMatchStatus.Confirmed, match.Status);
    }

    [Fact]
    public void AnEntry_HasDistinguishingInfo_WhenItCarriesANumberOrABirthDate()
    {
        Assert.True(new FreezeListEntry { FullName = "X Y", IdentityText = "pasaport A1" }.HasDistinguishingInfo);
        Assert.True(new FreezeListEntry { FullName = "X Y", BirthDate = "1957" }.HasDistinguishingInfo);
        Assert.False(new FreezeListEntry { FullName = "X Y", IdentityText = "  ", BirthDate = null }.HasDistinguishingInfo);
    }
}
```

- [ ] **Step 2: Run test to verify it fails**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.FreezeListMatchTests"`
Expected: build FAIL — `KuyumSmart.Domain.Compliance` yok.

- [ ] **Step 3: Write the domain types**

`src/backend/Domain/Compliance/FreezeListSection.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>Which part of MASAK's freeze list an entry sits in — the law it was frozen under.</summary>
/// <remarks>Stored as its int value; members are only ever appended.</remarks>
public enum FreezeListSection
{
    /// <summary>A — UN Security Council decisions (6415 md. 5). A match is reported "ivedilikle".</summary>
    UnSecurityCouncil = 1,

    /// <summary>B — a foreign country's request (6415 md. 6).</summary>
    ForeignRequest = 2,

    /// <summary>C — a domestic freeze (6415 md. 7).</summary>
    Domestic = 3,

    /// <summary>D — financing weapons of mass destruction (7262 md. 3/A–3/B).</summary>
    WeaponsOfMassDestruction = 4,
}
```

`src/backend/Domain/Compliance/FreezeListEntry.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>One row of MASAK's freeze list as it was published — the platform's one copy, shared by every tenant.</summary>
/// <remarks>
/// <para><b>Not a tenant's.</b> The list is the state's, and every tenant reads the same one; a tenant's own records
/// about it are <see cref="FreezeListMatch"/> and <see cref="FreezeListScreening"/>.</para>
/// <para><b>Kept as published.</b> MASAK's fields are free text — a passport paragraph in the identity column, three
/// date formats in the birth column — so nothing is parsed into a type here. Matching reads what it needs out of the
/// text (<c>IdentityNumbers</c>, <c>NameKeys</c>); the owner reads the rest as MASAK wrote it.</para>
/// <para><b>Replaced whole.</b> A refresh that finds a different list deletes every row and writes the new list, so a
/// person a removal decision took off the list is gone the moment the list is.</para>
/// </remarks>
public class FreezeListEntry : BaseEntity<int>
{
    /// <summary>MASAK's own row number (<c>sira_no</c>).</summary>
    public int SourceNumber { get; set; }

    public FreezeListSection Section { get; set; }

    /// <summary>Name, or a company's or organisation's title (<c>ad_soyad_unvan</c>).</summary>
    public string FullName { get; set; } = string.Empty;

    /// <summary>Other names it is known by (<c>diger_adlari</c>), as one published text.</summary>
    public string? OtherNames { get; set; }

    /// <summary>TCKN, VKN, passport or ID text (<c>tckn_vkn</c>) — sometimes a number, sometimes a paragraph.</summary>
    public string? IdentityText { get; set; }

    public string? Nationality { get; set; }

    public string? OtherNationality { get; set; }

    /// <summary>As published: <c>7/2/1966</c>, <c>1976</c>, <c>1957,1959</c>.</summary>
    public string? BirthDate { get; set; }

    public string? BirthPlace { get; set; }

    public string? MotherName { get; set; }

    public string? FatherName { get; set; }

    public string? Organization { get; set; }

    /// <summary>The first decision's date and Gazette number (<c>karar_sayisi</c>).</summary>
    public string? Decision { get; set; }

    /// <summary>
    /// Whether the entry carries anything besides a name that tells one person from another — a number or a birth date.
    /// </summary>
    /// <remarks>MASAK's Uygulama Rehberi: where the list holds no such information, a name match alone is a match.
    /// So a name is compared only with entries for which this is false.</remarks>
    public bool HasDistinguishingInfo =>
        !string.IsNullOrWhiteSpace(IdentityText) || !string.IsNullOrWhiteSpace(BirthDate);
}
```

`src/backend/Domain/Compliance/FreezeListVersion.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>A list MASAK published, as this platform first saw it — written once each time the list changes.</summary>
/// <remarks>Every screening names the version it read, so an audit can be shown which list a sale was checked
/// against on its day.</remarks>
public class FreezeListVersion : BaseEntity<int>
{
    public DateTimeOffset FetchedAt { get; set; }

    /// <summary>SHA-256 of the list's content, lower-case hex — how "did it change" is answered.</summary>
    public string ContentHash { get; set; } = string.Empty;

    public int EntryCount { get; set; }

    public int UnSecurityCouncilCount { get; set; }

    public int ForeignRequestCount { get; set; }

    public int DomesticCount { get; set; }

    public int WeaponsOfMassDestructionCount { get; set; }

    public static FreezeListVersion Of(IReadOnlyCollection<FreezeListEntry> entries, string contentHash, DateTimeOffset at) =>
        new()
        {
            FetchedAt = at,
            ContentHash = contentHash,
            EntryCount = entries.Count,
            UnSecurityCouncilCount = entries.Count(e => e.Section == FreezeListSection.UnSecurityCouncil),
            ForeignRequestCount = entries.Count(e => e.Section == FreezeListSection.ForeignRequest),
            DomesticCount = entries.Count(e => e.Section == FreezeListSection.Domestic),
            WeaponsOfMassDestructionCount = entries.Count(e => e.Section == FreezeListSection.WeaponsOfMassDestruction),
        };
}
```

`src/backend/Domain/Compliance/FreezeListStatus.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>How the platform's copy of the list stands: when MASAK was last asked, last answered, and what went wrong.</summary>
/// <remarks>One row, <see cref="SingletonId"/>, seeded by the migration.</remarks>
public class FreezeListStatus : BaseEntity<int>
{
    public const int SingletonId = 1;

    /// <summary>When MASAK was last asked, answered or not.</summary>
    public DateTimeOffset? LastAttemptAt { get; set; }

    /// <summary>When MASAK last answered with a list we accepted — the list is known to be current as of then.</summary>
    public DateTimeOffset? LastConfirmedAt { get; set; }

    /// <summary>Failed asks since the last accepted answer.</summary>
    public int ConsecutiveFailures { get; set; }

    /// <summary>Why the last ask failed, in English, for the platform screen. Never a name or a number from the list.</summary>
    public string? LastError { get; set; }

    /// <summary>The version whose open-relationship rescan has run — see <c>OpenRelationshipRescan</c>.</summary>
    public int? LastRescannedVersionId { get; set; }
}
```

`src/backend/Domain/Compliance/ScreeningTrigger.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>What made a card be screened. Stored as int; members only appended.</summary>
public enum ScreeningTrigger
{
    SaleCompletion = 1,
    CardSaved = 2,
    InvoiceIssue = 3,

    /// <summary>The list changed and the card has an open balance — no sale involved.</summary>
    ListChanged = 4,
}
```

`src/backend/Domain/Compliance/FreezeListScreening.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>That a card was screened, against which list, why, and with what outcome — the record an audit reads.</summary>
/// <remarks>Written for every screening, clear or not. Carries no name and no number: the card and the version say them.</remarks>
public class FreezeListScreening : BaseEntity<long>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    /// <summary>The list read. Null only when the platform has never held a list at all.</summary>
    public int? VersionId { get; set; }

    public DateTimeOffset ScreenedAt { get; set; }

    public ScreeningTrigger Trigger { get; set; }

    /// <summary>Whether the screening stopped the transaction.</summary>
    public bool Held { get; set; }

    /// <summary>MASAK could not be reached, so the last list held was read instead.</summary>
    public bool ListWasStale { get; set; }
}
```

`src/backend/Domain/Compliance/FreezeListMatchKind.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>What matched. Stored as int; members only appended.</summary>
public enum FreezeListMatchKind
{
    /// <summary>The card's TCKN or VKN appears in the entry's identity text.</summary>
    Number = 1,

    /// <summary>The card's name equals the name (or another name) of an entry with no distinguishing information.</summary>
    Name = 2,
}
```

`src/backend/Domain/Compliance/FreezeListMatchStatus.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>Stored as int; members only appended.</summary>
public enum FreezeListMatchStatus
{
    /// <summary>Waiting for the owner. Holds the card's transactions.</summary>
    Pending = 1,

    /// <summary>The owner said it is somebody else. Holds nothing.</summary>
    FalsePositive = 2,

    /// <summary>The owner said it is the listed person. Holds the card's transactions for as long as the entry is listed.</summary>
    Confirmed = 3,
}
```

`src/backend/Domain/Compliance/FreezeListMatchDecision.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>The owner's answer to a pending match.</summary>
public enum FreezeListMatchDecision
{
    FalsePositive = 1,
    Confirmed = 2,
}
```

`src/backend/Domain/Compliance/FreezeListMatch.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

/// <summary>A tenant's card that matched an entry of the freeze list, and the owner's decision about it.</summary>
/// <remarks>
/// <para><b>Keyed by what was compared.</b> A match is the card as it read (<see cref="CardFingerprint"/>) against the
/// entry as it read (<see cref="EntrySourceNumber"/>, <see cref="EntryFingerprint"/>). The owner's "somebody else" is
/// remembered for exactly that pair: change the card's name or number, or let MASAK update the entry, and the pair is a
/// new one — asked again, and held until answered.</para>
/// <para><b>The entry is copied.</b> The list is replaced whole on every change, so the owner's screen — and an audit
/// years later — read the entry from here, as it stood when it matched.</para>
/// </remarks>
public class FreezeListMatch : BaseAuditableEntity<int>, ITenantEntity
{
    public int TenantId { get; set; }

    public int CounterpartyId { get; set; }

    public FreezeListMatchKind Kind { get; set; }

    public string CardFingerprint { get; set; } = string.Empty;

    public string EntryFingerprint { get; set; } = string.Empty;

    public int EntrySourceNumber { get; set; }

    public FreezeListSection EntrySection { get; set; }

    public string EntryFullName { get; set; } = string.Empty;

    public string? EntryOtherNames { get; set; }

    public string? EntryIdentityText { get; set; }

    public string? EntryNationality { get; set; }

    public string? EntryBirthDate { get; set; }

    public string? EntryBirthPlace { get; set; }

    public string? EntryMotherName { get; set; }

    public string? EntryFatherName { get; set; }

    public string? EntryOrganization { get; set; }

    public string? EntryDecision { get; set; }

    public FreezeListMatchStatus Status { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }

    public int? DecidedByUserId { get; set; }

    public string? DecidedByFullName { get; set; }

    /// <summary>Why the owner said "somebody else" (required then), or a note on a confirmation. Kept eight years.</summary>
    public string? DecisionReason { get; set; }

    /// <summary>Whether the card's transactions stop for this match.</summary>
    public bool Holds => Status is FreezeListMatchStatus.Pending or FreezeListMatchStatus.Confirmed;

    public static FreezeListMatch Open(
        int tenantId,
        int counterpartyId,
        FreezeListEntry entry,
        FreezeListMatchKind kind,
        string entryFingerprint,
        string cardFingerprint,
        DateTimeOffset at
    ) =>
        new()
        {
            TenantId = tenantId,
            CounterpartyId = counterpartyId,
            Kind = kind,
            CardFingerprint = cardFingerprint,
            EntryFingerprint = entryFingerprint,
            EntrySourceNumber = entry.SourceNumber,
            EntrySection = entry.Section,
            EntryFullName = entry.FullName,
            EntryOtherNames = entry.OtherNames,
            EntryIdentityText = entry.IdentityText,
            EntryNationality = entry.Nationality,
            EntryBirthDate = entry.BirthDate,
            EntryBirthPlace = entry.BirthPlace,
            EntryMotherName = entry.MotherName,
            EntryFatherName = entry.FatherName,
            EntryOrganization = entry.Organization,
            EntryDecision = entry.Decision,
            Status = FreezeListMatchStatus.Pending,
            FirstSeenAt = at,
        };

    public Result Decide(
        FreezeListMatchDecision decision,
        string? reason,
        int userId,
        string userFullName,
        DateTimeOffset at
    )
    {
        if (Status != FreezeListMatchStatus.Pending)
            return Result.Failure(ComplianceErrors.MatchAlreadyDecided);

        Status = decision == FreezeListMatchDecision.FalsePositive
            ? FreezeListMatchStatus.FalsePositive
            : FreezeListMatchStatus.Confirmed;
        DecisionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        DecidedAt = at;
        DecidedByUserId = userId;
        DecidedByFullName = userFullName;
        return Result.Success();
    }
}
```

`src/backend/Domain/Compliance/ComplianceErrors.cs`:

```csharp
namespace KuyumSmart.Domain.Compliance;

public static class ComplianceErrors
{
    /// <summary>
    /// What the counter is told when a screening holds a transaction. Neutral on purpose — the code and the sentence
    /// reach a seller's browser, and saying why would tell the customer standing there (5549 md. 4/2, Tedbirler md. 29).
    /// </summary>
    public static readonly Error ApprovalRequired = Error.Conflict(
        "Approval.Required",
        "This transaction needs the owner's approval."
    );

    public static Error MatchNotFound(int id) =>
        Error.NotFound("Compliance.Match.NotFound", "Review {0} was not found.", id);

    public static readonly Error MatchAlreadyDecided = Error.Conflict(
        "Compliance.Match.AlreadyDecided",
        "This review has already been decided."
    );

    public static readonly Error NotWhileImpersonating = Error.Forbidden(
        "Compliance.Review.Impersonating",
        "Reviews cannot be opened in an impersonated session."
    );
}
```

Domain'in `GlobalUsings.cs`'ı `KuyumSmart.Domain.Common`'ı zaten içeriyorsa (`Result`, `Error`, `BaseEntity`) ek `using`
gerekmez. İçermiyorsa dosyalara `using KuyumSmart.Domain.Common;` ekle.

- [ ] **Step 4: Run the domain test to verify it passes**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.FreezeListMatchTests"`
Expected: 5 PASS.

- [ ] **Step 5: EF configurations**

`src/backend/Infrastructure/Data/Configurations/FreezeListEntryConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListEntryConfiguration : IEntityTypeConfiguration<FreezeListEntry>
{
    public void Configure(EntityTypeBuilder<FreezeListEntry> builder)
    {
        // Free text as MASAK publishes it; the identity column and the other names run to paragraphs.
        builder.Property(e => e.FullName).HasMaxLength(1000).IsRequired();
        builder.Property(e => e.Nationality).HasMaxLength(500);
        builder.Property(e => e.OtherNationality).HasMaxLength(500);
        builder.Property(e => e.BirthDate).HasMaxLength(500);
        builder.Property(e => e.BirthPlace).HasMaxLength(1000);
        builder.Property(e => e.MotherName).HasMaxLength(500);
        builder.Property(e => e.FatherName).HasMaxLength(500);
        builder.Property(e => e.Organization).HasMaxLength(1000);
        builder.Property(e => e.Decision).HasMaxLength(500);
        builder.HasIndex(e => e.SourceNumber).IsUnique();
    }
}
```

`FreezeListVersionConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListVersionConfiguration : IEntityTypeConfiguration<FreezeListVersion>
{
    public void Configure(EntityTypeBuilder<FreezeListVersion> builder)
    {
        builder.Property(v => v.ContentHash).HasMaxLength(64).IsUnicode(false).IsRequired();
    }
}
```

`FreezeListStatusConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListStatusConfiguration : IEntityTypeConfiguration<FreezeListStatus>
{
    public void Configure(EntityTypeBuilder<FreezeListStatus> builder)
    {
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.LastError).HasMaxLength(1000);
        builder
            .HasOne<FreezeListVersion>()
            .WithMany()
            .HasForeignKey(s => s.LastRescannedVersionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasData(new FreezeListStatus { Id = FreezeListStatus.SingletonId });
    }
}
```

`FreezeListScreeningConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListScreeningConfiguration : IEntityTypeConfiguration<FreezeListScreening>
{
    public void Configure(EntityTypeBuilder<FreezeListScreening> builder)
    {
        builder.HasOne<Counterparty>().WithMany().HasForeignKey(s => s.CounterpartyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<FreezeListVersion>().WithMany().HasForeignKey(s => s.VersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.TenantId, s.CounterpartyId, s.ScreenedAt });
    }
}
```

`FreezeListMatchConfiguration.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Infrastructure.Data.Configurations;

public sealed class FreezeListMatchConfiguration : IEntityTypeConfiguration<FreezeListMatch>
{
    public void Configure(EntityTypeBuilder<FreezeListMatch> builder)
    {
        builder.Property(m => m.CardFingerprint).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(m => m.EntryFingerprint).HasMaxLength(64).IsUnicode(false).IsRequired();
        builder.Property(m => m.EntryFullName).HasMaxLength(1000).IsRequired();
        builder.Property(m => m.EntryNationality).HasMaxLength(500);
        builder.Property(m => m.EntryBirthDate).HasMaxLength(500);
        builder.Property(m => m.EntryBirthPlace).HasMaxLength(1000);
        builder.Property(m => m.EntryMotherName).HasMaxLength(500);
        builder.Property(m => m.EntryFatherName).HasMaxLength(500);
        builder.Property(m => m.EntryOrganization).HasMaxLength(1000);
        builder.Property(m => m.EntryDecision).HasMaxLength(500);
        builder.Property(m => m.DecidedByFullName).HasMaxLength(200);
        builder.Property(m => m.DecisionReason).HasMaxLength(1000);

        builder.HasOne<Counterparty>().WithMany().HasForeignKey(m => m.CounterpartyId).OnDelete(DeleteBehavior.Restrict);

        // One review per (card as it read, entry as it read): two screenings racing open one row, the second
        // finds it (FreezeListScreener retries on the violation).
        builder
            .HasIndex(m => new { m.TenantId, m.CounterpartyId, m.EntrySourceNumber, m.EntryFingerprint, m.CardFingerprint })
            .IsUnique();
        builder.HasIndex(m => new { m.TenantId, m.Status, m.Created });
    }
}
```

`IApplicationDbContext.cs` — diğer DbSet'lerin yanına ekle (`using KuyumSmart.Domain.Compliance;`):

```csharp
    DbSet<FreezeListEntry> FreezeListEntries { get; }
    DbSet<FreezeListVersion> FreezeListVersions { get; }
    DbSet<FreezeListStatus> FreezeListStatuses { get; }
    DbSet<FreezeListScreening> FreezeListScreenings { get; }
    DbSet<FreezeListMatch> FreezeListMatches { get; }
```

`ApplicationDbContext.cs` — aynı adlar, mevcut biçimde:

```csharp
    public DbSet<FreezeListEntry> FreezeListEntries => Set<FreezeListEntry>();
    public DbSet<FreezeListVersion> FreezeListVersions => Set<FreezeListVersion>();
    public DbSet<FreezeListStatus> FreezeListStatuses => Set<FreezeListStatus>();
    public DbSet<FreezeListScreening> FreezeListScreenings => Set<FreezeListScreening>();
    public DbSet<FreezeListMatch> FreezeListMatches => Set<FreezeListMatch>();
```

- [ ] **Step 6: Translations for the four codes**

Üç dosyaya da, düz anahtar olarak ekle (`ErrorTranslationTests` her kodun üç dilde olmasını ister):

| Anahtar | tr | en | de |
|---|---|---|---|
| `Approval.Required` | Bu işlem için yönetici onayı gerekiyor. | This transaction needs the owner's approval. | Für diesen Vorgang ist die Freigabe der Geschäftsleitung erforderlich. |
| `Compliance.Match.NotFound` | {0} numaralı inceleme bulunamadı. | Review {0} was not found. | Prüfung {0} wurde nicht gefunden. |
| `Compliance.Match.AlreadyDecided` | Bu inceleme için karar zaten verildi. | This review has already been decided. | Über diese Prüfung wurde bereits entschieden. |
| `Compliance.Review.Impersonating` | Bu ekran başka bir kullanıcının oturumundayken açılamaz. | This screen cannot be opened in an impersonated session. | Diese Ansicht kann in einer übernommenen Sitzung nicht geöffnet werden. |
| `PropertyName.DecisionReason` | Gerekçe | Reason | Begründung |

- [ ] **Step 7: Migration**

Önce derle: `dotnet build src/backend/Api --artifacts-path <alt>`. Sonra:

```bash
ArtifactsPath=$PWD/src/backend/Tests/bin/<alt-adı> UseArtifactsOutput=true ASPNETCORE_ENVIRONMENT=Development \
  dotnet ef migrations add AddFreezeListScreening --no-build \
  --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations
```

Üretilen migration'ı oku. Beklenen içerik:
- Beş tablo.
- `FreezeListStatuses` için `InsertData` (Id 1).
- `Counterparties`'e `Restrict` FK'ler.
- `TenantId` indeksleri `ApplyAutomaticIndexes`'ten gelir; elle eklenmiş tekil bir `TenantId` indeksi olmamalı.

Ardından: `dotnet ef migrations has-pending-model-changes` (aynı env değişkenleri) → "No changes".

- [ ] **Step 8: Run all tests**

Run: `dotnet test src/backend/Tests --artifacts-path <alt>`
Expected: hepsi yeşil. `ErrorTranslationTests` yeni kodları bulur ve çevirileri görür.

- [ ] **Step 9: Commit** (yalnız izin varsa)

```bash
git add src/backend/Domain/Compliance src/backend/Infrastructure/Data/Configurations/FreezeList*.cs \
  src/backend/Application/Common/Interfaces/IApplicationDbContext.cs src/backend/Infrastructure/Data/ApplicationDbContext.cs \
  src/backend/Infrastructure/Data/Migrations src/backend/Api/Resources/Localization src/backend/Tests/Compliance
git commit -m "feat(compliance): the freeze list, its versions and a tenant's reviews of it"
```

---

### Task B2: Eşleştirme — ad anahtarı, kimlik numaraları, indeks

**Files:**
- Create: `src/backend/Application/Compliance/FreezeList/NameKeys.cs`
- Create: `src/backend/Application/Compliance/FreezeList/IdentityNumbers.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListContent.cs`
- Create: `src/backend/Application/Compliance/FreezeList/CardIdentity.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListIndex.cs`
- Test: `src/backend/Tests/Compliance/NameKeysTests.cs`
- Test: `src/backend/Tests/Compliance/FreezeListIndexTests.cs`

**Interfaces:**
- Consumes: `FreezeListEntry`, `FreezeListMatchKind` (B1)
- Produces:
  - `NameKeys.Of(string?) : string` ve `NameKeys.Fold(string) : string`
  - `IdentityNumbers.In(string?) : IReadOnlySet<string>`
  - `IdentityNumbers.OfCard(string? nationalId, string? taxNumber) : IReadOnlySet<string>`
  - `FreezeListContent.Hash(IEnumerable<FreezeListEntry>) : string`
  - `FreezeListContent.Fingerprint(FreezeListEntry) : string`
  - `FreezeListContent.Sha256Hex(string) : string`
  - `record CardIdentity(string FullName, string? NationalId, string? TaxNumber)`, `NameKey`, `Numbers`,
    `Fingerprint` üyeleriyle
  - `record FreezeListHit(FreezeListEntry Entry, FreezeListMatchKind Kind, string EntryFingerprint)`
  - `sealed class FreezeListIndex`: `(int? versionId, IEnumerable<FreezeListEntry> entries)`, `VersionId`,
    `Match(CardIdentity)`, `Search(string term, int limit)`, `static Empty`

- [ ] **Step 1: Write the failing tests**

`src/backend/Tests/Compliance/NameKeysTests.cs`:

```csharp
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Tests.Compliance;

public class NameKeysTests
{
    [Theory]
    [InlineData("Mehmet Yılmaz", "MEHMET YILMAZ")]
    [InlineData("YILMAZ MEHMET", "MEHMET YILMAZ")]
    [InlineData("  mehmet   yilmaz ", "MEHMET YILMAZ")]
    [InlineData("Şükrü Öğüt Çelik", "CELIK OGUT SUKRU")]
    [InlineData("İSMAİL IŞIK", "ISIK ISMAIL")]
    [InlineData("AL-'UYAYRI, ABD", "ABD AL UYAYRI")]
    public void TheKey_FoldsTurkishLetters_CaseAndPunctuation_AndIgnoresWordOrder(string name, string expected) =>
        Assert.Equal(expected, NameKeys.Of(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  -  ")]
    public void ANameWithNoLetters_HasAnEmptyKey(string? name) => Assert.Equal(string.Empty, NameKeys.Of(name));
}
```

`src/backend/Tests/Compliance/FreezeListIndexTests.cs`:

```csharp
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListIndexTests
{
    private static FreezeListEntry Entry(int number, string name, string? identity = null, string? birth = null, string? others = null) =>
        new()
        {
            SourceNumber = number,
            Section = FreezeListSection.Domestic,
            FullName = name,
            IdentityText = identity,
            BirthDate = birth,
            OtherNames = others,
        };

    private static FreezeListIndex Index(params FreezeListEntry[] entries) => new(1, entries);

    [Fact]
    public void ACardsNationalId_MatchesTheNumberInTheEntrysIdentityText()
    {
        var index = Index(Entry(1, "AHMET ÖRNEK", identity: "76501031676/0471903308"));

        var hits = index.Match(new CardIdentity("Başka Bir Ad", "76501031676", null));

        var hit = Assert.Single(hits);
        Assert.Equal(1, hit.Entry.SourceNumber);
        Assert.Equal(FreezeListMatchKind.Number, hit.Kind);
    }

    [Fact]
    public void ACardsTaxNumber_MatchesATenDigitNumberInTheEntry()
    {
        var index = Index(Entry(2, "ÖRNEK LTD", identity: "76501031676/0471903308"));

        Assert.Single(index.Match(new CardIdentity("Örnek Ltd", null, "0471903308")));
    }

    [Fact]
    public void ADigitRunLongerThanElevenDigits_IsNotATurkishNumber()
    {
        var index = Index(Entry(3, "X Y", identity: "Çin 653225197110100533 (Çin ulusal kimlik kartı numarası)"));

        Assert.Empty(index.Match(new CardIdentity("Q W", "65322519711", null)));
    }

    [Fact]
    public void AName_IsComparedOnlyWithEntriesThatCarryNothingElse()
    {
        var index = Index(
            Entry(4, "AHMET ÖRNEK", identity: "12345678901"),
            Entry(5, "AHMET ÖRNEK", birth: "1966"),
            Entry(6, "AHMET ÖRNEK")
        );

        var hit = Assert.Single(index.Match(new CardIdentity("Örnek Ahmet", "99999999999", null)));
        Assert.Equal(6, hit.Entry.SourceNumber);
        Assert.Equal(FreezeListMatchKind.Name, hit.Kind);
    }

    [Fact]
    public void AnotherName_OfANameOnlyEntry_MatchesToo()
    {
        var index = Index(Entry(7, "ABU OMAR KHORASANI", others: "Abas Rashidi; Abbas Rashedi,ABAS RASHEDİ"));

        Assert.Single(index.Match(new CardIdentity("abbas rashedi", null, null)));
    }

    [Fact]
    public void ASingleWordCardName_IsNeverMatchedByName()
    {
        var index = Index(Entry(8, "VAVENZAINC"), Entry(9, "AHMET"));

        Assert.Empty(index.Match(new CardIdentity("Ahmet", null, null)));
    }

    [Fact]
    public void AnEntryHitByNumberAndName_IsOneHit_ByNumber()
    {
        var index = Index(Entry(10, "AHMET ÖRNEK", identity: "12345678901"));

        var hit = Assert.Single(index.Match(new CardIdentity("Ahmet Örnek", "12345678901", null)));
        Assert.Equal(FreezeListMatchKind.Number, hit.Kind);
    }

    [Fact]
    public void TheFingerprint_ChangesWithAnyPublishedField()
    {
        var before = Entry(11, "AHMET ÖRNEK", birth: "1966");
        var after = Entry(11, "AHMET ÖRNEK", birth: "1967");

        Assert.NotEqual(FreezeListContent.Fingerprint(before), FreezeListContent.Fingerprint(after));
        Assert.Equal(FreezeListContent.Fingerprint(before), FreezeListContent.Fingerprint(Entry(11, "AHMET ÖRNEK", birth: "1966")));
    }

    [Fact]
    public void TheHash_DoesNotDependOnTheOrderTheRowsCameIn()
    {
        var a = Entry(1, "A B");
        var b = Entry(2, "C D");

        Assert.Equal(FreezeListContent.Hash([a, b]), FreezeListContent.Hash([b, a]));
    }

    [Fact]
    public void ACardsFingerprint_ChangesWithItsNameOrNumber()
    {
        var card = new CardIdentity("Ahmet Örnek", "12345678901", null);

        Assert.Equal(card.Fingerprint, new CardIdentity("ÖRNEK AHMET", "12345678901", null).Fingerprint);
        Assert.NotEqual(card.Fingerprint, new CardIdentity("Ahmet Örnek", "12345678902", null).Fingerprint);
        Assert.NotEqual(card.Fingerprint, new CardIdentity("Ahmet Örnekli", "12345678901", null).Fingerprint);
    }

    [Fact]
    public void Search_FindsByNumberOrByAPartOfAName()
    {
        var index = Index(Entry(12, "AHMET ÖRNEK", identity: "12345678901"), Entry(13, "KURDISH RED MOON"));

        Assert.Equal(12, Assert.Single(index.Search("12345678901", 50)).SourceNumber);
        Assert.Equal(13, Assert.Single(index.Search("red moo", 50)).SourceNumber);
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.NameKeysTests|FullyQualifiedName~Compliance.FreezeListIndexTests"`
Expected: build FAIL — `KuyumSmart.Application.Compliance.FreezeList` yok.

- [ ] **Step 3: Implement**

`src/backend/Application/Compliance/FreezeList/NameKeys.cs`:

```csharp
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>A name reduced to what two spellings of it share: Turkish letters folded, case and punctuation gone, words sorted.</summary>
/// <remarks>
/// <para>"Mehmet Yılmaz", "YILMAZ MEHMET" and "mehmet yilmaz" are one key. MASAK writes the same person with and without
/// Turkish letters and puts the surname first on half the rows; the counter types it however it is said.</para>
/// <para>Equality of keys is the whole comparison — no distance, no "close enough". A name is a weak handle on a person
/// (hundreds share one), so it is compared at all only with entries that carry nothing better (see
/// <see cref="FreezeListIndex"/>), and there an exact name is what MASAK's guide calls a match.</para>
/// </remarks>
public static partial class NameKeys
{
    public static string Of(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return string.Empty;

        var words = NotALetterOrDigit().Split(Fold(name)).Where(word => word.Length > 0).Order(StringComparer.Ordinal);
        return string.Join(' ', words);
    }

    /// <summary>Upper-case ASCII where Turkish has a letter of its own: İ/ı → I, Ş → S, Ğ → G, Ü → U, Ö → O, Ç → C.</summary>
    public static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(c == 'ı' ? 'i' : c);
        }

        return builder.ToString().ToUpperInvariant();
    }

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NotALetterOrDigit();
}
```

`src/backend/Application/Compliance/FreezeList/IdentityNumbers.cs`:

```csharp
using System.Text.RegularExpressions;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>The Turkish identity and tax numbers in a text: a run of exactly ten (VKN) or eleven (TCKN) digits.</summary>
/// <remarks>MASAK's identity column is free text — <c>76501031676/0471903308</c>, a passport paragraph, a Chinese ID of
/// eighteen digits. A longer run is not a Turkish number and is left alone rather than cut into one.</remarks>
public static partial class IdentityNumbers
{
    public static IReadOnlySet<string> In(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? new HashSet<string>()
            : TurkishNumber().Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>The numbers a card carries, digits only — the TCKN of a person, the VKN of a company.</summary>
    public static IReadOnlySet<string> OfCard(string? nationalId, string? taxNumber)
    {
        var numbers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in new[] { nationalId, taxNumber })
        {
            var digits = new string((raw ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
            if (digits.Length is 10 or 11)
                numbers.Add(digits);
        }

        return numbers;
    }

    [GeneratedRegex(@"(?<!\d)(\d{10}|\d{11})(?!\d)")]
    private static partial Regex TurkishNumber();
}
```

`src/backend/Application/Compliance/FreezeList/FreezeListContent.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Hashes of the list: the whole list's (did MASAK change it?) and one entry's (did this row change?).</summary>
public static class FreezeListContent
{
    public static string Hash(IEnumerable<FreezeListEntry> entries)
    {
        var builder = new StringBuilder();
        foreach (var entry in entries.OrderBy(e => e.SourceNumber))
            builder.Append(Line(entry)).Append('\u001E');
        return Sha256Hex(builder.ToString());
    }

    public static string Fingerprint(FreezeListEntry entry) => Sha256Hex(Line(entry));

    public static string Sha256Hex(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string Line(FreezeListEntry e) =>
        string.Join(
            '\u001F',
            e.SourceNumber,
            (int)e.Section,
            e.FullName,
            e.OtherNames,
            e.IdentityText,
            e.Nationality,
            e.OtherNationality,
            e.BirthDate,
            e.BirthPlace,
            e.MotherName,
            e.FatherName,
            e.Organization,
            e.Decision
        );
}
```

`src/backend/Application/Compliance/FreezeList/CardIdentity.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>What a card is screened by: its name and its numbers — and a fingerprint that changes when either does.</summary>
public sealed record CardIdentity(string FullName, string? NationalId, string? TaxNumber)
{
    public string NameKey { get; } = NameKeys.Of(FullName);

    public IReadOnlySet<string> Numbers { get; } = IdentityNumbers.OfCard(NationalId, TaxNumber);

    /// <summary>The card as it read when screened. An owner's "somebody else" is remembered for this fingerprint only.</summary>
    public string Fingerprint => FreezeListContent.Sha256Hex($"{NameKey}|{string.Join(',', Numbers.Order(StringComparer.Ordinal))}");
}
```

`src/backend/Application/Compliance/FreezeList/FreezeListIndex.cs`:

```csharp
using System.Text.RegularExpressions;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>An entry a card matched, and how.</summary>
public sealed record FreezeListHit(FreezeListEntry Entry, FreezeListMatchKind Kind, string EntryFingerprint);

/// <summary>One version of the list, indexed for screening: by Turkish number, and by name for the entries that carry nothing else.</summary>
/// <remarks>
/// <para><b>A number is compared with every entry.</b> TCKN and VKN are unique; a number in the entry is the strongest
/// handle there is.</para>
/// <para><b>A name only with entries that have no number and no birth date.</b> Where the list carries something that
/// tells one person from another, a name alone is somebody else's name (hundreds share one). Where it carries nothing,
/// MASAK's guide says the name is the match. And never a one-word name — the card's "Ahmet" matches nothing.</para>
/// </remarks>
public sealed partial class FreezeListIndex
{
    public static readonly FreezeListIndex Empty = new(null, []);

    private readonly Dictionary<string, List<FreezeListEntry>> _byNumber = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<FreezeListEntry>> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _fingerprints = [];
    private readonly List<(FreezeListEntry Entry, string Haystack)> _searchable = [];

    public FreezeListIndex(int? versionId, IEnumerable<FreezeListEntry> entries)
    {
        VersionId = versionId;
        foreach (var entry in entries)
        {
            _fingerprints[entry.SourceNumber] = FreezeListContent.Fingerprint(entry);

            foreach (var number in IdentityNumbers.In(entry.IdentityText))
                Add(_byNumber, number, entry);

            if (!entry.HasDistinguishingInfo)
                foreach (var key in NamesOf(entry).Select(NameKeys.Of).Where(IsAFullName).Distinct())
                    Add(_byName, key, entry);

            _searchable.Add(
                (entry, $"{NameKeys.Fold(entry.FullName)} {NameKeys.Fold(entry.OtherNames ?? string.Empty)} {entry.IdentityText}")
            );
        }
    }

    public int? VersionId { get; }

    public int Count => _searchable.Count;

    public IReadOnlyList<FreezeListHit> Match(CardIdentity card)
    {
        var hits = new Dictionary<int, FreezeListHit>();

        foreach (var number in card.Numbers)
            foreach (var entry in _byNumber.GetValueOrDefault(number) ?? [])
                hits.TryAdd(entry.SourceNumber, Hit(entry, FreezeListMatchKind.Number));

        if (IsAFullName(card.NameKey))
            foreach (var entry in _byName.GetValueOrDefault(card.NameKey) ?? [])
                hits.TryAdd(entry.SourceNumber, Hit(entry, FreezeListMatchKind.Name));

        return [.. hits.Values.OrderBy(hit => hit.Entry.SourceNumber)];
    }

    /// <summary>The platform screen's search box: a number, or any part of a name, folded the way <see cref="NameKeys"/> folds.</summary>
    public IReadOnlyList<FreezeListEntry> Search(string term, int limit)
    {
        var folded = NameKeys.Fold(term.Trim());
        return
        [
            .. _searchable
                .Where(row => row.Haystack.Contains(folded, StringComparison.Ordinal))
                .Select(row => row.Entry)
                .OrderBy(entry => entry.SourceNumber)
                .Take(limit),
        ];
    }

    private FreezeListHit Hit(FreezeListEntry entry, FreezeListMatchKind kind) => new(entry, kind, _fingerprints[entry.SourceNumber]);

    private static bool IsAFullName(string key) => key.Contains(' ');

    private static void Add(Dictionary<string, List<FreezeListEntry>> map, string key, FreezeListEntry entry)
    {
        if (!map.TryGetValue(key, out var list))
            map[key] = list = [];
        list.Add(entry);
    }

    /// <summary>The entry's name and its other names. MASAK separates those with commas, semicolons and line breaks.</summary>
    private static IEnumerable<string> NamesOf(FreezeListEntry entry) =>
        [entry.FullName, .. OtherNameSeparator().Split(entry.OtherNames ?? string.Empty)];

    [GeneratedRegex(@"[,;\r\n]+")]
    private static partial Regex OtherNameSeparator();
}
```

- [ ] **Step 4: Run tests to verify they pass**

Run: aynı filtre.
Expected: hepsi PASS. `IdentityText` arama metninin içinde ham haliyle durur; `Search("12345678901")` rakamla
bulur.

- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): match a card to the freeze list by number, and by name where the list has nothing else`

---

### Task B3: MASAK kaynağı — istemci, ayrıştırma, seçenekler

**Files:**
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListRecord.cs`
- Create: `src/backend/Application/Compliance/FreezeList/IFreezeListSource.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListFormatException.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListRecords.cs`
- Create: `src/backend/Application/Common/Options/FreezeListOptions.cs`
- Create: `src/backend/Infrastructure/Services/Compliance/MasakFreezeListSource.cs`
- Create: `src/backend/Infrastructure/Services/Compliance/ComplianceServiceExtensions.cs`
- Modify: `src/backend/Infrastructure/Configuration/OptionsServiceExtensions.cs` (`AddValidatedOptions<FreezeListOptions>`)
- Modify: `src/backend/Infrastructure/DependencyInjection.cs` (`services.AddComplianceInfrastructure();`)
- Test: `src/backend/Tests/Compliance/MasakFreezeListSourceTests.cs`
- Test: `src/backend/Tests/Compliance/FreezeListRecordsTests.cs`

**Interfaces:**
- Produces:
  - `record FreezeListRecord(int SourceNumber, string? Name, string? IdentityText, string? Nationality, string? OtherNationality, string? Sanction, string? MotherName, string? FatherName, string? BirthDate, string? BirthPlace, string? Organization, string? Decision, string? OtherNames)`
  - `interface IFreezeListSource { Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken); }`
  - `FreezeListFormatException(string message)`
  - `FreezeListRecords.ToEntries(IReadOnlyList<FreezeListRecord>) : IReadOnlyList<FreezeListEntry>` — format
    bozuksa `FreezeListFormatException` atar
  - `FreezeListRecords.SectionOf(string?) : FreezeListSection?`
  - `FreezeListOptions`: `SectionName = "FreezeList"`, `Endpoint`, `Timeout` (3 sn), `FreshFor` (1 dk),
    `FailuresBeforeAlert` (3), `MinimumKeptShare` (0,8)

- [ ] **Step 1: Write the failing tests**

`src/backend/Tests/Compliance/FreezeListRecordsTests.cs`:

```csharp
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.Compliance;

public class FreezeListRecordsTests
{
    private static FreezeListRecord Record(int number, string? sanction, string? name = "A B") =>
        new(number, name, null, null, null, sanction, null, null, null, null, null, null, null);

    [Theory]
    [InlineData("BMGK Yaptırımları Kapsamında (6415 sayılı kanun 5. Maddesine istinaden)", FreezeListSection.UnSecurityCouncil)]
    [InlineData("Yabancı ülke talebi (6415 sayılı kanun 6. Maddesine istinaden)", FreezeListSection.ForeignRequest)]
    [InlineData("İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", FreezeListSection.Domestic)]
    [InlineData("7262 Sayılı Kanun Kapsamında", FreezeListSection.WeaponsOfMassDestruction)]
    public void TheFourPublishedSanctionTypes_AreTheFourSections(string published, FreezeListSection expected) =>
        Assert.Equal(expected, FreezeListRecords.SectionOf(published));

    [Fact]
    public void AnUnknownSanctionType_RefusesTheWholeList()
    {
        var error = Assert.Throws<FreezeListFormatException>(() =>
            FreezeListRecords.ToEntries([Record(1, "İç Dondurma"), Record(2, "Yeni bir tür")])
        );
        Assert.Contains("2", error.Message);
    }

    [Fact]
    public void AnEmptyList_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() => FreezeListRecords.ToEntries([]));

    [Fact]
    public void ARowWithoutAName_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() => FreezeListRecords.ToEntries([Record(1, "İç Dondurma", name: " ")]));

    [Fact]
    public void ARepeatedRowNumber_IsRefused() =>
        Assert.Throws<FreezeListFormatException>(() =>
            FreezeListRecords.ToEntries([Record(1, "İç Dondurma"), Record(1, "İç Dondurma")])
        );

    [Fact]
    public void BlankFields_AreStoredAsNull_AndTheRestTrimmed()
    {
        var entry = Assert.Single(
            FreezeListRecords.ToEntries(
                [new(9, "  AHMET ÖRNEK ", "  ", "TÜRKİYE", "", "İç Dondurma", "", "", " 1966 ", "", "BİLİNMİYOR", "2021-02-24 / 31405", "")]
            )
        );
        Assert.Equal("AHMET ÖRNEK", entry.FullName);
        Assert.Null(entry.IdentityText);
        Assert.Null(entry.OtherNationality);
        Assert.Equal("1966", entry.BirthDate);
        Assert.Equal(FreezeListSection.Domestic, entry.Section);
    }
}
```

`src/backend/Tests/Compliance/MasakFreezeListSourceTests.cs`:

```csharp
using System.Net;
using System.Text;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Infrastructure.Services.Compliance;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

public class MasakFreezeListSourceTests
{
    // Two rows exactly as MASAK's endpoint answered on 2026-10-12 (names replaced), with its envelope.
    private const string Answer = """
        {
          "statusCode" : 200, "statusDescription" : "OK", "message" : null,
          "columnNames" : [ "sira_no", "ad_soyad_unvan", "tckn_vkn" ],
          "numRows" : 2,
          "data" : [ {
            "yaptirim_turu" : "7262 Sayılı Kanun Kapsamında", "anne_adı" : "", "baba_adı" : "",
            "karar_sayisi" : "2021-02-24 / 31405", "tckn_vkn" : "", "dogum_yeri" : "",
            "uyrugu" : "KORE DEMOKRATİK HALK CUMHURİYETİ", "diger_adlari" : "a) Office #39b) Office No. 39",
            "orgutu" : "BİLİNMİYOR", "diger_uyruk" : "", "sira_no" : 1, "ad_soyad_unvan" : "ÖRNEK KURUM", "dogum_tarihi" : ""
          }, {
            "yaptirim_turu" : "İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", "anne_adı" : "AYŞE", "baba_adı" : "ALİ",
            "karar_sayisi" : "2022-01-01 / 31700", "tckn_vkn" : "12345678901", "dogum_yeri" : "ANKARA",
            "uyrugu" : "TÜRKİYE", "diger_adlari" : "", "orgutu" : "X", "diger_uyruk" : "",
            "sira_no" : 2, "ad_soyad_unvan" : "AHMET ÖRNEK", "dogum_tarihi" : "1/1/1970"
          } ],
          "result" : null, "elapsedTime" : 0, "errors" : null
        }
        """;

    private sealed class Answering(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? Sent { get; private set; }
        public string? SentBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Sent = request;
            SentBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static MasakFreezeListSource Source(HttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new FreezeListOptions()));

    [Fact]
    public async Task TheWholeList_IsAskedForWithAnEmptySearch_AndEveryColumnIsRead()
    {
        var handler = new Answering(HttpStatusCode.OK, Answer);

        var records = await Source(handler).FetchAsync(CancellationToken.None);

        Assert.Equal(HttpMethod.Post, handler.Sent!.Method);
        Assert.Equal(new FreezeListOptions().Endpoint, handler.Sent.RequestUri!.ToString());
        Assert.Contains("\"ad\":\"\"", handler.SentBody);
        Assert.Equal(2, records.Count);
        var person = records[1];
        Assert.Equal(2, person.SourceNumber);
        Assert.Equal("AHMET ÖRNEK", person.Name);
        Assert.Equal("12345678901", person.IdentityText);
        Assert.Equal("AYŞE", person.MotherName);
        Assert.Equal("ALİ", person.FatherName);
        Assert.Equal("1/1/1970", person.BirthDate);
        Assert.Equal("İç Dondurma (6415 sayılı kanun 7. Maddesine istinaden)", person.Sanction);
    }

    [Fact]
    public async Task AnErrorStatus_Throws() =>
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Source(new Answering(HttpStatusCode.BadGateway, "{}")).FetchAsync(CancellationToken.None)
        );

    [Fact]
    public async Task AnAnswerWithoutData_IsAFormatError() =>
        await Assert.ThrowsAsync<KuyumSmart.Application.Compliance.FreezeList.FreezeListFormatException>(() =>
            Source(new Answering(HttpStatusCode.OK, """{ "statusCode": 200, "data": null }""")).FetchAsync(CancellationToken.None)
        );
}
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.MasakFreezeListSourceTests|FullyQualifiedName~Compliance.FreezeListRecordsTests"`
Expected: build FAIL.

- [ ] **Step 3: Implement**

`FreezeListRecord.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>One row of MASAK's list as the source read it — every column, as text.</summary>
public sealed record FreezeListRecord(
    int SourceNumber,
    string? Name,
    string? IdentityText,
    string? Nationality,
    string? OtherNationality,
    string? Sanction,
    string? MotherName,
    string? FatherName,
    string? BirthDate,
    string? BirthPlace,
    string? Organization,
    string? Decision,
    string? OtherNames
);
```

`IFreezeListSource.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Where the freeze list is read from — MASAK's own search endpoint today (<c>MasakFreezeListSource</c>).</summary>
/// <remarks>One seam, so a change in how the state publishes the list (the 2026 draft moving UN freezes to the Treasury,
/// or MASAK closing the endpoint for its CSV files) is a new implementation, not a new screening.</remarks>
public interface IFreezeListSource
{
    /// <summary>The whole list. Throws <see cref="HttpRequestException"/>, <see cref="TaskCanceledException"/>,
    /// <see cref="System.Text.Json.JsonException"/> or <see cref="FreezeListFormatException"/> when it cannot be had.</summary>
    Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken);
}
```

`FreezeListFormatException.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>MASAK answered, but not with a list this platform can trust. The message is English and names no person.</summary>
public sealed class FreezeListFormatException(string message) : Exception(message);
```

`FreezeListRecords.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Turns what the source read into entries — refusing the whole list rather than keeping part of one.</summary>
/// <remarks>A row this code does not understand (a fifth sanction type, a row without a name) means MASAK changed its
/// format. Half a list screened as if whole is worse than yesterday's whole list, so the refresh keeps the old one.</remarks>
public static class FreezeListRecords
{
    public static IReadOnlyList<FreezeListEntry> ToEntries(IReadOnlyList<FreezeListRecord> records)
    {
        if (records.Count == 0)
            throw new FreezeListFormatException("MASAK returned an empty list.");

        var entries = new List<FreezeListEntry>(records.Count);
        foreach (var record in records)
        {
            var section =
                SectionOf(record.Sanction)
                ?? throw new FreezeListFormatException($"Row {record.SourceNumber} has a sanction type this code does not know.");
            var name =
                Clean(record.Name) ?? throw new FreezeListFormatException($"Row {record.SourceNumber} has no name.");

            entries.Add(
                new FreezeListEntry
                {
                    SourceNumber = record.SourceNumber,
                    Section = section,
                    FullName = name,
                    OtherNames = Clean(record.OtherNames),
                    IdentityText = Clean(record.IdentityText),
                    Nationality = Clean(record.Nationality),
                    OtherNationality = Clean(record.OtherNationality),
                    BirthDate = Clean(record.BirthDate),
                    BirthPlace = Clean(record.BirthPlace),
                    MotherName = Clean(record.MotherName),
                    FatherName = Clean(record.FatherName),
                    Organization = Clean(record.Organization),
                    Decision = Clean(record.Decision),
                }
            );
        }

        if (entries.DistinctBy(e => e.SourceNumber).Count() != entries.Count)
            throw new FreezeListFormatException("MASAK returned the same row number twice.");

        return entries;
    }

    /// <summary>The section a published sanction type names. Compared folded, so İ/I and case cannot break it.</summary>
    public static FreezeListSection? SectionOf(string? published)
    {
        if (string.IsNullOrWhiteSpace(published))
            return null;

        var folded = NameKeys.Fold(published);
        if (folded.Contains("BMGK", StringComparison.Ordinal))
            return FreezeListSection.UnSecurityCouncil;
        if (folded.Contains("YABANCI ULKE", StringComparison.Ordinal))
            return FreezeListSection.ForeignRequest;
        if (folded.Contains("IC DONDURMA", StringComparison.Ordinal))
            return FreezeListSection.Domestic;
        if (folded.Contains("7262", StringComparison.Ordinal))
            return FreezeListSection.WeaponsOfMassDestruction;
        return null;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
```

`src/backend/Application/Common/Options/FreezeListOptions.cs` (komşu `InvoicingOptions` biçiminde):

```csharp
using System.ComponentModel.DataAnnotations;

namespace KuyumSmart.Application.Common.Options;

/// <summary>Where the freeze list comes from and how fresh a screening's copy must be.</summary>
public sealed class FreezeListOptions
{
    public const string SectionName = "FreezeList";

    /// <summary>MASAK's own search endpoint — the one its "Kişi Arama" form calls. Not a documented API: it may change.</summary>
    [Required, Url]
    public string Endpoint { get; init; } = "https://masak.hmb.gov.tr/portal/v2/masak/mvd/malvarligi-dondurulanlar";

    /// <summary>How long a sale waits for MASAK before screening against the copy it has. Measured 0,3 s on 2026-09-26.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:00:30")]
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);

    /// <summary>A sale asks MASAK only if nobody has in this long — also what keeps a busy counter from hammering it
    /// (back-to-back requests were seen to drop the connection).</summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:10:00")]
    public TimeSpan FreshFor { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Failed asks in a row after which the platform's alert is logged at Error.</summary>
    [Range(1, 100)]
    public int FailuresBeforeAlert { get; init; } = 3;

    /// <summary>A new list shorter than this share of the last one is refused as broken, and the old one kept.</summary>
    [Range(0.1, 1.0)]
    public double MinimumKeptShare { get; init; } = 0.8;
}
```

`src/backend/Infrastructure/Services/Compliance/MasakFreezeListSource.cs`:

```csharp
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Infrastructure.Services.Compliance;

/// <summary>Reads the freeze list from MASAK's search endpoint: an empty search answers the whole list, one request.</summary>
/// <remarks>The endpoint is what MASAK's own page calls; verified 2026-09-26 and 2026-10-12 (2.302 rows, ~146 KB
/// compressed). No resilience handler: one failed ask is answered by the copy the platform already holds, and the
/// next sale or the half-hourly job asks again.</remarks>
internal sealed class MasakFreezeListSource(HttpClient http, IOptions<FreezeListOptions> options) : IFreezeListSource
{
    private static readonly object EmptySearch = new { ad = "", uyruk = "", orgut = "", yaptirim = "" };

    public async Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync(options.Value.Endpoint, EmptySearch, cancellationToken);
        response.EnsureSuccessStatusCode();

        var answer = await response.Content.ReadFromJsonAsync<Answer>(cancellationToken);
        if (answer?.Data is not { } rows)
            throw new FreezeListFormatException("MASAK's answer carries no data array.");

        return
        [
            .. rows.Select(row => new FreezeListRecord(
                row.SiraNo,
                row.AdSoyadUnvan,
                row.TcknVkn,
                row.Uyrugu,
                row.DigerUyruk,
                row.YaptirimTuru,
                row.AnneAdi,
                row.BabaAdi,
                row.DogumTarihi,
                row.DogumYeri,
                row.Orgutu,
                row.KararSayisi,
                row.DigerAdlari
            )),
        ];
    }

    private sealed record Answer([property: JsonPropertyName("data")] IReadOnlyList<Row>? Data);

    private sealed record Row(
        [property: JsonPropertyName("sira_no")] int SiraNo,
        [property: JsonPropertyName("ad_soyad_unvan")] string? AdSoyadUnvan,
        [property: JsonPropertyName("tckn_vkn")] string? TcknVkn,
        [property: JsonPropertyName("uyrugu")] string? Uyrugu,
        [property: JsonPropertyName("diger_uyruk")] string? DigerUyruk,
        [property: JsonPropertyName("yaptirim_turu")] string? YaptirimTuru,
        [property: JsonPropertyName("anne_adı")] string? AnneAdi,
        [property: JsonPropertyName("baba_adı")] string? BabaAdi,
        [property: JsonPropertyName("dogum_tarihi")] string? DogumTarihi,
        [property: JsonPropertyName("dogum_yeri")] string? DogumYeri,
        [property: JsonPropertyName("orgutu")] string? Orgutu,
        [property: JsonPropertyName("karar_sayisi")] string? KararSayisi,
        [property: JsonPropertyName("diger_adlari")] string? DigerAdlari
    );
}
```

`src/backend/Infrastructure/Services/Compliance/ComplianceServiceExtensions.cs`:

```csharp
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Infrastructure.Services.Compliance;

internal static class ComplianceServiceExtensions
{
    internal static IServiceCollection AddComplianceInfrastructure(this IServiceCollection services)
    {
        // The refresher cancels after FreezeListOptions.Timeout; this is only the ceiling for a hung socket.
        services.AddHttpClient<IFreezeListSource, MasakFreezeListSource>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("KuyumSmart/1.0 (+https://kuyumsmart.com.tr)");
        });
        return services;
    }
}
```

`OptionsServiceExtensions.cs` zincirine `.AddValidatedOptions<FreezeListOptions>(FreezeListOptions.SectionName)` ekle.
`Infrastructure/DependencyInjection.cs` içinde diğer `Add…Infrastructure` çağrılarının yanına
`services.AddComplianceInfrastructure();` ekle. Dosyanın using'lerine `KuyumSmart.Infrastructure.Services.Compliance`
gerekir.

- [ ] **Step 4: Run tests to verify they pass** — aynı filtre, hepsi PASS.

- [ ] **Step 5: Canlı kaynağı bir kez dene (otomatik test değil, elle doğrulama)**

`curl -s -m 20 -X POST <Endpoint> -H "Content-Type: application/json" -d '{"ad":"","uyruk":"","orgut":"","yaptirim":""}' -o <scratch>/masak.json -w "%{http_code}\n"`
→ `200`. Ardından `numRows` değerini oku. Bu sayı, B4'teki `MinimumKeptShare` korumasının hangi sayıyla
karşılaştıracağını gösterir. Sonucu görev raporuna yaz.

- [ ] **Step 6: Commit** (izin varsa) — `feat(compliance): read MASAK's freeze list from its own search endpoint`

---

### Task B4: Yenileyici ve indeks önbelleği

**Files:**
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListFreshness.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListRefresher.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListIndexCache.cs`
- Modify: `src/backend/Application/DependencyInjection.cs` (kayıtlar)
- Create: `src/backend/Tests/TestSupport/FakeFreezeListSource.cs`
- Test: `src/backend/Tests/Compliance/FreezeListRefresherTests.cs`

**Interfaces:**
- Consumes: `IFreezeListSource`, `FreezeListRecords`, `FreezeListContent`, `FreezeListIndex`, `FreezeListOptions`, B1 varlıkları
- Produces:
  - `record FreezeListFreshness(int? VersionId, bool Changed, bool Stale, DateTimeOffset? LastConfirmedAt)`
  - `FreezeListRefresher.EnsureFreshAsync(TimeSpan freshFor, CancellationToken) : Task<FreezeListFreshness>`
    (Scoped)
  - `FreezeListIndexCache.GetAsync(IApplicationDbContext, CancellationToken) : Task<FreezeListIndex>` (Singleton)
  - Test desteği: `FakeFreezeListSource` (`Calls`, `Answer`, `Fail`)

- [ ] **Step 1: Write the test support and the failing tests**

`src/backend/Tests/TestSupport/FakeFreezeListSource.cs`:

```csharp
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A freeze-list source that answers what the test set, or fails the way the test asked.</summary>
internal sealed class FakeFreezeListSource : IFreezeListSource
{
    public int Calls { get; private set; }

    public IReadOnlyList<FreezeListRecord> Answer { get; set; } = [];

    public Exception? Fail { get; set; }

    public Task<IReadOnlyList<FreezeListRecord>> FetchAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Fail is { } failure ? Task.FromException<IReadOnlyList<FreezeListRecord>>(failure) : Task.FromResult(Answer);
    }

    public static FreezeListRecord Row(int number, string name, string? identity = null, string sanction = "İç Dondurma") =>
        new(number, name, identity, null, null, sanction, null, null, null, null, null, null, null);

    /// <summary>A list of <paramref name="count"/> rows, numbered from 1, with distinct names.</summary>
    public static IReadOnlyList<FreezeListRecord> List(int count) =>
        [.. Enumerable.Range(1, count).Select(i => Row(i, $"KISI {i} SOYAD"))];
}
```

`src/backend/Tests/Compliance/FreezeListRefresherTests.cs`:

```csharp
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Infrastructure.Data;
using KuyumSmart.Tests.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Tests.Compliance;

[Collection(SqlServerCollection.Name)]
public class FreezeListRefresherTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 10, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeFreezeListSource _source = new() { Answer = FakeFreezeListSource.List(10) };
    private readonly ManualTimeProvider _clock = new(Start);
    private readonly FreezeListIndexCache _cache = new();

    public Task InitializeAsync() => ResetAsync(fixture);

    public Task DisposeAsync() => Task.CompletedTask;

    internal static async Task ResetAsync(SqlServerFixture fixture)
    {
        await using var db = fixture.CreateContext();
        await db.FreezeListScreenings.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.FreezeListMatches.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.FreezeListEntries.ExecuteDeleteAsync();
        await db.FreezeListStatuses.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LastAttemptAt, (DateTimeOffset?)null)
            .SetProperty(x => x.LastConfirmedAt, (DateTimeOffset?)null)
            .SetProperty(x => x.ConsecutiveFailures, 0)
            .SetProperty(x => x.LastError, (string?)null)
            .SetProperty(x => x.LastRescannedVersionId, (int?)null));
        await db.FreezeListVersions.ExecuteDeleteAsync();
    }

    private FreezeListRefresher Refresher(ApplicationDbContext db) =>
        new(db, _source, _clock, Options.Create(new FreezeListOptions()), NullLogger<FreezeListRefresher>.Instance);

    [RequiresDockerFact]
    public async Task TheFirstAsk_StoresTheListAsAVersion()
    {
        await using var db = fixture.CreateContext();

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.True(freshness.Changed);
        Assert.False(freshness.Stale);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
        var version = await db.FreezeListVersions.SingleAsync();
        Assert.Equal(freshness.VersionId, version.Id);
        Assert.Equal(10, version.DomesticCount);
        Assert.Equal(Start, (await db.FreezeListStatuses.SingleAsync()).LastConfirmedAt);
    }

    [RequiresDockerFact]
    public async Task WithinTheFreshnessWindow_MasakIsNotAskedAgain()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(30));

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.Equal(1, _source.Calls);
        Assert.False(freshness.Changed);
    }

    [RequiresDockerFact]
    public async Task TheSameListAgain_WritesNoNewVersion_ButConfirmsIt()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(30));

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.False(freshness.Changed);
        Assert.Equal(1, await db.FreezeListVersions.CountAsync());
        Assert.Equal(Start.AddMinutes(30), (await db.FreezeListStatuses.AsNoTracking().SingleAsync()).LastConfirmedAt);
    }

    [RequiresDockerFact]
    public async Task AChangedList_ReplacesEveryRow()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(9), FakeFreezeListSource.Row(99, "YENI KISI")];

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Changed);
        Assert.Equal(2, await db.FreezeListVersions.CountAsync());
        var numbers = await db.FreezeListEntries.Select(e => e.SourceNumber).OrderBy(n => n).ToListAsync();
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 99], numbers);
    }

    [RequiresDockerFact]
    public async Task AFailedFetch_IsTriedAgainOnlyAfterTheFreshnessWindow()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Fail = new HttpRequestException("down");
        _clock.Advance(TimeSpan.FromMinutes(2));

        var first = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);
        _clock.Advance(TimeSpan.FromSeconds(20));
        var second = await Refresher(db).EnsureFreshAsync(TimeSpan.FromMinutes(1), CancellationToken.None);

        Assert.True(first.Stale);
        Assert.True(second.Stale);
        Assert.Equal(2, _source.Calls);
        var status = await db.FreezeListStatuses.AsNoTracking().SingleAsync();
        Assert.Equal(1, status.ConsecutiveFailures);
        Assert.Equal(Start, status.LastConfirmedAt);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task ASuspiciouslyShortList_IsRefused_AndTheOldOneKept()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = FakeFreezeListSource.List(7);

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Stale);
        Assert.False(freshness.Changed);
        Assert.Equal(1, await db.FreezeListVersions.CountAsync());
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task AnUnknownSanctionType_IsRefused_AndTheOldOneKept()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(10), FakeFreezeListSource.Row(11, "A B", sanction: "Yeni tür")];

        var freshness = await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        Assert.True(freshness.Stale);
        Assert.Equal(10, await db.FreezeListEntries.CountAsync());
    }

    [RequiresDockerFact]
    public async Task TheIndexCache_FollowsTheCurrentVersion()
    {
        await using var db = fixture.CreateContext();
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);
        var first = await _cache.GetAsync(db, CancellationToken.None);
        _source.Answer = [.. FakeFreezeListSource.List(10), FakeFreezeListSource.Row(11, "YENI KISI")];
        await Refresher(db).EnsureFreshAsync(TimeSpan.Zero, CancellationToken.None);

        var second = await _cache.GetAsync(db, CancellationToken.None);

        Assert.Equal(10, first.Count);
        Assert.Equal(11, second.Count);
        Assert.NotEqual(first.VersionId, second.VersionId);
        Assert.Same(second, await _cache.GetAsync(db, CancellationToken.None));
    }
}
```

`ManualTimeProvider` testlerde zaten var (`Tests/TestSupport`). Kurucu imzası farklıysa aynı dosyadaki kullanımı oku
ve ona uy.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.FreezeListRefresherTests"`
Expected: build FAIL.

- [ ] **Step 3: Implement**

`FreezeListFreshness.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>What a refresh found.</summary>
/// <param name="VersionId">The list now held — null only before the platform has ever held one.</param>
/// <param name="Changed">MASAK answered with a different list, now stored.</param>
/// <param name="Stale">MASAK could not be had, or answered with something refused; the held list is older than asked.</param>
/// <param name="LastConfirmedAt">When MASAK last answered with a list we accepted.</param>
public sealed record FreezeListFreshness(int? VersionId, bool Changed, bool Stale, DateTimeOffset? LastConfirmedAt);
```

`FreezeListRefresher.cs`:

```csharp
using System.Text.Json;
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Domain.Compliance;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Keeps the platform's copy of the freeze list current: asks MASAK, stores a changed list whole, records failures.</summary>
/// <remarks>
/// <para><b>One ask at a time, platform-wide.</b> A process-wide gate: the counter's sales, the cards being saved and the
/// half-hourly job all come through here, and a second caller finds the first one's answer instead of asking again —
/// MASAK drops connections asked back to back. One process serves the platform (IIS, in-process).</para>
/// <para><b>Asked at most once per <c>freshFor</c>, answered or not.</b> The window counts from the last <i>ask</i>, so
/// during an outage a sale waits for MASAK's timeout at most once a minute, not on every fiş.</para>
/// <para><b>Never half a list.</b> An answer that is empty, malformed or much shorter than the last one is a failure, and
/// the list held stays. A changed list replaces every row in one transaction, with its version.</para>
/// </remarks>
public sealed partial class FreezeListRefresher(
    IApplicationDbContext context,
    IFreezeListSource source,
    TimeProvider timeProvider,
    IOptions<FreezeListOptions> options,
    ILogger<FreezeListRefresher> logger
)
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<FreezeListFreshness> EnsureFreshAsync(TimeSpan freshFor, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var status = await StatusAsync(cancellationToken);
            var current = await CurrentVersionAsync(cancellationToken);
            var now = timeProvider.GetUtcNow();

            if (freshFor > TimeSpan.Zero && status.LastAttemptAt is { } asked && now - asked < freshFor)
                return new(current?.Id, false, status.ConsecutiveFailures > 0, status.LastConfirmedAt);

            IReadOnlyList<FreezeListEntry> entries;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(options.Value.Timeout);
                entries = FreezeListRecords.ToEntries(await source.FetchAsync(timeout.Token));

                if (current is not null && entries.Count < current.EntryCount * options.Value.MinimumKeptShare)
                    throw new FreezeListFormatException(
                        $"MASAK returned {entries.Count} rows where the list held {current.EntryCount}."
                    );
            }
            catch (Exception exception)
                when (!cancellationToken.IsCancellationRequested
                    && exception is HttpRequestException or TaskCanceledException or JsonException or FreezeListFormatException
                )
            {
                return await RecordFailureAsync(status, current, now, exception, cancellationToken);
            }

            var hash = FreezeListContent.Hash(entries);
            if (current?.ContentHash == hash)
            {
                status.LastAttemptAt = now;
                status.LastConfirmedAt = now;
                status.ConsecutiveFailures = 0;
                status.LastError = null;
                await context.SaveChangesAsync(cancellationToken);
                return new(current.Id, false, false, now);
            }

            var stored = await context.ExecuteInTransactionAsync(
                ct => ReplaceAsync(entries, hash, now, ct),
                cancellationToken
            );
            LogListChanged(logger, stored.Value, entries.Count);
            return new(stored.Value, true, false, now);
        }
        finally
        {
            Gate.Release();
        }
    }

    // Inside the transaction, and everything it touches read again: ExecuteInTransactionAsync clears the change
    // tracker before each attempt, so the status row read above would be detached here.
    private async Task<Result<int>> ReplaceAsync(
        IReadOnlyList<FreezeListEntry> entries,
        string hash,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        await context.FreezeListEntries.ExecuteDeleteAsync(cancellationToken);
        var fresh = entries.Select(Copy).ToList();
        context.FreezeListEntries.AddRange(fresh);
        var version = FreezeListVersion.Of(fresh, hash, now);
        context.FreezeListVersions.Add(version);

        var status = await StatusAsync(cancellationToken);
        status.LastAttemptAt = now;
        status.LastConfirmedAt = now;
        status.ConsecutiveFailures = 0;
        status.LastError = null;

        await context.SaveChangesAsync(cancellationToken);
        return version.Id;
    }

    private async Task<FreezeListFreshness> RecordFailureAsync(
        FreezeListStatus status,
        FreezeListVersion? current,
        DateTimeOffset now,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        status.LastAttemptAt = now;
        status.ConsecutiveFailures++;
        status.LastError = exception.GetType().Name + ": " + exception.Message[..Math.Min(exception.Message.Length, 900)];
        await context.SaveChangesAsync(cancellationToken);

        if (status.ConsecutiveFailures >= options.Value.FailuresBeforeAlert)
            LogRefreshFailing(logger, exception, status.ConsecutiveFailures, status.LastConfirmedAt);
        else
            LogRefreshFailed(logger, exception, status.ConsecutiveFailures);

        return new(current?.Id, false, true, status.LastConfirmedAt);
    }

    private Task<FreezeListStatus> StatusAsync(CancellationToken cancellationToken) =>
        context.FreezeListStatuses.SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);

    private Task<FreezeListVersion?> CurrentVersionAsync(CancellationToken cancellationToken) =>
        context.FreezeListVersions.AsNoTracking().OrderByDescending(v => v.Id).FirstOrDefaultAsync(cancellationToken);

    // A retried transaction adds the rows again; fresh instances keep a failed attempt's ids off them.
    private static FreezeListEntry Copy(FreezeListEntry e) =>
        new()
        {
            SourceNumber = e.SourceNumber,
            Section = e.Section,
            FullName = e.FullName,
            OtherNames = e.OtherNames,
            IdentityText = e.IdentityText,
            Nationality = e.Nationality,
            OtherNationality = e.OtherNationality,
            BirthDate = e.BirthDate,
            BirthPlace = e.BirthPlace,
            MotherName = e.MotherName,
            FatherName = e.FatherName,
            Organization = e.Organization,
            Decision = e.Decision,
        };

    [LoggerMessage(LogLevel.Information, "Freeze list changed: version {VersionId}, {EntryCount} entries")]
    private static partial void LogListChanged(ILogger logger, int versionId, int entryCount);

    [LoggerMessage(LogLevel.Warning, "Freeze list refresh failed ({Failures} in a row)")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception, int failures);

    [LoggerMessage(
        LogLevel.Error,
        "Freeze list refresh failing: {Failures} in a row, list last confirmed {LastConfirmedAt}"
    )]
    private static partial void LogRefreshFailing(
        ILogger logger,
        Exception exception,
        int failures,
        DateTimeOffset? lastConfirmedAt
    );
}
```

Yenileyici önbelleğe haber vermez: önbellek her çağrıda geçerli sürümü kendisi okur.

`FreezeListIndexCache.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>The current list, indexed once per version and held for the process — a screening never reads 2.300 rows.</summary>
/// <remarks>
/// <para>Each call asks the database one cheap question, "which version is current"; only a new answer reloads the rows.
/// A refresh needs to tell nobody: the next screening sees the new version and rebuilds.</para>
/// <para>Singleton; the caller lends its own <see cref="IApplicationDbContext"/>.</para>
/// </remarks>
public sealed class FreezeListIndexCache
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private FreezeListIndex _current = FreezeListIndex.Empty;

    public async Task<FreezeListIndex> GetAsync(IApplicationDbContext context, CancellationToken cancellationToken)
    {
        var versionId = await CurrentVersionIdAsync(context, cancellationToken);
        if (versionId == _current.VersionId)
            return _current;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (versionId == _current.VersionId)
                return _current;

            var entries = await context.FreezeListEntries.AsNoTracking().ToListAsync(cancellationToken);
            _current = new FreezeListIndex(versionId, entries);
            return _current;
        }
        finally
        {
            _gate.Release();
        }
    }

    private static Task<int?> CurrentVersionIdAsync(IApplicationDbContext context, CancellationToken cancellationToken) =>
        context.FreezeListVersions.OrderByDescending(v => v.Id).Select(v => (int?)v.Id).FirstOrDefaultAsync(cancellationToken);
}
```

`Application/DependencyInjection.cs`:

```csharp
        services.AddSingleton<FreezeListIndexCache>();
        services.AddScoped<FreezeListRefresher>();
```

- [ ] **Step 4: Run tests to verify they pass** — aynı filtre, Docker açık, 8 PASS, 0 skipped.

- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): keep the platform's copy of the freeze list current, never half a list`

---

### Task B5: Sahibe bildirim — ortak gönderici, iki yeni tür

**Files:**
- Create: `src/backend/Application/Notifications/Common/TenantOwnerNotifier.cs`
- Modify: `src/backend/Application/Marketplace/Invoicing/AutoIssue/InvoicingNotifier.cs` (ortak göndericiye devret)
- Modify: `src/backend/Domain/Notifications/NotificationType.cs`
- Modify: `src/backend/Application/Notifications/Common/NotificationPayload.cs`
- Create: `src/backend/Application/Compliance/Common/ComplianceNotifier.cs`
- Modify: `src/backend/Application/DependencyInjection.cs`
- Test: `src/backend/Tests/Notifications/NotificationPayloadTests.cs` (mevcut testlerin yeni türleri kapsadığını doğrula)
- Test: `src/backend/Tests/Compliance/ComplianceNotifierTests.cs`

**Interfaces:**
- Produces:
  - `TenantOwnerNotifier.NotifyAsync(int tenantId, NotificationType type, int referenceId, NotificationPayload payload, CancellationToken) : Task<bool>`
    — alıcı yoksa `false` döner. Scoped.
  - `NotificationType.ComplianceReviewRequested`, `NotificationType.ComplianceListUnavailable` (enum'un **sonuna**)
  - `record ComplianceReviewPayload(int MatchId) : NotificationPayload` — kind `"ComplianceReview"`
  - `record ComplianceListUnavailablePayload(DateTimeOffset? LastConfirmedAt) : NotificationPayload` — kind
    `"ComplianceListUnavailable"`
  - `ComplianceNotifier.ReviewRequestedAsync(int tenantId, int matchId, CancellationToken)`
  - `ComplianceNotifier.ListUnavailableAsync(int tenantId, DateTimeOffset? lastConfirmedAt, CancellationToken)` —
    okunmamış bir tane varken ikinciyi yazmaz

- [ ] **Step 1: Read the existing payload tests**

`src/backend/Tests/Notifications/NotificationPayloadTests.cs`'i oku. "Her `NotificationType` bir şekle sahip" ve "her
`JsonDerivedType` `ShapeOf`'ta" testleri varsa yeni türler eklenince onlar kırmızıya döner. Bu, Step 3'ün başarısız
testidir. Yoksa şu testi ekle:

```csharp
    [Theory]
    [InlineData(NotificationType.ComplianceReviewRequested, typeof(ComplianceReviewPayload))]
    [InlineData(NotificationType.ComplianceListUnavailable, typeof(ComplianceListUnavailablePayload))]
    public void TheComplianceNotifications_HaveTheirShapes(NotificationType type, Type shape) =>
        Assert.Equal(shape, NotificationPayloads.ShapeOf(type));
```

`src/backend/Tests/Compliance/ComplianceNotifierTests.cs` — SQL fixture ile. `InvoicingNotifier`'ın testi varsa
(`Tests/Marketplace/…Notifier…`) aynı kurulumu taklit et: iki tenant, birinde bir TenantAdmin ve bir StoreStaff
kullanıcısı. Kullanıcı ve rol ekleme kodunu o testten kopyala; burada yeniden icat etme. Doğrulanacaklar:

```csharp
    [RequiresDockerFact]
    public async Task AReview_IsToldToTheTenantsOwnersOnly()
    // ReviewRequestedAsync(tenantA, 5) → tenantA'nın TenantAdmin'ine 1 satır (Type=ComplianceReviewRequested,
    // ReferenceId=5), StoreStaff'a 0, tenantB'ye 0.

    [RequiresDockerFact]
    public async Task AnUnavailableList_IsToldOnce_UntilTheOwnerReadsIt()
    // ListUnavailableAsync iki kez → 1 satır; satır IsRead=true yapılınca üçüncü çağrı → 2 satır.
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Notifications|FullyQualifiedName~Compliance.ComplianceNotifierTests"`
Expected: build FAIL.

- [ ] **Step 3: Implement**

`TenantOwnerNotifier.cs`. Gövde `InvoicingNotifier.NotifyAsync`'ten taşınır, tek fark `bool` döndürmesidir:

```csharp
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Notifications.Common;

/// <summary>Tells a tenant's owners — its TenantAdmins — something, in the bell and live to an open tab.</summary>
/// <remarks>For senders with no session (a background run) as much as for ones with: the tenant is named and its users are
/// read past the tenant filter. The rows are saved here; the push goes out only after they are.</remarks>
public sealed class TenantOwnerNotifier(IApplicationDbContext context, IUserManager userManager, INotificationEventBus bus)
{
    /// <returns>Whether anyone was told — false for a tenant with no owner account.</returns>
    public async Task<bool> NotifyAsync(
        int tenantId,
        NotificationType type,
        int referenceId,
        NotificationPayload payload,
        CancellationToken cancellationToken
    )
    {
        var admins = userManager.GetUserIdsByRoleQueryable(Roles.TenantAdmin);
        var recipients = await context
            .Users.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(u => u.TenantId == tenantId && admins.Contains(u.Id))
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        if (recipients.Count == 0)
            return false;

        var rows = NotificationFanout.Rows(recipients, type, referenceId, payload, tenantId);
        context.Notifications.AddRange(rows);
        await context.SaveChangesAsync(cancellationToken);

        NotificationFanout.Publish(bus, rows);
        return true;
    }
}
```

`InvoicingNotifier`'ın kurucusu `(TenantOwnerNotifier owners)` olur. İki public metot
`owners.NotifyAsync(tenantId, …)` çağırır, özel `NotifyAsync` silinir. `InvoicingNotifier`'ı kuran testler
varsa (`grep -r "new InvoicingNotifier(" src/backend/Tests`) onları da yeni kurucuya geçir.

`NotificationType.cs` — sona ekle:

```csharp
    /// <summary>A card matched the freeze list and waits for the owner. Owners only; the text names no list.</summary>
    ComplianceReviewRequested,

    /// <summary>MASAK could not be reached; sales went on against the last list held.</summary>
    ComplianceListUnavailable,
```

`NotificationPayload.cs`:
- iki `[JsonDerivedType]` satırı ekle: `typeof(ComplianceReviewPayload), "ComplianceReview"` ve
  `typeof(ComplianceListUnavailablePayload), "ComplianceListUnavailable"`
- `using KuyumSmart.Application.Compliance.Common;` ekle
- `ShapeOf`'a iki kol ekle:

```csharp
            NotificationType.ComplianceReviewRequested => typeof(ComplianceReviewPayload),
            NotificationType.ComplianceListUnavailable => typeof(ComplianceListUnavailablePayload),
```

`src/backend/Application/Compliance/Common/ComplianceNotifier.cs`:

```csharp
using KuyumSmart.Application.Notifications.Common;
using KuyumSmart.Domain.Notifications;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>What the bell shows for a review waiting: which one to open. Never a name, a number or the word "list".</summary>
public sealed record ComplianceReviewPayload(int MatchId) : NotificationPayload;

/// <summary>What the bell shows when MASAK could not be reached: since when the list is not confirmed.</summary>
public sealed record ComplianceListUnavailablePayload(DateTimeOffset? LastConfirmedAt) : NotificationPayload;

public sealed class ComplianceNotifier(IApplicationDbContext context, TenantOwnerNotifier owners)
{
    public Task ReviewRequestedAsync(int tenantId, int matchId, CancellationToken cancellationToken) =>
        owners.NotifyAsync(
            tenantId,
            NotificationType.ComplianceReviewRequested,
            matchId,
            new ComplianceReviewPayload(matchId),
            cancellationToken
        );

    /// <summary>Once per outage: while an unread one is in the bell, a second is not written.</summary>
    public async Task ListUnavailableAsync(
        int tenantId,
        DateTimeOffset? lastConfirmedAt,
        CancellationToken cancellationToken
    )
    {
        var unread = await context
            .Notifications.IgnoreQueryFilters([QueryFilters.Tenant])
            .AnyAsync(
                n => n.TenantId == tenantId && n.Type == NotificationType.ComplianceListUnavailable && !n.IsRead,
                cancellationToken
            );
        if (unread)
            return;

        await owners.NotifyAsync(
            tenantId,
            NotificationType.ComplianceListUnavailable,
            0,
            new ComplianceListUnavailablePayload(lastConfirmedAt),
            cancellationToken
        );
    }
}
```

`Application/DependencyInjection.cs`: `services.AddScoped<TenantOwnerNotifier>();`, `services.AddScoped<ComplianceNotifier>();`.

- [ ] **Step 4: Run tests to verify they pass** — aynı filtre ve `FullyQualifiedName~Marketplace` (InvoicingNotifier
      kullanıcıları), hepsi PASS.

- [ ] **Step 5: Commit** (izin varsa) — `refactor(notifications): one sender for a tenant's owners; feat(compliance): review and outage notices`

---

### Task B6: Tarayıcı — `IComplianceScreening`

**Files:**
- Create: `src/backend/Application/Compliance/Common/IComplianceScreening.cs`
- Create: `src/backend/Application/Compliance/FreezeList/FreezeListScreener.cs`
- Modify: `src/backend/Application/DependencyInjection.cs`
- Create: `src/backend/Tests/TestSupport/FakeScreening.cs`
- Test: `src/backend/Tests/Compliance/FreezeListScreenerTests.cs`

**Interfaces:**
- Consumes: B1–B5
- Produces:
  - `interface IComplianceScreening { Task<ScreeningVerdict> ScreenAsync(int tenantId, int counterpartyId, ScreeningTrigger trigger, CancellationToken cancellationToken); }`
  - `sealed record ScreeningVerdict(bool Held) { static Clear; }`
  - Test desteği:
    - `FakeScreening`: `Holding` özelliği, `Calls` (liste `(tenantId, counterpartyId, trigger)`)
    - statik `FakeScreening.Passing()` ve `FakeScreening.Holding()`

- [ ] **Step 1: Write the test support and failing tests**

`src/backend/Tests/TestSupport/FakeScreening.cs`:

```csharp
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Tests.TestSupport;

/// <summary>A screening that answers what the test set and remembers who asked.</summary>
internal sealed class FakeScreening : IComplianceScreening
{
    public bool Hold { get; init; }

    public List<(int TenantId, int CounterpartyId, ScreeningTrigger Trigger)> Calls { get; } = [];

    public static FakeScreening Passing() => new();

    public static FakeScreening Holding() => new() { Hold = true };

    public Task<ScreeningVerdict> ScreenAsync(int tenantId, int counterpartyId, ScreeningTrigger trigger, CancellationToken cancellationToken)
    {
        Calls.Add((tenantId, counterpartyId, trigger));
        return Task.FromResult(new ScreeningVerdict(Hold));
    }
}
```

`src/backend/Tests/Compliance/FreezeListScreenerTests.cs`. Kurulum `FreezeListRefresherTests.ResetAsync`'i çağırır ve
iki tenant'ta kart açar. Kart açma kodunu `SupplierCardVisibilityTests`'ten kopyala. Bildirim için gerçek
`ComplianceNotifier` + `TenantOwnerNotifier` kullan; kullanıcı kurulumu B5 testindeki gibi. Testler:

```csharp
[Collection(SqlServerCollection.Name)]
public class FreezeListScreenerTests(SqlServerFixture fixture) : IAsyncLifetime
{
    // Kurulum: tenant 1'de "Ahmet Örnek" (NationalId 12345678901) ve "Veli Toprak" (NationalId 99999999999);
    // kaynak: Row(1, "AHMET ÖRNEK", "12345678901"), Row(2, "ORNEK KURUM") (ad-yalnız), + 8 dolgu satırı.
    // Screener'ı her testte yeni bir context ile kur: new FreezeListScreener(db, refresher, cache, notifier, clock, options).

    [RequiresDockerFact] public async Task AClearCard_IsNotHeld_AndTheScreeningIsRecorded()
    // Veli → Held=false; FreezeListScreenings'te 1 satır: TenantId 1, Trigger SaleCompletion, Held false, VersionId = mevcut.

    [RequiresDockerFact] public async Task ANumberHit_OpensAPendingReview_HoldsTheSale_AndTellsTheOwner()
    // Ahmet → Held=true; 1 FreezeListMatch: Pending, Kind Number, EntrySourceNumber 1, EntryFullName "AHMET ÖRNEK";
    // 1 Notification Type ComplianceReviewRequested, ReferenceId = match.Id.

    [RequiresDockerFact] public async Task ScreeningAgain_DoesNotOpenASecondReview_NorTellTheOwnerAgain()
    // Ahmet iki kez → 1 match, 1 notification, 2 screening, ikisi de Held.

    [RequiresDockerFact] public async Task TwoScreeningsAtOnce_OpenOneReview()
    // İki ayrı context ile Task.WhenAll(ScreenAsync, ScreenAsync) → ikisi de Held, 1 match.

    [RequiresDockerFact] public async Task AFalseMatch_IsRemembered_AndNoLongerHolds()
    // match.Decide(FalsePositive, "başka kişi", ...) kaydet; tekrar tara → Held=false, yeni match yok.

    [RequiresDockerFact] public async Task ARememberedFalseMatch_IsAskedAgain_WhenTheCardsNumberChanges()
    // FalsePositive sonrası kartın adını "Ahmet Örnekoğlu" yap (numara aynı) → yeni Pending match (CardFingerprint farklı), Held.

    [RequiresDockerFact] public async Task ARememberedFalseMatch_IsAskedAgain_WhenTheListEntryChanges()
    // FalsePositive sonrası kaynakta Row(1)'in BirthDate'ini değiştir, refresher.EnsureFreshAsync(Zero) → tara → yeni Pending.

    [RequiresDockerFact] public async Task AConfirmedMatch_KeepsHolding_UntilTheEntryLeavesTheList()
    // Confirmed → Held; kaynaktan Row(1)'i çıkar (dolguyla sayı %80'in üstünde kalsın), refresh → tara → Held=false.

    [RequiresDockerFact] public async Task AnotherTenantsCardWithTheSameNumber_IsItsOwnReview()
    // tenant 2'de aynı TC'li kart → tenant 2'de ayrı match; tenant 1'in kararı tenant 2'yi etkilemez.

    [RequiresDockerFact] public async Task AStaleList_TellsTheOwnerOnce_AndStillLetsTheSaleThrough()
    // İlk refresh başarılı; sonra source.Fail = HttpRequestException, clock +2 dk.
    // Veli için iki satış taraması (aralarına +2 dk) → ikisi de Held=false, screening.ListWasStale=true;
    // ComplianceListUnavailable bildirimi 1 tane.

    [RequiresDockerFact] public async Task AListChangedScreening_DoesNotAskMasak()
    // source.Calls'ı kaydet; ScreenAsync(..., ListChanged) → Calls değişmez.

    [RequiresDockerFact] public async Task AnUnknownOrDeletedCard_IsClear_AndRecordsNothing()
    // counterpartyId 999999 → Held=false, screening yok.
}
```

Her testin gövdesini yukarıdaki yorumun söylediği gibi yaz. Her test kendi kurulumunu yapar ve `Assert.*` kullanır.

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.FreezeListScreenerTests"`
Expected: build FAIL.

- [ ] **Step 3: Implement**

`src/backend/Application/Compliance/Common/IComplianceScreening.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Common;

/// <summary>Screens a card before a transaction with it goes through — today against MASAK's freeze list.</summary>
/// <remarks>The seam the sale, the card and the invoice call. It reaches the network, so a test hands in
/// <c>FakeScreening</c>, and a handler calls it outside any retried transaction.</remarks>
public interface IComplianceScreening
{
    Task<ScreeningVerdict> ScreenAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CancellationToken cancellationToken
    );
}

/// <param name="Held">The transaction must not go through until the owner decides — the caller answers
/// <c>ComplianceErrors.ApprovalRequired</c>.</param>
public sealed record ScreeningVerdict(bool Held)
{
    public static readonly ScreeningVerdict Clear = new(false);
}
```

`src/backend/Application/Compliance/FreezeList/FreezeListScreener.cs`:

```csharp
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Screens a card against the freeze list, opens a review for each new match, and says whether to hold.</summary>
/// <remarks>
/// <para><b>Fresh for a transaction, as is for a rescan.</b> A sale, a card save and an invoice first make sure the list
/// is at most <see cref="FreezeListOptions.FreshFor"/> old; a rescan after a list change has just read it.</para>
/// <para><b>Held while any current hit is pending or confirmed.</b> A hit the owner called "somebody else" for this card
/// as it reads holds nothing; a hit that has left the list is no hit.</para>
/// <para><b>Recorded either way.</b> Every screening is a row naming the version read, so an audit can be shown what the
/// sale was checked against.</para>
/// <para><b>A tenant's own.</b> Reads and writes name the tenant: the half-hourly rescan has no session.</para>
/// </remarks>
internal sealed class FreezeListScreener(
    IApplicationDbContext context,
    FreezeListRefresher refresher,
    FreezeListIndexCache cache,
    ComplianceNotifier notifier,
    TimeProvider timeProvider,
    IOptions<FreezeListOptions> options
) : IComplianceScreening
{
    public async Task<ScreeningVerdict> ScreenAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CancellationToken cancellationToken
    )
    {
        var freshness =
            trigger == ScreeningTrigger.ListChanged
                ? null
                : await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);

        var card = await context
            .Counterparties.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.TenantId == tenantId && c.Id == counterpartyId)
            .Select(c => new CardIdentity(c.FullName, c.NationalId, c.TaxNumber))
            .FirstOrDefaultAsync(cancellationToken);
        if (card is null)
            return ScreeningVerdict.Clear;

        var index = await cache.GetAsync(context, cancellationToken);
        var hits = index.Match(card);

        // Two screenings of one card at once both try to open the same review; the unique index lets one in and the
        // other reads it on its second pass.
        (bool Held, int? Opened) outcome;
        try
        {
            outcome = await RecordAsync(tenantId, counterpartyId, trigger, card, index.VersionId, hits, freshness, cancellationToken);
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            outcome = await RecordAsync(tenantId, counterpartyId, trigger, card, index.VersionId, hits, freshness, cancellationToken);
        }

        if (outcome.Opened is { } matchId)
            await notifier.ReviewRequestedAsync(tenantId, matchId, cancellationToken);

        if (freshness is { Stale: true } && trigger is ScreeningTrigger.SaleCompletion or ScreeningTrigger.InvoiceIssue)
            await notifier.ListUnavailableAsync(tenantId, freshness.LastConfirmedAt, cancellationToken);

        return new ScreeningVerdict(outcome.Held);
    }

    private async Task<(bool Held, int? Opened)> RecordAsync(
        int tenantId,
        int counterpartyId,
        ScreeningTrigger trigger,
        CardIdentity card,
        int? versionId,
        IReadOnlyList<FreezeListHit> hits,
        FreezeListFreshness? freshness,
        CancellationToken cancellationToken
    )
    {
        var now = timeProvider.GetUtcNow();
        var known =
            hits.Count == 0
                ? []
                : await context
                    .FreezeListMatches.IgnoreQueryFilters([QueryFilters.Tenant])
                    .Where(m =>
                        m.TenantId == tenantId && m.CounterpartyId == counterpartyId && m.CardFingerprint == card.Fingerprint
                    )
                    .ToListAsync(cancellationToken);

        var held = false;
        FreezeListMatch? firstOpened = null;
        foreach (var hit in hits)
        {
            var match = known.FirstOrDefault(m =>
                m.EntrySourceNumber == hit.Entry.SourceNumber && m.EntryFingerprint == hit.EntryFingerprint
            );
            if (match is null)
            {
                match = FreezeListMatch.Open(tenantId, counterpartyId, hit.Entry, hit.Kind, hit.EntryFingerprint, card.Fingerprint, now);
                context.FreezeListMatches.Add(match);
                firstOpened ??= match;
            }

            held |= match.Holds;
        }

        context.FreezeListScreenings.Add(
            new FreezeListScreening
            {
                TenantId = tenantId,
                CounterpartyId = counterpartyId,
                VersionId = versionId,
                ScreenedAt = now,
                Trigger = trigger,
                Held = held,
                ListWasStale = freshness?.Stale ?? false,
            }
        );
        await context.SaveChangesAsync(cancellationToken);
        return (held, firstOpened?.Id);
    }
}
```

`Application/DependencyInjection.cs`: `services.AddScoped<IComplianceScreening, FreezeListScreener>();`.

- [ ] **Step 4: Run tests to verify they pass** — aynı filtre, 12 PASS, 0 skipped.

- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): screen a card against the freeze list and hold it for the owner`

---

### Task B7: Fiş, kart ve faturaya bağla

**Files:**
- Modify: `src/backend/Application/Sales/CompleteSale/CompleteSaleDocumentCommand.cs` (Handle başı)
- Modify: `src/backend/Application/Counterparties/CreateCounterparty/CreateCounterpartyCommand.cs`
- Modify: `src/backend/Application/Counterparties/UpdateCounterparty/UpdateCounterpartyCommand.cs`
- Modify: `src/backend/Application/Sales/Invoicing/IssueSaleInvoice/IssueSaleInvoiceCommand.cs`
- Modify: the 5 test files that build those handlers (`CompleteSaleTransactionTests`, `CompleteSaleRateTests`,
  `CompleteSaleMixedKindsTests`, `Sales/Invoicing/SaleInvoiceRequestTests`, `Counterparties/SupplierCardVisibilityTests`)
- Test: `src/backend/Tests/Compliance/ScreeningWiringTests.cs`

**Interfaces:**
- Consumes:
  - `IComplianceScreening`, `ScreeningVerdict` (B6)
  - `ComplianceErrors.ApprovalRequired` (B1)
  - `FakeScreening` (B6)
- Produces:
  - Dört handler'ın kurucusuna `IComplianceScreening screening` eklenir. Kart handler'larına ayrıca bir `ILogger<…>`
    eklenir.
  - Davranış:
    - müşterili fiş → `SaleCompletion`
    - kart oluşturma ya da ad/TC/VKN değişikliği → `CardSaved`, kaydı engellemez
    - fatura → `InvoiceIssue`

- [ ] **Step 1: Write the failing tests**

`src/backend/Tests/Compliance/ScreeningWiringTests.cs` — SQL fixture'lı. Satış kurulumunu (`VaultId`, bir drawer, bir
ürün, `RateLockId`, ödeme) `CompleteSaleTransactionTests`'teki en küçük başarılı fişten kopyala. Testler:

```csharp
    [RequiresDockerFact] public async Task AFisWithACustomer_IsScreened_BeforeAnythingIsWritten()
    // FakeScreening.Passing() ile müşterili fiş → başarı; screening.Calls = [(tenant, cpId, SaleCompletion)].

    [RequiresDockerFact] public async Task AHeldCustomer_GetsApprovalRequired_AndNoFisIsWritten()
    // FakeScreening.Holding() → Result.Error == ComplianceErrors.ApprovalRequired; SaleDocuments sayısı değişmez,
    // ürün satılmış işaretlenmez, kasa hareketi yok.

    [RequiresDockerFact] public async Task AFisWithoutACustomer_IsNotScreened()
    // CounterpartyId null, tam ödenmiş fiş → başarı; screening.Calls boş.

    [RequiresDockerFact] public async Task AFisAlreadyWrittenUnderItsLock_IsAnsweredWithoutScreening()
    // Passing ile fişi yaz; aynı komutu Holding bir screening'le tekrar gönder → aynı fiş id'si, Calls boş.

    [RequiresDockerFact] public async Task ANewCard_IsScreened_AndSavedEvenWhenHeld()
    // Create handler + FakeScreening.Holding() → başarı (kart kaydedildi), Calls = [(tenant, newId, CardSaved)].

    [RequiresDockerFact] public async Task AnEditedCard_IsScreenedOnlyWhenItsNameOrNumbersChange()
    // Update: yalnız telefon değişti → Calls boş; NationalId değişti → 1 çağrı; FullName değişti → 1 çağrı daha.

    [RequiresDockerFact] public async Task AnInvoiceForAHeldCustomer_GetsApprovalRequired_AndNothingIsSent()
    // SaleInvoiceRequestTests'teki kurulumu kopyala (FakePayFlex). Holding → ApprovalRequired, FakePayFlex çağrılmadı.
```

- [ ] **Step 2: Run tests to verify they fail**

Run: `dotnet test src/backend/Tests --artifacts-path <alt> --filter "FullyQualifiedName~Compliance.ScreeningWiringTests"`
Expected: build FAIL (kurucular parametre almıyor).

- [ ] **Step 3: Wire the sale**

`CompleteSaleDocumentCommandHandler` kurucusuna `IComplianceScreening screening` ekle (`logger`'dan önce).
`Handle`'ın başında, boş-fiş kontrolünden hemen sonra:

```csharp
        // A fiş that names a customer is screened before anything is written: a match holds the sale for the owner
        // (6415 md. 13/1 — no transaction with a listed person). Out here, not in WriteDrawerAsync: the screening may
        // ask MASAK, and the transaction below is replayed on a transient fault. A fiş already written under this lock
        // is the same request sent again and is answered with that fiş, unscreened — it went through when it was sent.
        if (request.CounterpartyId is { } counterpartyId && await WrittenUnderLockAsync(cancellationToken) is null)
        {
            var verdict = await screening.ScreenAsync(
                currentUser.TenantId!.Value,
                counterpartyId,
                ScreeningTrigger.SaleCompletion,
                cancellationToken
            );
            if (verdict.Held)
                return Result.Failure<int>(ComplianceErrors.ApprovalRequired);
        }
```

`WrittenUnderLockAsync` aynı metodun yerel fonksiyonudur ve bu noktadan çağrılabilir. Using'ler:
`KuyumSmart.Application.Compliance.Common`, `KuyumSmart.Domain.Compliance`.

- [ ] **Step 4: Wire the card**

`CreateCounterpartyCommandHandler`:
- kurucuya `IComplianceScreening screening, ILogger<CreateCounterpartyCommandHandler> logger` ekle,
- `ExecuteInTransactionAsync` başarıyla dönünce yeni kartın id'siyle tara:

```csharp
        if (created.IsSuccess)
            await ScreenQuietlyAsync(created.Value, cancellationToken);
        return created;
```

Burada `created`, handler'ın `ExecuteInTransactionAsync` sonucunu tuttuğu değişkendir. Mevcut kod sonucu doğrudan
`return` ediyorsa önce bir değişkene al.

Özel yardımcı:

```csharp
    // A card is screened when it is saved, so a match is waiting for the owner before the customer's first sale. Saving
    // the card is not held — the card is not a transaction; the sale it is used in is. A screening that fails here is
    // logged and dropped: the sale screens the card again.
    private async Task ScreenQuietlyAsync(int counterpartyId, CancellationToken cancellationToken)
    {
        try
        {
            await screening.ScreenAsync(currentUser.TenantId!.Value, counterpartyId, ScreeningTrigger.CardSaved, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogScreeningFailed(logger, exception, counterpartyId);
        }
    }

    [LoggerMessage(LogLevel.Warning, "Screening card {CounterpartyId} on save failed; its next sale screens it")]
    private static partial void LogScreeningFailed(ILogger logger, Exception exception, int counterpartyId);
```

Sınıf `partial` olur.

`UpdateCounterpartyCommandHandler`: aynı yardımcı (kopyası). Atamalardan önce
`var identityChanged = counterparty.FullName != request.FullName.Trim() || counterparty.NationalId != request.NationalId?.Trim() || counterparty.TaxNumber != request.TaxNumber?.Trim();`
yaz. `SaveChangesAsync`'ten sonra `if (identityChanged) await ScreenQuietlyAsync(counterparty.Id, cancellationToken);`.
Mevcut kod `FullName`'i trim'liyorsa karşılaştırma da aynı biçimde trim'li olmalı. Dosyada nasıl atandığını oku ve
birebir aynısını yap.

Yardımcı iki handler'da aynı. Ortak bir statik sınıfa (`Counterparties/Common/CardScreening.cs`) taşımak da doğru
olur: `public static async Task ScreenQuietlyAsync(IComplianceScreening screening, ILogger logger, int tenantId, int counterpartyId, CancellationToken ct)`.
Bunu tercih et ve iki handler da onu çağırsın. `LoggerMessage` o statik sınıfta durur.

- [ ] **Step 5: Wire the invoice**

`IssueSaleInvoiceCommandHandler` kurucusuna `IComplianceScreening screening` ekle.
`var (document, counterparty, coinCodes) = sale.Value;` satırından hemen sonra:

```csharp
        // An invoice is a transaction with the buyer too: screened before it is sent, held like a sale.
        if (counterparty is not null)
        {
            var verdict = await screening.ScreenAsync(tenantId, counterparty.Id, ScreeningTrigger.InvoiceIssue, cancellationToken);
            if (verdict.Held)
                return Result.Failure<SaleInvoiceDto>(ComplianceErrors.ApprovalRequired);
        }
```

- [ ] **Step 6: Update the existing tests that build these handlers**

Beş dosyada `new …Handler(` çağrılarına `FakeScreening.Passing()` ekle. Gerekiyorsa
`NullLogger<…>.Instance` de ekle. Kurucu sırasına uy.

- [ ] **Step 7: Run tests** — `ScreeningWiringTests` ile birlikte `FullyQualifiedName~Sales` ve
      `FullyQualifiedName~Counterparties` çalıştırılır. Hepsi PASS olmalı.

- [ ] **Step 8: Commit** (izin varsa) — `feat(compliance): screen the customer before a fiş, a card save and an invoice`

---

### Task B8: Yarım saatlik iş ve açık ilişki taraması

**Files:**
- Create: `src/backend/Application/Compliance/FreezeList/OpenRelationshipRescan.cs`
- Create: `src/backend/Infrastructure/Services/Background/FreezeListRefreshJob.cs`
- Modify: `src/backend/Infrastructure/Services/Background/RecurringJobsKeeper.cs`
- Modify: `src/backend/Infrastructure/Services/Compliance/ComplianceServiceExtensions.cs` (`AddScoped<FreezeListRefreshJob>()`)
- Modify: `src/backend/Application/DependencyInjection.cs` (`AddScoped<OpenRelationshipRescan>()`)
- Test: `src/backend/Tests/Compliance/OpenRelationshipRescanTests.cs`

**Interfaces:**
- Produces:
  - `OpenRelationshipRescan.CatchUpAsync(CancellationToken) : Task<int>` — o sürüm için tarama yapılmadıysa cari
    bakiyesi sıfırdan farklı her kartı (tüm tenant'lar) `ListChanged` ile tarar. Ardından
    `FreezeListStatus.LastRescannedVersionId`'yi günceller. Taranan kart sayısını döner.
  - `FreezeListRefreshJob.RunAsync(CancellationToken)`, `RecurringJobId = "freeze-list-refresh"`,
    `Schedule = "*/30 * * * *"`

**Neden sürüm, "Changed" değil.** Listenin değiştiğini ilk gören bazen bir satıştır, işin kendisi değil. Satış
yenilemeyi yaptığında iş "değişmedi" görür ve tarama hiç olmaz. Bu yüzden tarama "en son hangi sürüm için tarandı"
sorusuna bağlıdır, yenilemenin sonucuna değil. Belge "hemen" der; burada "en geç 30 dakika içinde" olur, B17'de
belgeye yazılır. 6415 md. 12/3'ün süresi 30 gündür.

**Emanet ve açık iş yok.** Sistemde emanet ya da teslim edilmemiş iş kaydı yoktur (12.10.2026 taraması). "Açık
ilişki" yalnız sıfırdan farklı cari bakiyedir. Belgeye B17'de yazılır.

- [ ] **Step 1: Write the failing tests**

`OpenRelationshipRescanTests` (SQL). İki tenant kur. Her birinde:
- bakiyesi sıfır bir kart,
- bakiyesi `+500 TRY` olan bir kart (TC'si listede),
- bakiyesi `-2 PureGoldGram` olan bir kart.

Bakiye satırlarını `CurrentAccount` + `CurrentAccountBalance` ile doğrudan ekle. Kurulum örneği
`DeleteCounterparty` ya da `CurrentAccounts` testlerinde var.

```csharp
    [RequiresDockerFact] public async Task AfterANewVersion_EveryCardWithAnOpenBalance_IsScreened_InEveryTenant()
    // refresher.EnsureFresh(Zero) → CatchUpAsync → 4 (iki tenant × iki açık kart); screenings Trigger=ListChanged;
    // listede olan kart için Pending match; status.LastRescannedVersionId = current version.

    [RequiresDockerFact] public async Task TheSameVersion_IsNotRescannedTwice()
    // CatchUpAsync iki kez → ikincisi 0.

    [RequiresDockerFact] public async Task ASettledCard_IsNotRescanned()
    // bakiyesi sıfır kart için screening yok.

    [RequiresDockerFact] public async Task WithNoListYet_NothingIsScanned()
    // versiyon yokken → 0, status değişmez.
```

- [ ] **Step 2: Run to verify failure** — build FAIL.

- [ ] **Step 3: Implement**

`OpenRelationshipRescan.cs`:

```csharp
using KuyumSmart.Application.Compliance.Common;
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.FreezeList;

/// <summary>Screens, once per list version, every card a tenant has an open account with — in every tenant.</summary>
/// <remarks>
/// <para><b>Who.</b> A card with any non-zero balance, in any unit: the tenant owes them or they owe the tenant. 6415 md. 12/3
/// gives whoever has a claim on or a debt to a listed person 30 days from the Gazette to report it, and md. 13/1 forbids
/// handing them what is theirs. A card with a closed account is screened when it next comes in. The platform keeps no
/// custody (emanet) or undelivered work, so a balance is the whole of an "open relationship" here.</para>
/// <para><b>When.</b> Keyed by version, not by who noticed the change: the counter often sees a new list before the
/// half-hourly job does, and a rescan tied to "this refresh changed something" would then never run.</para>
/// </remarks>
public sealed class OpenRelationshipRescan(IApplicationDbContext context, IComplianceScreening screening)
{
    public async Task<int> CatchUpAsync(CancellationToken cancellationToken)
    {
        var currentVersionId = await context
            .FreezeListVersions.OrderByDescending(v => v.Id)
            .Select(v => (int?)v.Id)
            .FirstOrDefaultAsync(cancellationToken);
        var status = await context.FreezeListStatuses.AsNoTracking().SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);
        if (currentVersionId is null || status.LastRescannedVersionId == currentVersionId)
            return 0;

        var cards = await context
            .Counterparties.IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(c => c.CurrentAccount!.Balances.Any(b => b.Balance != 0))
            .Select(c => new { c.TenantId, c.Id })
            .ToListAsync(cancellationToken);

        foreach (var card in cards)
        {
            context.ChangeTracker.Clear();
            await screening.ScreenAsync(card.TenantId, card.Id, ScreeningTrigger.ListChanged, cancellationToken);
        }

        await context
            .FreezeListStatuses.Where(s => s.Id == FreezeListStatus.SingletonId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastRescannedVersionId, currentVersionId), cancellationToken);
        return cards.Count;
    }
}
```

`FreezeListRefreshJob.cs` (Infrastructure, `CreditExpirySweeper` biçiminde):

```csharp
using Hangfire;
using KuyumSmart.Application.Compliance.FreezeList;

namespace KuyumSmart.Infrastructure.Services.Background;

/// <summary>Every half hour: ask MASAK for the list, then screen the open accounts against any version not yet screened.</summary>
/// <remarks>The counter refreshes on its own before each sale; this keeps the list moving when nobody sells and catches
/// the cards that never come in. One run at a time; a failed run waits for the next tick rather than retrying.</remarks>
[AutomaticRetry(Attempts = 0)]
[DisableConcurrentExecution(timeoutInSeconds: 10 * 60)]
public sealed class FreezeListRefreshJob(FreezeListRefresher refresher, OpenRelationshipRescan rescan)
{
    public const string RecurringJobId = "freeze-list-refresh";

    public const string Schedule = "*/30 * * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await refresher.EnsureFreshAsync(TimeSpan.Zero, cancellationToken);
        await rescan.CatchUpAsync(cancellationToken);
    }
}
```

`RecurringJobsKeeper`:
- `ExecuteAsync`'in başında, `CreditExpirySweeper` enqueue'sunun yanına şunu ekle:
  `jobs.Enqueue<FreezeListRefreshJob>(job => job.RunAsync(CancellationToken.None));`. Uygulama açılınca liste beklemeden
  gelir ve ilk kurulumda bütün açık cariler taranır.
- `Register()` içine şunu ekle:

```csharp
        // MASAK's freeze list, and the open accounts screened against each new version of it.
        recurringJobs.AddOrUpdate<FreezeListRefreshJob>(
            FreezeListRefreshJob.RecurringJobId,
            job => job.RunAsync(CancellationToken.None),
            FreezeListRefreshJob.Schedule
        );
```

Kayıtlar:
- `ComplianceServiceExtensions.AddComplianceInfrastructure` içine `services.AddScoped<FreezeListRefreshJob>();` ekle.
- `Application/DependencyInjection.cs` içine `services.AddScoped<OpenRelationshipRescan>();` ekle.

- [ ] **Step 4: Run tests** — `FullyQualifiedName~Compliance` hepsi PASS.

- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): refresh the list every half hour and screen the open accounts against each new version`

---

### Task B9: Sahibin inceleme uçları

**Files:**
- Create: `src/backend/Application/Compliance/Reviews/ComplianceAccess.cs`
- Create: `src/backend/Application/Compliance/Reviews/ReviewDtos.cs`
- Create: `src/backend/Application/Compliance/Reviews/BusinessDays.cs`
- Create: `src/backend/Application/Compliance/Reviews/GetFreezeListMatches/GetFreezeListMatchesQuery.cs`
- Create: `src/backend/Application/Compliance/Reviews/GetFreezeListMatch/GetFreezeListMatchQuery.cs`
- Create: `src/backend/Application/Compliance/Reviews/DecideFreezeListMatch/DecideFreezeListMatchCommand.cs`
- Create: `src/backend/Application/Compliance/Reviews/DecideFreezeListMatch/DecideFreezeListMatchCommandValidator.cs`
- Create: `src/backend/Application/Compliance/Reviews/GetFreezeListState/GetFreezeListStateQuery.cs`
- Create: `src/backend/Application/Compliance/Reviews/RefreshFreezeList/RefreshFreezeListCommand.cs`
- Create: `src/backend/Api/Endpoints/Compliance.cs`
- Modify: `AppTranslations.{tr,en,de}.json` (doğrulayıcı mesajı gerekiyorsa)
- Test: `src/backend/Tests/Compliance/ReviewTests.cs`, `src/backend/Tests/Compliance/BusinessDaysTests.cs`

**Interfaces:**
- Produces (OpenAPI'ye çıkar, operationId = metot adı):
  - `GET /api/Compliance/matches?Status=&PageNumber=&PageSize=` → `PaginatedList<FreezeListMatchListItemDto>` (`GetFreezeListMatches`)
  - `GET /api/Compliance/matches/{id}` → `FreezeListMatchDto` (`GetFreezeListMatch`)
  - `POST /api/Compliance/matches/{id}/decision` gövde `DecideFreezeListMatchCommand` → 204 (`DecideFreezeListMatch`)
  - `GET /api/Compliance/freeze-list` → `FreezeListStateDto` (`GetFreezeListState`)
  - `POST /api/Compliance/freeze-list/refresh` → `FreezeListStateDto` (`RefreshFreezeList`)
  - DTO'lar aşağıda.

- [ ] **Step 1: Write the failing tests**

`BusinessDaysTests`:

```csharp
using KuyumSmart.Application.Compliance.Reviews;

namespace KuyumSmart.Tests.Compliance;

public class BusinessDaysTests
{
    [Theory]
    [InlineData("2026-10-12", 10, "2026-10-26")] // Monday + 10 working days
    [InlineData("2026-10-16", 1, "2026-10-19")]  // Friday + 1 → Monday
    [InlineData("2026-10-17", 1, "2026-10-19")]  // Saturday + 1 → Monday
    public void AddingWorkingDays_SkipsWeekends(string start, int days, string expected) =>
        Assert.Equal(DateOnly.Parse(expected), BusinessDays.After(DateOnly.Parse(start), days));
}
```

`ReviewTests` (SQL). `FakeCurrentUser` ile:
- sahip: `new FakeCurrentUser { TenantId = 1, UserId = 11 }` — varsayılanı TenantAdmin
- impersonation: `ImpersonatorId = 99`

Eşleşmeleri doğrudan `FreezeListMatch.Open` ile yaz.

```csharp
    [RequiresDockerFact] public async Task TheList_ShowsOnlyThisTenantsReviews_PendingFirst_NewestFirst()
    [RequiresDockerFact] public async Task TheList_FiltersByStatus()
    [RequiresDockerFact] public async Task OneReview_ShowsTheCardAndTheEntrySideBySide()
    // Card.FullName/NationalId ve Entry.FullName/IdentityText/Section dolu; Duties null (Pending).
    [RequiresDockerFact] public async Task AnotherTenantsReview_IsNotFound()
    [RequiresDockerFact] public async Task AnImpersonatedSession_IsRefused_OnEveryReviewRequest()
    // Get list, get one, decide → üçü de ComplianceErrors.NotWhileImpersonating.
    [RequiresDockerFact] public async Task SayingSomebodyElse_NeedsAReason()
    // validator: Decision FalsePositive, Reason "" → FieldValidation "Reason"; Confirmed + null → valid.
    [RequiresDockerFact] public async Task ADecision_IsRecordedWithTheOwnersName_AndCannotBeChanged()
    [RequiresDockerFact] public async Task AConfirmedMatch_ListsTheDuties()
    // Domestic section, FirstSeenAt Pazartesi 12.10.2026 09:00 UTC → Duties.ReportBy 2026-10-26, ReportImmediately false,
    // CashPaymentsForbidden true; kartın bakiyesi açıksa ReportClaimsWithin30Days true.
    [RequiresDockerFact] public async Task AConfirmedUnSecurityCouncilMatch_IsReportedImmediately()
    // Section UnSecurityCouncil → ReportImmediately true, ReportBy null.
```

- [ ] **Step 2: Run to verify failure** — build FAIL.

- [ ] **Step 3: Implement the application side**

`ComplianceAccess.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>Who may read a review: the tenant's owner in their own session — never a SuperAdmin wearing the owner's account.</summary>
/// <remarks>The endpoint already admits TenantAdmins only. An impersonated session is an owner's account in someone
/// else's hands; a review can lead to a suspicious-transaction report, whose existence may be told to nobody
/// (5549 md. 4/2, Tedbirler md. 29).</remarks>
internal static class ComplianceAccess
{
    public static Error? Refusal(ICurrentUser user) =>
        user.ImpersonatorId is not null ? ComplianceErrors.NotWhileImpersonating : null;
}
```

`BusinessDays.cs`:

```csharp
namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>Working days after a date — weekends skipped. Public holidays are not known here, so a deadline drawn with
/// this is never later than the law's.</summary>
public static class BusinessDays
{
    public static DateOnly After(DateOnly start, int days)
    {
        var day = start;
        while (days > 0)
        {
            day = day.AddDays(1);
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                days--;
        }

        return day;
    }
}
```

`ReviewDtos.cs`:

```csharp
using KuyumSmart.Domain.Compliance;
using KuyumSmart.Domain.Counterparties;

namespace KuyumSmart.Application.Compliance.Reviews;

/// <summary>A row of the owner's review list.</summary>
public sealed record FreezeListMatchListItemDto(
    int Id,
    int CounterpartyId,
    string CounterpartyName,
    FreezeListMatchKind Kind,
    FreezeListSection EntrySection,
    FreezeListMatchStatus Status,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset? DecidedAt
);

/// <summary>One review: the tenant's card beside the list's entry, the decision, and what a confirmed match obliges.</summary>
public sealed record FreezeListMatchDto(
    int Id,
    FreezeListMatchKind Kind,
    FreezeListMatchStatus Status,
    DateTimeOffset FirstSeenAt,
    MatchedCardDto Card,
    FreezeListEntryDto Entry,
    MatchDecisionDto? Decision,
    MatchDutiesDto? Duties
);

public sealed record MatchedCardDto(
    int Id,
    string FullName,
    CounterpartyType Type,
    string? NationalId,
    string? TaxNumber,
    string? City,
    bool HasOpenBalance
);

/// <summary>The entry as it read when it matched — or, on the platform screen, as the list holds it now.</summary>
public sealed record FreezeListEntryDto(
    int SourceNumber,
    FreezeListSection Section,
    string FullName,
    string? OtherNames,
    string? IdentityText,
    string? Nationality,
    string? BirthDate,
    string? BirthPlace,
    string? MotherName,
    string? FatherName,
    string? Organization,
    string? Decision
);

public sealed record MatchDecisionDto(string DecidedByFullName, DateTimeOffset DecidedAt, string? Reason);

/// <summary>What the owner must do about a confirmed match. The platform does none of it — MASAK has no API.</summary>
/// <param name="ReportImmediately">A UN Security Council entry: report "ivedilikle" (MASAK Genel Tebliği 34 md. 5).</param>
/// <param name="ReportBy">Otherwise the last day for the ŞİB, ten working days from the match (Tedbirler md. 28/2),
/// weekends skipped, public holidays not — so never later than the law's.</param>
/// <param name="ReportClaimsWithin30Days">The card has an open balance: a claim or debt to report within 30 days of the
/// Gazette (6415 md. 12/3).</param>
/// <param name="CashPaymentsForbidden">Any payment to them only to their own bank account (6415 md. 13/5).</param>
public sealed record MatchDutiesDto(
    bool ReportImmediately,
    DateOnly? ReportBy,
    bool ReportClaimsWithin30Days,
    bool CashPaymentsForbidden
);

/// <summary>How the tenant's copy of the list stands — for the owner's page; no list content.</summary>
public sealed record FreezeListStateDto(DateTimeOffset? LastConfirmedAt, bool Unavailable);
```

`GetFreezeListMatchesQuery.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;

/// <summary>The tenant's reviews, waiting ones first, newest first.</summary>
public sealed record GetFreezeListMatchesQuery
    : QueryParamsBase,
        IQuery<PaginatedList<FreezeListMatchListItemDto>>,
        ITenantScoped
{
    public FreezeListMatchStatus? Status { get; init; }
}

internal sealed class GetFreezeListMatchesQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListMatchesQuery, PaginatedList<FreezeListMatchListItemDto>>
{
    public async Task<Result<PaginatedList<FreezeListMatchListItemDto>>> Handle(
        GetFreezeListMatchesQuery request,
        CancellationToken cancellationToken
    )
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<PaginatedList<FreezeListMatchListItemDto>>(refusal);

        return await context
            .FreezeListMatches.WhereIf(request.Status, m => m.Status == request.Status!.Value)
            .OrderBy(m => m.Status)
            .ThenByDescending(m => m.Created)
            .ThenBy(m => m.Id)
            .Join(
                context.Counterparties.WithDeleted(),
                m => m.CounterpartyId,
                c => c.Id,
                (m, c) => new FreezeListMatchListItemDto(
                    m.Id,
                    m.CounterpartyId,
                    c.FullName,
                    m.Kind,
                    m.EntrySection,
                    m.Status,
                    m.FirstSeenAt,
                    m.DecidedAt
                )
            )
            .PageByAsync(request, cancellationToken);
    }
}
```

`Status` enum değerleri sırası Pending=1 < FalsePositive=2 < Confirmed=3 olduğundan `OrderBy(m => m.Status)` bekleyenleri
öne alır. `Join` sıralamayı bozuyorsa sıralamayı `Join`'den sonra, projeksiyon üzerinde yap. DTO'ya bir `Status` ve
`FirstSeenAt` zaten var, `ThenBy(dto => dto.Id)` ile bitir. SQL'i bir testle doğrula.

`GetFreezeListMatchQuery.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatch;

public sealed record GetFreezeListMatchQuery(int Id) : IQuery<FreezeListMatchDto>, ITenantScoped;

internal sealed class GetFreezeListMatchQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListMatchQuery, FreezeListMatchDto>
{
    private const int ReportWithinWorkingDays = 10;

    public async Task<Result<FreezeListMatchDto>> Handle(GetFreezeListMatchQuery request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListMatchDto>(refusal);

        var match = await context.FreezeListMatches.AsNoTracking().FirstOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (match is null)
            return Result.Failure<FreezeListMatchDto>(ComplianceErrors.MatchNotFound(request.Id));

        var card = await context
            .Counterparties.WithDeleted()
            .Where(c => c.Id == match.CounterpartyId)
            .Select(c => new MatchedCardDto(
                c.Id,
                c.FullName,
                c.Type,
                c.NationalId,
                c.TaxNumber,
                c.City,
                c.CurrentAccount != null && c.CurrentAccount.Balances.Any(b => b.Balance != 0)
            ))
            .SingleAsync(cancellationToken);

        return new FreezeListMatchDto(
            match.Id,
            match.Kind,
            match.Status,
            match.FirstSeenAt,
            card,
            new FreezeListEntryDto(
                match.EntrySourceNumber,
                match.EntrySection,
                match.EntryFullName,
                match.EntryOtherNames,
                match.EntryIdentityText,
                match.EntryNationality,
                match.EntryBirthDate,
                match.EntryBirthPlace,
                match.EntryMotherName,
                match.EntryFatherName,
                match.EntryOrganization,
                match.EntryDecision
            ),
            match.DecidedAt is { } decidedAt
                ? new MatchDecisionDto(match.DecidedByFullName ?? string.Empty, decidedAt, match.DecisionReason)
                : null,
            match.Status == FreezeListMatchStatus.Confirmed ? DutiesOf(match, card.HasOpenBalance) : null
        );
    }

    // Counted from when the match was first seen — the earliest a suspicion can be said to have arisen.
    private static MatchDutiesDto DutiesOf(FreezeListMatch match, bool hasOpenBalance)
    {
        var immediately = match.EntrySection == FreezeListSection.UnSecurityCouncil;
        var seen = DateOnly.FromDateTime(match.FirstSeenAt.AtTenant().DateTime);
        return new MatchDutiesDto(
            immediately,
            immediately ? null : BusinessDays.After(seen, ReportWithinWorkingDays),
            hasOpenBalance,
            CashPaymentsForbidden: true
        );
    }
}
```

`DecideFreezeListMatchCommand.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;

/// <param name="Reason">Required when the owner says "somebody else": kept eight years, shown to an auditor.</param>
public sealed record DecideFreezeListMatchCommand(int Id, FreezeListMatchDecision Decision, string? Reason)
    : ICommand,
        ITenantScoped;

internal sealed class DecideFreezeListMatchCommandHandler(
    IApplicationDbContext context,
    ICurrentUser currentUser,
    TimeProvider timeProvider
) : ICommandHandler<DecideFreezeListMatchCommand>
{
    public async Task<Result> Handle(DecideFreezeListMatchCommand request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure(refusal);

        var match = await context.FreezeListMatches.FirstOrDefaultAsync(m => m.Id == request.Id, cancellationToken);
        if (match is null)
            return Result.Failure(ComplianceErrors.MatchNotFound(request.Id));

        var decided = match.Decide(
            request.Decision,
            request.Reason,
            currentUser.UserId!.Value,
            currentUser.FullName,
            timeProvider.GetUtcNow()
        );
        if (decided.IsFailure)
            return decided;

        await context.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
```

`DecideFreezeListMatchCommandValidator.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;

public class DecideFreezeListMatchCommandValidator : AbstractValidator<DecideFreezeListMatchCommand>
{
    public DecideFreezeListMatchCommandValidator(ILocalizer localizer)
    {
        RuleFor(x => x.Id).GreaterThan(0).WithName(localizer["PropertyName.Id"]);
        RuleFor(x => x.Decision).IsInEnum();
        RuleFor(x => x.Reason)
            .NotEmpty()
            .When(x => x.Decision == FreezeListMatchDecision.FalsePositive)
            .WithName(localizer["PropertyName.DecisionReason"]);
        RuleFor(x => x.Reason).MaximumLength(1000).WithName(localizer["PropertyName.DecisionReason"]);
    }
}
```

`GetFreezeListStateQuery.cs`:

```csharp
using KuyumSmart.Domain.Compliance;

namespace KuyumSmart.Application.Compliance.Reviews.GetFreezeListState;

public sealed record GetFreezeListStateQuery : IQuery<FreezeListStateDto>, ITenantScoped;

internal sealed class GetFreezeListStateQueryHandler(IApplicationDbContext context, ICurrentUser currentUser)
    : IQueryHandler<GetFreezeListStateQuery, FreezeListStateDto>
{
    public async Task<Result<FreezeListStateDto>> Handle(GetFreezeListStateQuery request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListStateDto>(refusal);

        var status = await context.FreezeListStatuses.AsNoTracking().SingleAsync(s => s.Id == FreezeListStatus.SingletonId, cancellationToken);
        return new FreezeListStateDto(status.LastConfirmedAt, status.ConsecutiveFailures > 0);
    }
}
```

`RefreshFreezeListCommand.cs`:

```csharp
using KuyumSmart.Application.Common.Options;
using KuyumSmart.Application.Compliance.FreezeList;
using Microsoft.Extensions.Options;

namespace KuyumSmart.Application.Compliance.Reviews.RefreshFreezeList;

/// <summary>The owner's "update the list now". Under the same one-minute window as the counter, so it cannot be used to
/// hammer MASAK; the open accounts are screened against a new version by the half-hourly job.</summary>
public sealed record RefreshFreezeListCommand : ICommand<FreezeListStateDto>, ITenantScoped;

internal sealed class RefreshFreezeListCommandHandler(
    FreezeListRefresher refresher,
    ICurrentUser currentUser,
    IOptions<FreezeListOptions> options
) : ICommandHandler<RefreshFreezeListCommand, FreezeListStateDto>
{
    public async Task<Result<FreezeListStateDto>> Handle(RefreshFreezeListCommand request, CancellationToken cancellationToken)
    {
        if (ComplianceAccess.Refusal(currentUser) is { } refusal)
            return Result.Failure<FreezeListStateDto>(refusal);

        var freshness = await refresher.EnsureFreshAsync(options.Value.FreshFor, cancellationToken);
        return new FreezeListStateDto(freshness.LastConfirmedAt, freshness.Stale);
    }
}
```

Komut `ICommand<T>` ise ve mevcut pipeline komutlar için `ICacheInvalidating` vb. gerektirmiyorsa ek arayüz yok.

- [ ] **Step 4: The endpoint group**

`src/backend/Api/Endpoints/Compliance.cs` (`Counterparties.cs` biçiminde):

```csharp
using KuyumSmart.Application.Compliance.Reviews;
using KuyumSmart.Application.Compliance.Reviews.DecideFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatch;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListMatches;
using KuyumSmart.Application.Compliance.Reviews.GetFreezeListState;
using KuyumSmart.Application.Compliance.Reviews.RefreshFreezeList;

namespace KuyumSmart.Api.Endpoints;

/// <summary>The owner's compliance reviews: cards that matched MASAK's freeze list, and the list's state.</summary>
public sealed class Compliance : IEndpointGroup
{
    public static void Map(RouteGroupBuilder groupBuilder)
    {
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(GetFreezeListMatches, "matches")
            .Produces<PaginatedList<FreezeListMatchListItemDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        owner
            .MapGet(GetFreezeListMatch, "matches/{id:int}")
            .Produces<FreezeListMatchDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapPost(DecideFreezeListMatch, "matches/{id:int}/decision")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        owner
            .MapGet(GetFreezeListState, "freeze-list")
            .Produces<FreezeListStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        owner
            .MapPost(RefreshFreezeList, "freeze-list/refresh")
            .Produces<FreezeListStateDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status403Forbidden);
    }

    /// <summary>List the tenant's freeze-list reviews</summary>
    internal static async Task<IResult> GetFreezeListMatches([AsParameters] GetFreezeListMatchesQuery query, ISender sender)
    {
        var result = await sender.Send(query);
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Get one freeze-list review</summary>
    internal static async Task<IResult> GetFreezeListMatch(int id, ISender sender)
    {
        var result = await sender.Send(new GetFreezeListMatchQuery(id));
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Decide a freeze-list review</summary>
    internal static async Task<IResult> DecideFreezeListMatch(int id, DecideFreezeListMatchCommand command, ISender sender)
    {
        var result = await sender.Send(command with { Id = id });
        return result.Match(Results.NoContent, CustomResults.Problem);
    }

    /// <summary>Get the freeze list's state</summary>
    internal static async Task<IResult> GetFreezeListState(ISender sender)
    {
        var result = await sender.Send(new GetFreezeListStateQuery());
        return result.Match(Results.Ok, CustomResults.Problem);
    }

    /// <summary>Refresh the freeze list now</summary>
    internal static async Task<IResult> RefreshFreezeList(ISender sender)
    {
        var result = await sender.Send(new RefreshFreezeListCommand());
        return result.Match(Results.Ok, CustomResults.Problem);
    }
}
```

`RequiredModule` belirtilmez, varsayılan `Core`'dur: tezgâh modülü.

- [ ] **Step 5: Run tests** — `FullyQualifiedName~Compliance` + `FullyQualifiedName~Common` (OpenApiContractTests,
      TenantValidationBehaviourTests, ErrorTranslationTests). Hepsi PASS olmalı.

- [ ] **Step 6: Commit** (izin varsa) — `feat(compliance): the owner reviews a match and decides it`

---

### Task B10: Platform (SuperAdmin) — liste durumu ve arama

**Files:**
- Create: `src/backend/Application/Compliance/Platform/PlatformFreezeListDtos.cs`
- Create: `src/backend/Application/Compliance/Platform/GetFreezeListOverview/GetFreezeListOverviewQuery.cs`
- Create: `src/backend/Application/Compliance/Platform/SearchFreezeList/SearchFreezeListQuery.cs`
- Create: `src/backend/Application/Compliance/Platform/SearchFreezeList/SearchFreezeListQueryValidator.cs`
- Create: `src/backend/Application/Compliance/Platform/RefreshPlatformFreezeList/RefreshPlatformFreezeListCommand.cs`
- Create: `src/backend/Api/Endpoints/Admin/PlatformFreezeList.cs`
- Test: `src/backend/Tests/Compliance/PlatformFreezeListTests.cs`

**Interfaces:**
- Produces:
  - `GET /api/platform/freeze-list` → `FreezeListOverviewDto` (`GetFreezeListOverview`)
  - `GET /api/platform/freeze-list/search?Term=` → `List<FreezeListEntryDto>` (en fazla 50) (`SearchFreezeList`)
  - `POST /api/platform/freeze-list/refresh` → `FreezeListOverviewDto` (`RefreshPlatformFreezeList`)
  - `record FreezeListVersionDto(int Id, DateTimeOffset FetchedAt, string ContentHash, int EntryCount, int UnSecurityCouncilCount, int ForeignRequestCount, int DomesticCount, int WeaponsOfMassDestructionCount)`
  - `record FreezeListOverviewDto(DateTimeOffset? LastAttemptAt, DateTimeOffset? LastConfirmedAt, int ConsecutiveFailures, string? LastError, int? LastRescannedVersionId, IReadOnlyList<FreezeListVersionDto> Versions)`
    — en yeni ilk, son 20

Bu sorgular `ITenantScoped` **değildir**. Tenant'ı yoktur, platformun kendi verisidir. `GetTenantInvoicingQuery`
örneğindeki gibi yalnız `IQuery<…>`. Uç noktası `SuperAdminPolicy`'dir ve `RequiredModule => TenantModules.None`.

- [ ] **Step 1: Failing tests** — SQL:
  - `TheOverview_ShowsTheStatusAndTheVersionsNewestFirst`
  - `Search_FindsByNumberAndByName`. Bu test indeks önbelleğinden okur.
  - `Search_RefusesATermShorterThanTwoLetters`. Doğrulayıcı testi.

- [ ] **Step 2: Implement** — `SearchFreezeListQueryHandler(IApplicationDbContext context, FreezeListIndexCache cache)`:
  `(await cache.GetAsync(context, ct)).Search(request.Term, 50)`. Sonucu `FreezeListEntryDto` listesine çevirir.
  Doğrulayıcı: `Term` NotEmpty, 2–100 karakter. Refresh: `refresher.EnsureFreshAsync(options.Value.FreshFor, ct)`,
  ardından overview'ı yeniden okur.

`PlatformFreezeList.cs`:

```csharp
namespace KuyumSmart.Api.Endpoints.Admin;

/// <summary>The platform's copy of MASAK's freeze list — for the KuyumSmart team only.</summary>
public sealed class PlatformFreezeList : IEndpointGroup
{
    public static string? RoutePrefix => "/api/platform/freeze-list";

    public static TenantModules RequiredModule => TenantModules.None;

    public static void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder.RequireAuthorization(SecurityExtensions.SuperAdminPolicy);
        groupBuilder.MapGet(GetFreezeListOverview, string.Empty).Produces<FreezeListOverviewDto>(StatusCodes.Status200OK);
        groupBuilder
            .MapGet(SearchFreezeList, "search")
            .Produces<List<FreezeListEntryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest);
        groupBuilder.MapPost(RefreshPlatformFreezeList, "refresh").Produces<FreezeListOverviewDto>(StatusCodes.Status200OK);
    }

    /// <summary>Get the freeze list's platform overview</summary>
    internal static async Task<IResult> GetFreezeListOverview(ISender sender) =>
        (await sender.Send(new GetFreezeListOverviewQuery())).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Search the freeze list</summary>
    internal static async Task<IResult> SearchFreezeList([AsParameters] SearchFreezeListQuery query, ISender sender) =>
        (await sender.Send(query)).Match(Results.Ok, CustomResults.Problem);

    /// <summary>Refresh the freeze list from the platform screen</summary>
    internal static async Task<IResult> RefreshPlatformFreezeList(ISender sender) =>
        (await sender.Send(new RefreshPlatformFreezeListCommand())).Match(Results.Ok, CustomResults.Problem);
}
```

`SearchFreezeListQuery` bir `record SearchFreezeListQuery { public string Term { get; init; } = string.Empty; }`
olur. `[AsParameters]` ile bağlanır. Mevcut `SearchCounterpartiesQuery`'nin nasıl tanımlandığına bak ve ona uy.

- [ ] **Step 3: Run tests** — PASS. `Tests/Common/OpenApiContractTests` bir uç noktanın özetini ya da yetkisini
      denetliyorsa onu da çalıştır.

- [ ] **Step 4: Commit** (izin varsa) — `feat(compliance): the platform screen's view of the freeze list`

---

### Task B11: Backend bütün doğrulama

- [ ] **Step 1:** `dotnet build src/backend/Api --artifacts-path <alt>` → 0 hata, 0 yeni uyarı.
- [ ] **Step 2:** Docker açık → `dotnet test src/backend/Tests --artifacts-path <alt>` → yeşil. Skipped sayısı yalnız
      7 (PayFlex).
- [ ] **Step 3:** `dotnet ef migrations has-pending-model-changes` (B1 Step 7'deki env'lerle) → "No changes".
- [ ] **Step 4:** `git status` → yalnız bu planın dosyaları.

---

### Task 12: API istemcisini üret

- [ ] **Step 1:** Hafızadaki `build-while-backend-runs` tarifini uygula:
  - Atılabilir SQL kabını aç.
  - Çalışma ağacı derlemesini 5123'te `ASPNETCORE_ENVIRONMENT=Development` ve
    `ConnectionStrings__TestConnection=<kap>` ile başlat. Logda `Hosting environment: Development` ve
    `Now listening on: http://localhost:5123` görülmeli.
  - `core/api`'yi bir kenara kopyala.
  - `src/angular` içinde kazıma bir orval config'i yaz (`orval.config.ts`'i içe alır, `input.target`'ı
    `http://localhost:5123/openapi/v1.json` yapar) ve `npx orval --config <scratch>.mjs` çalıştır.
- [ ] **Step 2:** `diff -rq` ile karşılaştır. Beklenen yeni dosyalar:
  - `core/api/compliance/compliance.service.ts`
  - `core/api/platform-freeze-list/…service.ts`
  - Modeller: `FreezeListMatchListItemDto`, `FreezeListMatchDto`, `MatchedCardDto`, `FreezeListEntryDto`,
    `MatchDecisionDto`, `MatchDutiesDto`, `FreezeListStateDto`, `FreezeListOverviewDto`, `FreezeListVersionDto`,
    `DecideFreezeListMatchCommand`, `FreezeListMatchKind`, `FreezeListMatchStatus`, `FreezeListMatchDecision`,
    `FreezeListSection`, `ComplianceReviewPayload`, `ComplianceListUnavailablePayload`.
  - Değişenler: `NotificationType`, `NotificationPayload`.

  Başka bir dosya değiştiyse nedenini bul. Yalnız satır sonu farkıysa geri al.
- [ ] **Step 3:** Kendi açtığın 5123'ü ve kabı kapat. Kazıma config'i sil.
- [ ] **Step 4:** Kullanıcıya hemen söyle: "Yeni uçları görmek için 5122 yeniden başlatılmalı; başlatınca
      `AddFreezeListScreening` migration'ı KuyumSmartTest'e uygulanır." 5122'yi kendin yeniden başlatacaksan hafızadaki
      `shared-dev-servers-5122-4201` tarifine uy: önce `migrations list` ile bekleyen migration'ların yalnız seninki
      olduğunu doğrula.

---

### Task F1: Satıcının gördüğü — onay bekleniyor

**Files:**
- Create: `src/angular/src/app/shared/compliance/approval.ts`
- Create: `src/angular/src/app/shared/compliance/approval.spec.ts`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.ts`
- Modify: `src/angular/src/app/features/pos/pos-screen/pos-screen.html`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Produces: `APPROVAL_REQUIRED = 'Approval.Required'`, `isApprovalRequired(error: unknown): boolean`

Hızlı satış diyaloğu ve fatura paneli için ek kod yok. 409 global olarak toast'lanır ve sunucunun yerelleştirilmiş
cümlesi "Bu işlem için yönetici onayı gerekiyor." görünür. Kasa ekranı ise kalıcı bir uyarı gösterir, çünkü toast
kaybolur ve satıcı müşteriyle beklerken nedenini unutmamalıdır.

- [ ] **Step 1: Failing spec** — `approval.spec.ts`:

```ts
import { HttpErrorResponse } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import { isApprovalRequired } from './approval';

describe('isApprovalRequired', () => {
  it('reads the neutral approval code off a 409', () => {
    expect(isApprovalRequired(new HttpErrorResponse({ status: 409, error: { code: 'Approval.Required' } }))).toBe(true);
  });

  it('is false for any other refusal', () => {
    expect(isApprovalRequired(new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }))).toBe(false);
    expect(isApprovalRequired(new Error('x'))).toBe(false);
  });
});
```

- [ ] **Step 2:** `npx ng test --watch=false --include src/app/shared/compliance/approval.spec.ts` → FAIL.

- [ ] **Step 3: Implement** — `approval.ts`:

```ts
import { apiProblem } from '@core/interceptors/error/http-utils';

/**
 * What the server answers when a screening holds a transaction for the owner. Neutral on purpose: the
 * seller's screen says "the owner must approve", never why.
 */
export const APPROVAL_REQUIRED = 'Approval.Required';

export function isApprovalRequired(error: unknown): boolean {
  return apiProblem(error)?.code === APPROVAL_REQUIRED;
}
```

`pos-screen.ts`:
- `import { isApprovalRequired } from '@shared/compliance/approval';` ekle.
- Alanlar:

```ts
  /**
   * The customer whose fiş the owner must approve, after the server held one. Tied to the customer, so
   * picking another clears it without an effect; a successful fiş clears it with the draft.
   */
  private readonly approvalHeldFor = signal<number | null>(null);

  protected readonly approvalHeld = computed(
    () => this.approvalHeldFor() !== null && this.approvalHeldFor() === this.draft.customer()?.id,
  );
```

- `complete()` başında `this.approvalHeldFor.set(null);` yaz.
- `catch` içinde `recordLapse` dalından sonra, `codeOf` satırından önce:

```ts
      if (isApprovalRequired(error)) {
        this.approvalHeldFor.set(this.draft.customer()?.id ?? null);
        return;
      }
```

`pos-screen.html` — Tamamla düğmesinin (`(click)="complete()"`) hemen üstüne. Aynı kapsayıcının içinde, düğmeyle
aynı sticky bölgede kalacak şekilde:

```html
@if (approvalHeld()) {
  <p-message severity="warn" icon="pi pi-lock" styleClass="w-full">
    {{ t('compliance.approvalHeld') }}
  </p-message>
}
```

`Message` (`primeng/message`) bileşenin `imports`'unda yoksa ekle.

i18n (üç dosya, alfabetik yer):
- `"compliance.approvalHeld"`:
  - tr: "Bu müşteriyle işlem için yönetici onayı bekleniyor. Onaylandığında Tamamla'ya yeniden basın."
  - en: "This customer's transaction is waiting for the owner's approval. Press Complete again once it is approved."
  - de: "Der Vorgang mit diesem Kunden wartet auf die Freigabe der Geschäftsleitung. Nach der Freigabe erneut auf Abschließen tippen."

- [ ] **Step 4:** spec PASS; `pos-screen` spec'leri PASS (`npx ng test --watch=false --include src/app/features/pos`).

- [ ] **Step 5: Commit** (izin varsa) — `feat(pos): say the owner must approve a held customer, and keep the basket`

---

### Task F2: Sahibin uyum sayfası

**Files:**
- Create: `src/angular/src/app/features/compliance/compliance.routes.ts`
- Create: `src/angular/src/app/features/compliance/review-list/review-list.ts` + `.html` + `.spec.ts`
- Create: `src/angular/src/app/features/compliance/review-detail/review-detail.ts` + `.html` + `.spec.ts`
- Create: `src/angular/src/app/features/compliance/compliance-labels.ts`
- Modify: `src/angular/src/app/features/admin/admin.routes.ts` (Core grubuna `compliance`)
- Modify: `src/angular/src/app/core/layout/menu-items.ts` (TenantAdmin bloğu, `id: 'admin'` grubu)
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Consumes:
  - `ComplianceService` (`@core/api/compliance/compliance.service`): `getFreezeListMatches`, `getFreezeListMatch`,
    `decideFreezeListMatch`, `getFreezeListState`, `refreshFreezeList`. Görev 12'nin ürettiği adları **oku**; operation
    adları metot adlarıdır.
- Produces:
  - rotalar `/admin/compliance` ve `/admin/compliance/:id`
  - `complianceRoutes`

Önce oku: `docs/platform/DESIGN-SYSTEM.md` (renk sözlüğü, panel ve hata şekilleri), `counterparty-list.ts/.html`
(TableState + mobilde kart listesi), `counterparty-form-dialog.ts` (Signal Forms + `submitToApi`).

- [ ] **Step 1: Labels**

`compliance-labels.ts`:

```ts
import type { FreezeListMatchKind, FreezeListMatchStatus, FreezeListSection } from '@core/api/models';

/** i18n keys for the enums the review screens print. One table, so the list and the detail cannot disagree. */
export const SECTION_LABEL: Record<FreezeListSection, string> = {
  UnSecurityCouncil: 'compliance.section.UnSecurityCouncil',
  ForeignRequest: 'compliance.section.ForeignRequest',
  Domestic: 'compliance.section.Domestic',
  WeaponsOfMassDestruction: 'compliance.section.WeaponsOfMassDestruction',
};

export const KIND_LABEL: Record<FreezeListMatchKind, string> = {
  Number: 'compliance.kind.Number',
  Name: 'compliance.kind.Name',
};

export const STATUS_LABEL: Record<FreezeListMatchStatus, string> = {
  Pending: 'compliance.status.Pending',
  FalsePositive: 'compliance.status.FalsePositive',
  Confirmed: 'compliance.status.Confirmed',
};

export const STATUS_SEVERITY: Record<FreezeListMatchStatus, 'warn' | 'secondary' | 'danger'> = {
  Pending: 'warn',
  FalsePositive: 'secondary',
  Confirmed: 'danger',
};
```

Enum'lar API'de string olarak çıkıyorsa (backend `JsonStringEnumConverter` kullanıyor) bu anahtarlar doğrudur.
Görev 12'nin ürettiği enum tipine bak ve sayısal çıkıyorsa haritaları ona göre yaz.

- [ ] **Step 2: Review list — failing spec, then component**

`review-list.spec.ts`. Kurulum `counterparty-picker.spec.ts` biçiminde: `providePrimeNG`, `provideTranslocoTesting`,
`ComplianceService` sahte. Testler:
- "lists pending reviews first and links each to its detail": sahte `getFreezeListMatches`, `items` ile iki satır
  döner. Render edilen ilk satır Pending olandır. Satırın bağlantısı `/admin/compliance/<id>`'dir.
- "says when the list could not be confirmed": `getFreezeListState`, `{ lastConfirmedAt: '…', unavailable: true }`
  döner. `compliance.listUnavailable` anahtarı görünür.
- "refreshes the list on demand": düğmeye tıklayınca `refreshFreezeList` bir kez çağrılır.

`review-list.ts` (özet; `counterparty-list.ts`'i şablon al):

```ts
import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type { FreezeListMatchListItemDto, FreezeListMatchStatus, GetFreezeListMatchesParams } from '@core/api/models';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { runBusy, TableState, TableStateDirective, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, PageHeader } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { Button } from 'primeng/button';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { KIND_LABEL, SECTION_LABEL, STATUS_LABEL, STATUS_SEVERITY } from '../compliance-labels';

/**
 * The owner's reviews: cards that matched MASAK's freeze list. Waiting ones first. TenantAdmin only — the
 * route sits behind `adminGuard`, and the server refuses everyone else (and an impersonated session).
 */
@Component({
  selector: 'app-review-list',
  imports: [DatePipe, RouterLink, Button, Message, SelectButton, TableModule, Tag, TableStateDirective, EmptyState, PageHeader, SIGNAL_FORM],
  providers: [TableState],
  templateUrl: './review-list.html',
})
export class ReviewList {
  private readonly api = inject(ComplianceService);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject<TableState<FreezeListMatchListItemDto>>(TableState);
  protected readonly t = injectT();

  protected readonly sectionLabel = SECTION_LABEL;
  protected readonly kindLabel = KIND_LABEL;
  protected readonly statusLabel = STATUS_LABEL;
  protected readonly statusSeverity = STATUS_SEVERITY;

  private static defaults() {
    return { status: 'Pending' as FreezeListMatchStatus | null };
  }

  private readonly criteria = signal(ReviewList.defaults());
  protected readonly filterForm = form(this.criteria);

  protected readonly statusOptions = computed(() => [
    { label: this.t('compliance.status.Pending'), value: 'Pending' },
    { label: this.t('compliance.decided'), value: null },
  ]);

  private readonly stateResource = rxResource({ stream: () => this.api.getFreezeListState() });
  protected readonly state = valueOr(this.stateResource, null);
  protected readonly refreshing = signal(false);

  constructor() {
    this.table.connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(ReviewList.defaults()),
      params: (f, page): GetFreezeListMatchesParams => ({ ...page, Status: f.status ?? undefined }),
      fetch: (params) => this.api.getFreezeListMatches(params),
    });
  }

  protected async refresh(): Promise<void> {
    await runBusy(this.refreshing, async () => {
      const state = await lastValueFrom(this.api.refreshFreezeList());
      this.stateResource.set(state);
      if (!state.unavailable) this.toast.success(this.t('compliance.listRefreshed'));
    });
  }
}
```

"Karar verilenler" sekmesi `Status: undefined` gönderir, yani hepsini listeler. Bekleyenler sunucu sıralamasıyla
önde gelir. Bu kabul edilebilir; ayrı bir "decided" filtresi gerekiyorsa backend'e eklenmez.

`runBusy`, `TableState` ve `TableStateDirective` `@core/ui`'den gelir. Gerçek dışa aktarım adları farklıysa
`counterparty-list.ts`'teki import satırını kopyala. `connectSource`'un `params` imzası için de aynı dosyaya bak.

`review-list.html` — 375 px önce:

```html
<div class="max-w-9xl mx-auto flex flex-col gap-4">
  <app-page-header [title]="t('compliance.title')" [subtitle]="t('compliance.subtitle')">
    <ng-template #actions>
      <p-button icon="pi pi-refresh" [label]="t('compliance.refreshList')" severity="secondary"
                [loading]="refreshing()" (onClick)="refresh()" />
    </ng-template>
  </app-page-header>

  @if (state(); as s) {
    @if (s.unavailable) {
      <p-message severity="warn" icon="pi pi-exclamation-triangle" styleClass="w-full">
        {{ t('compliance.listUnavailable', { at: (s.lastConfirmedAt | date: 'dd.MM.yyyy HH:mm') }) }}
      </p-message>
    } @else {
      <p class="text-sm text-muted-color">
        {{ t('compliance.listConfirmedAt', { at: (s.lastConfirmedAt | date: 'dd.MM.yyyy HH:mm') }) }}
      </p>
    }
  }

  <form [formRoot]="filterForm">
    <p-selectbutton [options]="statusOptions()" optionLabel="label" optionValue="value"
                    [formField]="filterForm.status" [allowEmpty]="false" />
  </form>

  @if (nav.isMobile()) {
    <ul class="flex flex-col gap-2">
      @for (row of table.items(); track row.id) {
        <li>
          <a [routerLink]="['/admin/compliance', row.id]"
             class="flex flex-col gap-1 rounded-border border border-surface p-3">
            <span class="font-medium">{{ row.counterpartyName }}</span>
            <span class="flex flex-wrap items-center gap-2 text-sm">
              <p-tag [value]="t(statusLabel[row.status])" [severity]="statusSeverity[row.status]" />
              <span>{{ t(kindLabel[row.kind]) }}</span>
              <span class="text-muted-color">{{ row.firstSeenAt | date: 'dd.MM.yyyy HH:mm' }}</span>
            </span>
          </a>
        </li>
      } @empty {
        <app-empty-state icon="pi pi-check-circle" [title]="t('compliance.empty')" />
      }
    </ul>
  } @else {
    <p-table [appTableState]="table" [value]="table.items()" [lazy]="true" [paginator]="true"
             [(first)]="table.first" [(rows)]="table.pageSize" [totalRecords]="table.totalCount()"
             [loading]="table.status() === 'loading'" (onSort)="table.onSort($event)">
      <ng-template #header>
        <tr>
          <th>{{ t('compliance.col.customer') }}</th>
          <th>{{ t('compliance.col.kind') }}</th>
          <th>{{ t('compliance.col.section') }}</th>
          <th>{{ t('compliance.col.status') }}</th>
          <th>{{ t('compliance.col.seen') }}</th>
        </tr>
      </ng-template>
      <ng-template #body let-row>
        <tr>
          <td><a [routerLink]="['/admin/compliance', row.id]" class="font-medium">{{ row.counterpartyName }}</a></td>
          <td>{{ t(kindLabel[row.kind]) }}</td>
          <td>{{ t(sectionLabel[row.entrySection]) }}</td>
          <td><p-tag [value]="t(statusLabel[row.status])" [severity]="statusSeverity[row.status]" /></td>
          <td>{{ row.firstSeenAt | date: 'dd.MM.yyyy HH:mm' }}</td>
        </tr>
      </ng-template>
      <ng-template #emptymessage>
        <tr><td colspan="5"><app-empty-state icon="pi pi-check-circle" [title]="t('compliance.empty')" /></td></tr>
      </ng-template>
    </p-table>
  }
</div>
```

`EmptyState` girdilerinin adları farklıysa (`icon`/`title`) `@shared/ui` içindeki bileşeni oku ve uy. Mobil listede
sayfalama yok; ilk sayfa (10) görünür. Telefonda daha fazlası gerekirse `table.pageSize`'ı mobilde 50 yap. Hangisinin
mevcut desen olduğunu `counterparty-list`'te gör ve aynısını yap.

- [ ] **Step 3: Review detail — failing spec, then component**

`review-detail.spec.ts`:
- "shows the card beside the entry": iki `dl` görünür. Birinde kart adı, ötekinde liste adı yazar.
- "asks a reason before 'somebody else' is sent": karar "başka kişi", gerekçe boş, gönder → `decideFreezeListMatch`
  çağrılmaz, alan hatası görünür.
- "sends 'same person' without a reason and shows the duties": `decideFreezeListMatch`
  `{ id, decision: 'Confirmed', reason: null }` ile çağrılır. Ardından yeniden okunan Confirmed DTO'da
  `compliance.duty.reportBy` görünür.

`review-detail.ts`:

```ts
import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, numberAttribute } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type { FreezeListMatchDecision, FreezeListMatchDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { LoadError, PageHeader } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Tag } from 'primeng/tag';
import { Textarea } from 'primeng/textarea';
import { KIND_LABEL, SECTION_LABEL, STATUS_LABEL, STATUS_SEVERITY } from '../compliance-labels';

interface DecisionModel {
  decision: FreezeListMatchDecision | null;
  reason: string;
}

/**
 * One review: the tenant's card beside the list's entry, and the owner's decision. Once decided it shows
 * who decided and why, and — for "same person" — what the owner now has to do outside the platform.
 */
@Component({
  selector: 'app-review-detail',
  imports: [DatePipe, Button, Card, Message, SelectButton, Tag, Textarea, LoadError, PageHeader, SIGNAL_FORM],
  templateUrl: './review-detail.html',
})
export class ReviewDetail {
  private readonly api = inject(ComplianceService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly id = input.required({ transform: numberAttribute });

  protected readonly sectionLabel = SECTION_LABEL;
  protected readonly kindLabel = KIND_LABEL;
  protected readonly statusLabel = STATUS_LABEL;
  protected readonly statusSeverity = STATUS_SEVERITY;

  protected readonly matchResource = rxResource({
    params: () => this.id(),
    stream: ({ params }) => this.api.getFreezeListMatch(params, suppressErrors()),
  });

  protected readonly match = computed<FreezeListMatchDto | null>(() =>
    this.matchResource.hasValue() ? this.matchResource.value() : null,
  );

  protected readonly decisionOptions = computed(() => [
    { label: this.t('compliance.decide.FalsePositive'), value: 'FalsePositive' },
    { label: this.t('compliance.decide.Confirmed'), value: 'Confirmed' },
  ]);

  private readonly draft = linkedSignal<number, DecisionModel>({
    source: this.id,
    computation: () => ({ decision: null, reason: '' }),
  });

  protected readonly decisionForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.decision, { message: () => this.t('compliance.decide.pick') });
      requiredWhenTouched(path.reason, {
        when: ({ valueOf }) => valueOf(path.decision) === 'FalsePositive',
        message: () => this.t('compliance.decide.reasonRequired'),
      });
    },
    {
      submission: {
        action: async (field) => {
          const { decision, reason } = field().value();
          const id = this.id();
          const sent = await submitForBody(field, (o) =>
            this.api.decideFreezeListMatch(id, { id, decision: decision!, reason: reason.trim() || null }, o),
          );
          if (sent.failure) return sent.failure;
          try {
            this.matchResource.set(await lastValueFrom(this.api.getFreezeListMatch(id)));
            this.toast.success(this.t('compliance.decide.saved'));
          } catch {
            this.matchResource.reload();
          }
          return undefined;
        },
      },
    },
  );

  protected retry(): void {
    this.matchResource.reload();
  }
}
```

`requiredWhenTouched` imzası (`message`, `when` seçenekleri) `@shared/forms` içinde tanımlıdır. Oku ve uy. İmza farklıysa
`counterparty-form-dialog.ts`'teki kullanımını örnek al. `decideFreezeListMatch`'ın 204'ü `submitForBody` ile gövdesiz
döner; `submitToApi` gövde istemediği için daha doğruysa onu kullan. `submission.action` dönüş tipi o dosyadaki gibi
olmalı.

`review-detail.html` — telefonda alt alta, `lg:`'de yan yana:

```html
<div class="max-w-9xl mx-auto flex flex-col gap-4 pb-24 sm:pb-0">
  <app-page-header [title]="t('compliance.reviewTitle')" backTo="/admin/compliance" />

  @if (matchResource.status() === 'error') {
    <app-load-error (retry)="retry()" />
  } @else if (match(); as m) {
    <div class="flex flex-wrap items-center gap-2">
      <p-tag [value]="t(statusLabel[m.status])" [severity]="statusSeverity[m.status]" />
      <span>{{ t(kindLabel[m.kind]) }}</span>
      <span class="text-sm text-muted-color">{{ m.firstSeenAt | date: 'dd.MM.yyyy HH:mm' }}</span>
    </div>

    <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
      <p-card [header]="t('compliance.card')">
        <dl class="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
          <dt class="text-muted-color">{{ t('compliance.field.name') }}</dt><dd>{{ m.card.fullName }}</dd>
          @if (m.card.nationalId) { <dt class="text-muted-color">{{ t('counterparty.nationalId') }}</dt><dd>{{ m.card.nationalId }}</dd> }
          @if (m.card.taxNumber) { <dt class="text-muted-color">{{ t('counterparty.taxNumber') }}</dt><dd>{{ m.card.taxNumber }}</dd> }
          @if (m.card.city) { <dt class="text-muted-color">{{ t('compliance.field.city') }}</dt><dd>{{ m.card.city }}</dd> }
        </dl>
      </p-card>

      <p-card [header]="t('compliance.entry')">
        <dl class="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-sm">
          <dt class="text-muted-color">{{ t('compliance.field.section') }}</dt><dd>{{ t(sectionLabel[m.entry.section]) }}</dd>
          <dt class="text-muted-color">{{ t('compliance.field.name') }}</dt><dd>{{ m.entry.fullName }}</dd>
          @if (m.entry.otherNames) { <dt class="text-muted-color">{{ t('compliance.field.otherNames') }}</dt><dd class="break-words">{{ m.entry.otherNames }}</dd> }
          @if (m.entry.identityText) { <dt class="text-muted-color">{{ t('compliance.field.identity') }}</dt><dd class="break-words">{{ m.entry.identityText }}</dd> }
          @if (m.entry.birthDate) { <dt class="text-muted-color">{{ t('compliance.field.birthDate') }}</dt><dd>{{ m.entry.birthDate }}</dd> }
          @if (m.entry.birthPlace) { <dt class="text-muted-color">{{ t('compliance.field.birthPlace') }}</dt><dd>{{ m.entry.birthPlace }}</dd> }
          @if (m.entry.nationality) { <dt class="text-muted-color">{{ t('compliance.field.nationality') }}</dt><dd>{{ m.entry.nationality }}</dd> }
          @if (m.entry.motherName) { <dt class="text-muted-color">{{ t('compliance.field.motherName') }}</dt><dd>{{ m.entry.motherName }}</dd> }
          @if (m.entry.fatherName) { <dt class="text-muted-color">{{ t('compliance.field.fatherName') }}</dt><dd>{{ m.entry.fatherName }}</dd> }
          @if (m.entry.organization) { <dt class="text-muted-color">{{ t('compliance.field.organization') }}</dt><dd>{{ m.entry.organization }}</dd> }
          @if (m.entry.decision) { <dt class="text-muted-color">{{ t('compliance.field.decision') }}</dt><dd>{{ m.entry.decision }}</dd> }
        </dl>
      </p-card>
    </div>

    @if (m.status === 'Pending') {
      <p-card [header]="t('compliance.decide.title')">
        <form id="decision" [formRoot]="decisionForm" class="flex flex-col gap-3">
          <p class="text-sm">{{ t('compliance.decide.help') }}</p>
          <p-selectbutton [options]="decisionOptions()" optionLabel="label" optionValue="value"
                          [formField]="decisionForm.decision" />
          <app-field-error [field]="decisionForm.decision" [label]="t('compliance.decide.title')" />
          <label for="reason" class="text-sm">{{ t('compliance.decide.reason') }}</label>
          <textarea pTextarea id="reason" rows="3" [formField]="decisionForm.reason"></textarea>
          <app-field-error [field]="decisionForm.reason" [label]="t('compliance.decide.reason')" />
          <app-field-error [field]="decisionForm" />
          <div class="sticky bottom-0 bg-surface-0 py-2 sm:static">
            <p-button type="submit" class="w-full sm:w-auto" [label]="t('compliance.decide.submit')" icon="pi pi-check" />
          </div>
        </form>
      </p-card>
    } @else {
      @if (m.decision; as d) {
        <p class="text-sm">
          {{ t('compliance.decidedBy', { name: d.decidedByFullName, at: (d.decidedAt | date: 'dd.MM.yyyy HH:mm') }) }}
          @if (d.reason) { — {{ d.reason }} }
        </p>
      }
      @if (m.duties; as duty) {
        <p-message severity="error" styleClass="w-full">
          <ul class="flex list-disc flex-col gap-1 ps-4">
            <li>{{ t('compliance.duty.noTransaction') }}</li>
            @if (duty.reportImmediately) {
              <li>{{ t('compliance.duty.reportImmediately') }}</li>
            } @else {
              <li>{{ t('compliance.duty.reportBy', { date: (duty.reportBy | date: 'dd.MM.yyyy') }) }}</li>
            }
            @if (duty.reportClaimsWithin30Days) { <li>{{ t('compliance.duty.claims30Days') }}</li> }
            @if (duty.cashPaymentsForbidden) { <li>{{ t('compliance.duty.noCash') }}</li> }
            <li>{{ t('compliance.duty.confidential') }}</li>
          </ul>
        </p-message>
      }
    }
  }
</div>
```

`app-field-error` `SIGNAL_FORM`'un içindedir. `app-page-header`'ın `backTo` girdisi raporda var.

- [ ] **Step 4: Routes and menu**

`compliance.routes.ts`:

```ts
import type { Routes } from '@angular/router';

export const complianceRoutes: Routes = [
  { path: '', title: 'compliance', loadComponent: () => import('./review-list/review-list').then((m) => m.ReviewList) },
  { path: ':id', title: 'complianceReview', loadComponent: () => import('./review-detail/review-detail').then((m) => m.ReviewDetail) },
];
```

`admin.routes.ts` dosyasında `moduleGuard('Core')`'lu iç gruba ekle:
`{ path: 'compliance', loadChildren: () => import('../compliance/compliance.routes').then((m) => m.complianceRoutes) }`.
Lazy route dosyasında barrel import yok.

`menu-items.ts`: TenantAdmin bloğundaki `id: 'admin'` grubuna bir satır ekle. Mevcut satırların biçimine uy
(`label`, `icon`, `routerLink`):
- `label: 'menu.compliance'`
- `icon: 'pi pi-shield'`
- `routerLink: ['/admin/compliance']`

Bu satır Core'a aittir; `module` alanı mevcut desende nasıl yazılıyorsa öyle.

- [ ] **Step 5: i18n** — üç dosyaya, alfabetik yerlerine. Ürün metninde "mağaza".

| Anahtar | tr-TR | en-US | de-DE |
|---|---|---|---|
| `compliance.card` | Mağazadaki kart | The store's card | Karte im Geschäft |
| `compliance.col.customer` | Müşteri | Customer | Kunde |
| `compliance.col.kind` | Eşleşme | Match | Treffer |
| `compliance.col.section` | Liste bölümü | List section | Listenabschnitt |
| `compliance.col.seen` | Görüldü | Seen | Erkannt |
| `compliance.col.status` | Durum | Status | Status |
| `compliance.decide.Confirmed` | Aynı kişi | Same person | Dieselbe Person |
| `compliance.decide.FalsePositive` | Başka kişi | Somebody else | Eine andere Person |
| `compliance.decide.help` | Kartı ve listedeki kaydı karşılaştırın. "Başka kişi" derseniz bu kart bu kayıt için bir daha durdurulmaz; gerekçe 8 yıl saklanır. | Compare the card with the list entry. If you say "somebody else", this card is not stopped for this entry again; the reason is kept for 8 years. | Vergleichen Sie die Karte mit dem Listeneintrag. Bei „eine andere Person" wird diese Karte für diesen Eintrag nicht mehr angehalten; die Begründung wird 8 Jahre aufbewahrt. |
| `compliance.decide.pick` | Bir karar seçin. | Choose a decision. | Wählen Sie eine Entscheidung. |
| `compliance.decide.reason` | Gerekçe | Reason | Begründung |
| `compliance.decide.reasonRequired` | "Başka kişi" için gerekçe yazın. | Write a reason for "somebody else". | Begründen Sie „eine andere Person". |
| `compliance.decide.saved` | Karar kaydedildi. | Decision saved. | Entscheidung gespeichert. |
| `compliance.decide.submit` | Kararı kaydet | Save decision | Entscheidung speichern |
| `compliance.decide.title` | Karar | Decision | Entscheidung |
| `compliance.decided` | Karar verilenler | Decided | Entschieden |
| `compliance.decidedBy` | {{name}} karar verdi, {{at}} | Decided by {{name}}, {{at}} | Entschieden von {{name}}, {{at}} |
| `compliance.duty.claims30Days` | Bu müşteriyle cari bakiye var: alacak ya da borcunuzu, kararın Resmî Gazete'de yayımından itibaren 30 gün içinde MASAK'a bildirin (6415 md. 12/3). | This customer has an open balance: report the claim or debt to MASAK within 30 days of the decision's publication in the Official Gazette (Law 6415 art. 12/3). | Mit diesem Kunden besteht ein offener Saldo: Melden Sie Forderung oder Schuld innerhalb von 30 Tagen ab Veröffentlichung im Amtsblatt an MASAK (Gesetz 6415 Art. 12/3). |
| `compliance.duty.confidential` | Bildirimi müşteriye ya da çalışanlara söylemeyin; bu suçtur (5549 md. 4/2). | Do not tell the customer or staff about the report; doing so is an offence (Law 5549 art. 4/2). | Informieren Sie weder Kunden noch Personal über die Meldung; das ist strafbar (Gesetz 5549 Art. 4/2). |
| `compliance.duty.noCash` | Bu kişiye yapılacak her ödeme yalnız kendi banka hesabına yapılabilir; nakit yok (6415 md. 13/5). | Any payment to this person may only go to their own bank account; no cash (Law 6415 art. 13/5). | Zahlungen an diese Person nur auf ihr eigenes Bankkonto; kein Bargeld (Gesetz 6415 Art. 13/5). |
| `compliance.duty.noTransaction` | Bu kişiyle işlem yapmayın (6415 md. 13/1). | Do not transact with this person (Law 6415 art. 13/1). | Keine Geschäfte mit dieser Person (Gesetz 6415 Art. 13/1). |
| `compliance.duty.reportBy` | Şüpheli işlem bildirimini (SK-35) en geç {{date}} tarihine kadar MASAK Online'dan gönderin. Resmî tatiller hesaba katılmadı. | Send the suspicious transaction report (SK-35) through MASAK Online by {{date}} at the latest. Public holidays were not counted. | Senden Sie die Verdachtsmeldung (SK-35) spätestens bis {{date}} über MASAK Online. Feiertage wurden nicht berücksichtigt. |
| `compliance.duty.reportImmediately` | Kayıt BM Güvenlik Konseyi listesinden: işlemi erteleyin ve MASAK'a ivedilikle bildirin. | The entry is from the UN Security Council list: postpone the transaction and report to MASAK immediately. | Der Eintrag stammt aus der Liste des UN-Sicherheitsrats: Vorgang aussetzen und MASAK unverzüglich melden. |
| `compliance.empty` | Bekleyen inceleme yok. | No reviews waiting. | Keine offenen Prüfungen. |
| `compliance.entry` | MASAK listesindeki kayıt | The entry on MASAK's list | Eintrag auf der MASAK-Liste |
| `compliance.field.birthDate` | Doğum tarihi | Date of birth | Geburtsdatum |
| `compliance.field.birthPlace` | Doğum yeri | Place of birth | Geburtsort |
| `compliance.field.city` | Şehir | City | Stadt |
| `compliance.field.decision` | Karar | Decision | Beschluss |
| `compliance.field.fatherName` | Baba adı | Father's name | Name des Vaters |
| `compliance.field.identity` | Kimlik / vergi / pasaport | ID / tax / passport | Ausweis / Steuer / Pass |
| `compliance.field.motherName` | Anne adı | Mother's name | Name der Mutter |
| `compliance.field.name` | Ad / unvan | Name / title | Name / Firma |
| `compliance.field.nationality` | Uyruk | Nationality | Staatsangehörigkeit |
| `compliance.field.organization` | Örgüt | Organisation | Organisation |
| `compliance.field.otherNames` | Diğer adları | Other names | Weitere Namen |
| `compliance.field.section` | Liste bölümü | List section | Listenabschnitt |
| `compliance.kind.Name` | Ad eşleşmesi | Name match | Namenstreffer |
| `compliance.kind.Number` | TC / VKN eşleşmesi | ID / tax number match | Ausweis-/Steuernummer-Treffer |
| `compliance.listConfirmedAt` | MASAK listesi en son {{at}} tarihinde doğrulandı. | MASAK's list was last confirmed at {{at}}. | Die MASAK-Liste wurde zuletzt am {{at}} bestätigt. |
| `compliance.listRefreshed` | Liste güncel. | The list is up to date. | Die Liste ist aktuell. |
| `compliance.listUnavailable` | MASAK'a ulaşılamadı. Satışlar en son {{at}} tarihinde doğrulanan listeyle kontrol ediliyor. | MASAK could not be reached. Sales are checked against the list confirmed at {{at}}. | MASAK ist nicht erreichbar. Verkäufe werden gegen die am {{at}} bestätigte Liste geprüft. |
| `compliance.refreshList` | Listeyi şimdi güncelle | Update the list now | Liste jetzt aktualisieren |
| `compliance.reviewTitle` | Eşleşme incelemesi | Match review | Trefferprüfung |
| `compliance.section.Domestic` | İç dondurma | Domestic freeze | Inländisches Einfrieren |
| `compliance.section.ForeignRequest` | Yabancı ülke talebi | Foreign request | Ersuchen eines anderen Staates |
| `compliance.section.UnSecurityCouncil` | BM Güvenlik Konseyi | UN Security Council | UN-Sicherheitsrat |
| `compliance.section.WeaponsOfMassDestruction` | Kitle imha silahları | Weapons of mass destruction | Massenvernichtungswaffen |
| `compliance.status.Confirmed` | Aynı kişi | Same person | Dieselbe Person |
| `compliance.status.FalsePositive` | Başka kişi | Somebody else | Andere Person |
| `compliance.status.Pending` | Bekliyor | Waiting | Offen |
| `compliance.subtitle` | MASAK dondurma listesiyle eşleşen kartlar | Cards that matched MASAK's freeze list | Karten mit Treffer auf der MASAK-Einfrierungsliste |
| `compliance.title` | Uyum | Compliance | Compliance |
| `menu.compliance` | Uyum | Compliance | Compliance |
| `routes.compliance` | Uyum | Compliance | Compliance |
| `routes.complianceReview` | Eşleşme incelemesi | Match review | Trefferprüfung |

- [ ] **Step 6: Run** — `npx ng test --watch=false --include src/app/features/compliance` → PASS; `npm run lint` →
      yeni uyarı yok.

- [ ] **Step 7: Commit** (izin varsa) — `feat(compliance): the owner's review list and review`

---

### Task F3: Bildirim zili

**Files:**
- Modify: `src/angular/src/app/core/layout/notification-bell/notification-bell.ts` (`readingOf` switch)
- Modify: `src/angular/src/app/core/layout/notification-bell/notification-bell.spec.ts`
- Modify: i18n dosyaları

- [ ] **Step 1: Failing spec** — iki örnek ekle:
  - `kind: 'ComplianceReview'` → başlık `notification.ComplianceReviewRequested`, hedef `['/admin/compliance', matchId]`.
  - `kind: 'ComplianceListUnavailable'` → başlık `notification.ComplianceListUnavailable`, hedef `['/admin/compliance']`.

Fixture biçimi spec'teki mevcut `NotificationDto` fixture'larıyla aynı olmalı.

- [ ] **Step 2: Implement** — `readingOf` içindeki `switch (payload.kind)`'a, `default: payload satisfies never;`'den önce
      iki `case` ekle. Mevcut `case`'lerin döndürdüğü `Reading` biçimine birebir uy (başlık, detay, hedef):

```ts
    case 'ComplianceReview':
      return { title: t(`notification.${type}`), detail: t('notification.compliance.review'), target: [['/admin/compliance', payload.matchId]] };
    case 'ComplianceListUnavailable':
      return { title: t(`notification.${type}`), detail: t('notification.compliance.listUnavailable'), target: [['/admin/compliance']] };
```

`Reading`'in gerçek alan adları farklıysa (`target` yerine başka bir ad) dosyadaki diğer `case`'lere bak ve onlara uy.

i18n:

| Anahtar | tr-TR | en-US | de-DE |
|---|---|---|---|
| `notification.ComplianceListUnavailable` | Liste güncellenemedi | List could not be updated | Liste konnte nicht aktualisiert werden |
| `notification.ComplianceReviewRequested` | Onay bekleyen işlem | Transaction awaiting approval | Vorgang wartet auf Freigabe |
| `notification.compliance.listUnavailable` | Satışlar son doğrulanan listeyle sürüyor. | Sales continue against the last confirmed list. | Verkäufe laufen gegen die zuletzt bestätigte Liste weiter. |
| `notification.compliance.review` | Bir müşteri kartı incelemenizi bekliyor. | A customer card is waiting for your review. | Eine Kundenkarte wartet auf Ihre Prüfung. |

- [ ] **Step 3: Run** — bell spec PASS, `npm run lint` temiz.
- [ ] **Step 4: Commit** (izin varsa) — `feat(notifications): open a waiting review from the bell`

---

### Task F4: Platform ekranı — liste durumu ve arama

**Files:**
- Create: `src/angular/src/app/features/platform/freeze-list/freeze-list-page.ts` + `.html` + `.spec.ts`
- Modify: `src/angular/src/app/features/platform/platform.routes.ts` (`freeze-list`)
- Modify: `src/angular/src/app/core/layout/menu-items.ts` (SuperAdmin `platform` grubu)
- Modify: i18n dosyaları

Ekran şunları gösterir:
- Durum kartı: son deneme, son doğrulama, art arda hata sayısı, son hata, son taranan sürüm.
- Bölüm sayıları (A/B/C/D) ve son 20 sürüm (tarih, kayıt sayısı, özetin ilk 12 karakteri).
- Bir arama kutusu (en az 2 karakter, sonuçlar `FreezeListEntryDto` alanlarıyla kart listesi).
- "Şimdi güncelle" düğmesi.

Reference: diğer platform sayfalarından birini oku (örn. `features/platform/cache/…`) ve iskeleti oradan al.

- [ ] **Step 1: Failing spec**
  - "shows the counts of the current version": overview'ın `versions[0]` sayıları render edilir.
  - "searches only from two letters on": 1 harfle `searchFreezeList` çağrılmaz, 2 harfle çağrılır.
- [ ] **Step 2: Implement**
  - Arama, Signal Forms'ta tek alanlı bir `form(signal({ term: '' }))` ile yapılır.
  - Sonuçlar bir `rxResource`'tur. `params`, `term.trim().length >= 2 ? term.trim() : undefined` olur, debounce için
    `@core/utils`'te bir yardımcı varsa onu kullan.
  - Mobilde sonuçlar kart, masaüstünde `p-table` (lazy değil, en fazla 50 satır).
- [ ] **Step 3: Route + menu**
  - `platform.routes.ts`'e `{ path: 'freeze-list', title: 'platformFreezeList', loadComponent: … }` ekle.
  - Menüye `menu.platformFreezeList` (`pi pi-list-check`) ekle.
- [ ] **Step 4: i18n** — tablo halinde üç dile ekle. Anahtarlar:
  - `platformFreezeList.title`, `.lastAttempt`, `.lastConfirmed`, `.failures`, `.lastError`, `.rescanned`
  - `platformFreezeList.versions`, `.search`, `.searchHint`, `.refresh`, `.entries`
  - `routes.platformFreezeList`, `menu.platformFreezeList`

  Türkçe başlık "MASAK dondurma listesi", İngilizce "MASAK freeze list", Almanca "MASAK-Einfrierungsliste".
- [ ] **Step 5: Run + commit** (izin varsa) — `feat(platform): the freeze list's state and search for the team`

---

### Task 17: Belgeler, 375 px kontrolü, bütün doğrulama

- [ ] **Step 1: Docs**
  - `docs/compliance/MASAK-KVKK.md`'yi güncelle:
    - (a) "Değişiklik algılanınca açık ilişkisi olan müşteriler hemen yeniden taranır" → "en geç 30 dakika içinde
      (yarım saatlik iş, sürüm bazlı)".
    - (b) "açık ilişki" tanımı → "cari bakiyesi sıfırdan farklı; sistemde emanet ve teslim edilmemiş iş kaydı yok
      (12.10.2026)".
    - (c) "Uygulama tasarımı → 3"'e bir "Uygulandı" paragrafı ekle: tablo adları, iş adı, uç noktalar.
  - `update-reference` skill'ini çalıştır. `docs/` içinde backend özellik referansı varsa yeni modülü ekler.
- [ ] **Step 2: Full verification** — Global Constraints'teki dört komut. Çıktıları rapora koy.
- [ ] **Step 3: 375×667 browser check** — hafızadaki `browser-check-new-code-recipe` tarifine uy:
  - Yeni API 5123'te, `ng serve` 4300'de (`/api` proxy) açılır.
  - Giriş loopback login relay ile yapılır, kimlik bilgisi satır içine yazılmaz.
  - Senaryo A: TenantAdmin ile `/admin/compliance` boş liste ekranı ve "Listeyi şimdi güncelle".
  - Senaryo B, StoreStaff:
    1. Throwaway DB'de bir kartın TC'sini listede olan bir kayıtla eşle. Test için listeden bir `tckn_vkn` değeri
       kullan. Bunu yalnız throwaway DB'de yap, KuyumSmartTest'te asla.
    2. O müşteriye kasada bir fiş kesmeyi dene → kalıcı "yönetici onayı bekleniyor" uyarısı görülür, sepet durur.
    3. Ağ sekmesinde cevabın `Approval.Required` olduğu ve gövdede liste kelimesi geçmediği görülür.
  - Senaryo C, TenantAdmin:
    1. Zil bildirimi görülür, açılınca inceleme sayfasına gider.
    2. Kart ve kayıt alt alta görülür (375 px).
    3. "Başka kişi" gerekçesiz reddedilir; gerekçeyle kaydedilir.
    4. StoreStaff ile fiş yeniden denenir → geçer.
  - Senaryo D, impersonation: SuperAdmin impersonation ile `/admin/compliance` → 403 metni görülür.
  - Senaryo E: SuperAdmin `/platform/freeze-list` sayfasında sayılar ve arama görülür.

  Her senaryonun ekran görüntüsünü 375×667'de al.
- [ ] **Step 4:** Kendi açtığın süreçleri ve kapları kapat. `git status` → yalnız bu planın dosyaları.
- [ ] **Step 5: Commit** (izin varsa) — `docs(compliance): what the freeze-list screening does and where`.

Kapanış raporunda dokunulan **her** dosya adıyla sayılır (hafıza: `list-every-changed-file`).
