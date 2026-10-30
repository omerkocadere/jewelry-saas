# MASAK 3/3 — İsteğe bağlı kimlik görüntüsü ve kimlik kaydını gösterme (ibraz): uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** İki küçük iş.

1. **İsteğe bağlı kimlik görüntüsü.** Kimlik penceresinde, satıcı dilerse kimliğin ön ve arka yüz fotoğrafını ekleyebilsin.
   Eklemezse işlem yine tamamlanır. Pencerede yöntemlerin ve fotoğrafın serbest olduğu tek satırla söylenir: "Bu
   yollardan dilediğinizi kullanabilirsiniz; kimlik fotoğrafı isteğe bağlıdır."
   (Sahip kararı, 13.10.2026. Md. 6/2 görüntüyü zorunlu tutmaz, yasaklamaz da.)
2. **Kimlik kaydını gösterme (ibraz).** İşletme sahibi müşteri kartında o müşterinin kimlik kayıtlarını görsün. Birini açınca alınan bilgiler ve
imzalı formun fotoğrafı (ya da ekran imzası) görünsün. Denetçi "şu satışın kimlik kaydını göster" derse gösterilebilsin
(Tedbirler Yön. md. 46: kayıtlar "istenince ibraz edilir").

**Neden gerekli:** 2. faz kayıtları ve fotoğrafı veritabanına yazıyor. Ama okuyan bir uç nokta da, gösteren bir ekran da
yok. Bu plan o eksiği ve sahibin istediği isteğe bağlı kimlik fotoğrafını kapatır, başka bir şey yapmaz.

**Kapsam dışı** (sahip kararı, 13.10.2026: "over engineering ve gereksiz şeyler istemiyorum"):
- ŞİB notu,
- 8 yıl sonra silme,
- şifreleme,
- görüntüleme kaydı,
- dışa aktarma,
- fiş detayından ayrı bir giriş.

Tek giriş noktası müşteri kartıdır.

**Spec:** `docs/compliance/MASAK-KVKK.md` → "9. Denetim dışa aktarımı" bölümündeki 13.10.2026 notu.

**Tech Stack:** .NET 10 Minimal API, MediatR, EF Core, xUnit + Testcontainers · Angular 22 (signals, rxResource, PrimeNG 22,
Transloco, Vitest) · Orval.

## Global Constraints

Plan 2'nin (`2026-10-12-masak-2-kimlik-tespiti.md`) Global Constraints bölümü aynen geçerlidir:
- dal `develop`,
- commit yalnız izinle,
- `--artifacts-path`,
- Docker,
- istemci üretim tarifi,
- loglarda kimlik verisi olmaz,
- "mağaza",
- 375×667,
- doğrulama çıtası.

Ek kurallar:
- Uç noktalar **yalnız `TenantAdmin`** içindir (`SecurityExtensions.TenantAdminPolicy`). Satıcı ve stok sorumlusu kimlik
  kaydını görmez.
- Yeni tablo ve ayar **yok**. Tek migration, `IdentityVerification`'a dört boş geçilebilir sütun ekler (B0).

## Görev sırası

B0 → B1 → 2 → F0 → F1 → 4.

---

### Task B0: İsteğe bağlı kimlik görüntüsü — backend

**Files:**
- Modify: `src/backend/Domain/Compliance/IdentityVerification.cs`
  - dört alan: `byte[]? DocumentFront`, `string? DocumentFrontContentType`, `byte[]? DocumentBack`,
    `string? DocumentBackContentType`
  - `Record(...)`'a iki isteğe bağlı parametre: `(byte[] Content, string ContentType)? documentFront`,
    `(byte[] Content, string ContentType)? documentBack`
- Modify: `src/backend/Infrastructure/Data/Configurations/IdentityVerificationConfiguration.cs`. İki içerik türü
  sütunu `HasMaxLength(50).IsUnicode(false)`.
- Modify: `RecordIdentityVerificationCommand.cs`. Komutun sonuna iki isteğe bağlı alan:
  `string? DocumentFront = null, string? DocumentFrontContentType = null, string? DocumentBack = null, string? DocumentBackContentType = null`.
  Handler bunları `Evidence.Decode` ile çözüp `Record`'a geçirir.
- Modify: `RecordIdentityVerificationCommandValidator.cs`. Her biri doluysa `Evidence` alanının kurallarının aynısı
  uygulanır:
  - içerik türü `image/png`, `image/jpeg` ya da `application/pdf` olmalı;
  - baytların imzası türüyle uymalı;
  - `MaxEvidenceBytes`'ı geçmemeli.

  Biri dolu, içerik türü boşsa hata. Kuralları kopyalama: mevcut kanıt kuralını bir yardımcı metoda çıkar, üç alan da
  onu çağırsın.
- Modify: `src/backend/Application/Compliance/Identification/PrivacyNotice.cs`
  - `Version = "2026-10-13"`.
  - "İşlenen veriler" cümlesine "imza örneği"nden sonra şunu ekle: "; alınmışsa kimlik belgesinin ön ve arka yüz
    görüntüsü".
  - "Toplama yöntemi" cümlesine şunu ekle: "kimlik belgesinin görüntüsü yalnız dilerseniz alınır".
- Migration: `AddOptionalDocumentImages`. Plan 2'nin tarifiyle `--no-build` ve `has-pending-model-changes` → "No changes".
- Test: `src/backend/Tests/Compliance/RecordIdentityVerificationTests.cs`'e ekle:

```csharp
    [RequiresDockerFact] public async Task TheDocumentsFrontAndBack_AreKept_WhenGiven()
    // komut + iki küçük JPEG → DocumentFront/DocumentBack baytları ve türleri kayıtta.

    [RequiresDockerFact] public async Task WithoutTheDocumentImages_TheRecordIsStillTaken()
    // alanlar null → başarı, iki sütun null.
```

  Doğrulayıcı testine iki örnek ekle: "PDF imzalı ama türü image/png diyor → hata" ve "ön yüz dolu, tür boş → hata".
  `PrivacyNoticeTests`'e de bir örnek: metin `"ön ve arka yüz görüntüsü"` içerir.

**Uyarı (istemciyle birlikte):** aydınlatma metninin sürümü değişir. Eski sürümü gönderen bir istemci
`Identification.Validation.DisclosureOutdated` alır, F0 ile aynı anda yayına çıkar. Geriye uyumluluk yazılmaz.

- [ ] Step 1: failing tests → Step 2: implement → Step 3: migration → Step 4: run (`FullyQualifiedName~Compliance`,
      `~Common`) → Step 5: commit (izin varsa) — `feat(compliance): an identification may carry the ID document's front and back`

---

### Task B1: Okuma uçları

**Files:**
- Create: `src/backend/Application/Compliance/Identification/VerificationDtos.cs`
- Create: `src/backend/Application/Compliance/Identification/GetCounterpartyVerifications/GetCounterpartyVerificationsQuery.cs`
- Create: `src/backend/Application/Compliance/Identification/GetVerification/GetVerificationQuery.cs`
- Create: `src/backend/Application/Compliance/Identification/GetVerificationFile/GetVerificationFileQuery.cs`
- Modify: `src/backend/Api/Endpoints/Identification.cs` (sahibe ait bir alt grup)
- Modify: `src/backend/Domain/Compliance/IdentityVerification.cs`. `Snapshot`'ın açıklamasındaki "Encrypted in phase 4"
  cümlesini sil; o faz iptal.
- Modify: `AppTranslations.{tr,en,de}.json` (yeni hata kodu)
- Modify: `src/backend/Domain/Compliance/IdentificationErrors.cs` (`VerificationNotFound(int)`)
- Test: `src/backend/Tests/Compliance/VerificationReadTests.cs`

**Interfaces:**
- Produces (operationId = metot adı):
  - `GET /api/Identification/counterparties/{counterpartyId}/verifications` → `List<VerificationListItemDto>`
    (`GetCounterpartyVerifications`)
  - `GET /api/Identification/verifications/{id}` → `VerificationDto` (`GetVerification`)
  - `GET /api/Identification/verifications/{id}/files/{file}` → dosya (`DownloadVerificationFile`), kendi
    `Content-Type`'ıyla. `file`, `enum VerificationFile { Evidence = 1, DocumentFront = 2, DocumentBack = 3 }`'tır ve
    yolda adıyla yazılır (`/files/DocumentFront`). Olmayan bir dosya (ön yüz alınmamış) `VerificationNotFound` döner.
- DTO'lar:
  - `record VerificationListItemDto(int Id, DateTimeOffset VerifiedAt, string VerifiedByFullName, IdentificationMethod Method, int? SaleDocumentId, string? SaleDocumentNo, int? CurrentAccountEntryId)`
  - `record VerificationDto(int Id, DateTimeOffset VerifiedAt, string VerifiedByFullName, IdentificationMethod Method, string DisclosureVersion, int? SaleDocumentId, string? SaleDocumentNo, int? CurrentAccountEntryId, string EvidenceContentType, string? DocumentFrontContentType, string? DocumentBackContentType, CounterpartyIdentityDto Identity)`. Kimlik görüntüsü alınmadıysa iki tür `null`'dır; istemci düğmeyi buna göre gösterir.
  - `Identity`, 2. fazın `CounterpartyIdentityDto`'sudur. Anlık kopyadan (`IdentitySnapshot`) kurulur, kartın bugünkü
    halinden değil. `LastVerifiedAt` alanı `VerifiedAt` olur.
  - `IdentificationErrors.VerificationNotFound(int id)`:
    `Error.NotFound("Identification.Verification.NotFound", "Identification record {0} was not found.", id)`

- [ ] **Step 1: Failing tests** — `VerificationReadTests` (SQL; `TenantSeed`, `FakeCurrentUser`). Kurulum:
  - iki tenant;
  - tenant 1'de bir kart ve iki tespit:
    - biri `PrefilledFormSigned`, JPEG kanıtlı ve bir fişe bağlı. `SaleDocumentId`'yi `ExecuteUpdate` ile ya da 2. fazın
      tespit + fiş test yardımcısıyla ver.
    - biri `HandwrittenForm`, hiç kullanılmamış.

```csharp
    [RequiresDockerFact] public async Task TheCardsRecords_AreListedNewestFirst_WithTheirFis()
    // iki satır; ilki en yeni; fişe bağlı olanda SaleDocumentNo dolu.

    [RequiresDockerFact] public async Task ARecord_ShowsTheIdentityAsChecked_NotAsTheCardIsToday()
    // tespitten sonra kartın adresini değiştir → GetVerification eski adresi döner; Method ve VerifiedByFullName doğru.

    [RequiresDockerFact] public async Task TheEvidence_ComesBackWithItsType()
    // baytlar ve "image/jpeg" aynen döner.

    [RequiresDockerFact] public async Task TheDocumentImages_ComeBack_OnlyWhenTaken()
    // ön/arka yüzlü kayıtta DocumentFront ve DocumentBack döner; yüzsüz kayıtta Identification.Verification.NotFound.

    [RequiresDockerFact] public async Task AnotherTenantsRecord_IsNotFound()
    // tenant 2 kullanıcısı tenant 1'in tespit id'si → Identification.Verification.NotFound (liste: boş).
```

- [ ] **Step 2: Run to verify failure.**

- [ ] **Step 3: Implement**

Üç sorgu da `ITenantScoped`'dır; tenant filtresi kendiliğinden daraltır.
- **Liste:**
  - `context.IdentityVerifications.Where(v => v.CounterpartyId == request.CounterpartyId)`
  - `.OrderByDescending(v => v.VerifiedAt).ThenByDescending(v => v.Id)`
  - fiş numarası için `SaleDocuments`'a sol birleştirme (`DocumentNo`)
  - `.Take(100)` — bir müşterinin kaydı az olur; sayfalama gereksiz.
- **Detay:**
  - satırı oku; yoksa `VerificationNotFound`.
  - `JsonSerializer.Deserialize<IdentitySnapshot>(v.Snapshot, JsonSerializerOptions.Web)`.
  - kopyayı 2. fazın DTO dönüştürücüsüyle `CounterpartyIdentityDto`'ya çevir. `GetCounterpartyIdentityQuery`'deki eşlemeyi
    ortak bir yardımcıya taşı ve ikisi de onu kullansın.
- **Dosya:** `GetVerificationFileQuery(int Id, VerificationFile File)`, `record VerificationFileContent(byte[] Content, string ContentType, string FileName)` döner.
  - Dosya adı `kimlik-{id}-{form|on-yuz|arka-yuz}.{jpg|png|pdf}`.
  - Uç nokta: `Results.File(e.Content, e.ContentType, e.FileName)`. Biçim `Sales.DownloadSaleInvoice` ile aynıdır,
    `.Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")`.

`Identification.cs` içinde mevcut `counter` grubunun yanına yaz:

```csharp
        var owner = groupBuilder.MapGroup(string.Empty).RequireAuthorization(SecurityExtensions.TenantAdminPolicy);

        owner
            .MapGet(GetCounterpartyVerifications, "counterparties/{counterpartyId:int}/verifications")
            .Produces<List<VerificationListItemDto>>(StatusCodes.Status200OK);

        owner
            .MapGet(GetVerification, "verifications/{id:int}")
            .Produces<VerificationDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);

        owner
            .MapGet(DownloadVerificationFile, "verifications/{id:int}/files/{file}")
            .Produces<Stream>(StatusCodes.Status200OK, "application/octet-stream")
            .ProducesProblem(StatusCodes.Status404NotFound);
```

Her handler, dosyadaki komşuları gibi `internal static` olur ve bir satırlık `/// <summary>` taşır:
- "List a customer's identification records"
- "Get one identification record"
- "Download an identification record's signed form, signature or ID image"

Çeviri, `Identification.Verification.NotFound`:

| Dil | Metin |
|---|---|
| tr | {0} numaralı kimlik kaydı bulunamadı. |
| en | Identification record {0} was not found. |
| de | Identifizierungsdatensatz {0} wurde nicht gefunden. |

- [ ] **Step 4: Run** — `FullyQualifiedName~Compliance` ve `FullyQualifiedName~Common` PASS (OpenApiContractTests,
      ErrorTranslationTests).
- [ ] **Step 5: Commit** (izin varsa) — `feat(compliance): the owner can read back an identification record and its signed form`

---

### Task 2: API istemcisini üret

Plan 2 Görev 8'in tarifi. Beklenen değişiklikler:
- `identification.service.ts`'e üç metot eklenir;
- yeni modeller: `VerificationListItemDto`, `VerificationDto`.

Başka bir değişiklik olmamalı. Ardından kullanıcıya "5122 yeniden başlatılmalı" de; migration yok.

---

### Task F0: İsteğe bağlı kimlik görüntüsü — kimlik penceresi

**Files:**
- Modify: `src/angular/src/app/shared/compliance/identity-dialog/identity-dialog.ts` + `.html` + `.spec.ts`
- Modify: i18n dosyaları

**Değişiklikler:**
- Modele iki alan eklenir: `documentFront: Evidence | null` ve `documentBack: Evidence | null`. İkisi de zorunlu değildir,
  şemada kural yoktur.
- Komut kurulurken şu alanlar gönderilir: `documentFront: m.documentFront?.data ?? null`,
  `documentFrontContentType: m.documentFront?.contentType ?? null` ve arka yüz için aynısı.
- Şablonda, yöntem seçiminin hemen altına tek satır yardım metni (`text-sm text-muted-color`) eklenir:
  `identification.methodsHint`.
- Kanıt bölümünün altına, her üç yolda da görünen, varsayılan kapalı bir bölüm eklenir: `p-panel [toggleable]="true"
  [collapsed]="true"`, başlık `identification.documentImages`. İçinde iki `<app-evidence-photo>` vardır (ön yüz ve arka
  yüz). Mevcut bileşen kullanılır, ancak "çek" düğmesinin etiketi her kullanımda farklı olmalı. Bunun için bileşene
  `takeLabel` ve `retakeLabel` girdileri ekle; varsayılanları bugünkü anahtarlar olsun.
- **Dosyadan yükleme — `evidence-photo` bileşeninin kendisinde, her kullanımda (form fotoğrafı dahil)** (sahip,
  13.10.2026).
  - Bugünkü tek `<input type="file" … capture="environment">` telefonda doğrudan kamerayı açar ve dosya seçtirmez.
  - Bileşen iki gizli input ve iki düğme taşır:
    - **"Fotoğraf çek"** → `accept="image/*" capture="environment"`
    - **"Dosyadan yükle"** → `accept="image/*,application/pdf"`, `capture` yok. Telefonda galeri ya da dosyalar,
      masaüstünde dosya seçici açar.
  - İkisi de aynı `pick(...)` yolundan geçer: resim küçültülür, PDF ≤ 5 MB olduğu gibi gider.
  - Düğmeler telefonda alt alta, `sm:` ile yan yana durur.
  - Spec'e "the upload button opens a picker without capture" ekle: ikinci input'ta `capture` özniteliği yoktur ve
    `accept` PDF'i içerir.
  - i18n: `identification.evidence.upload` = "Dosyadan yükle" (üç dil).

**Spec:**
- "sends the document images when taken": iki fotoğraf seçilir, komutta dört alan dolu gider.
- "records without them": fotoğraf yok, komutta dört alan `null` gider, kayıt geçer.

**i18n** (üç dil):

| Anahtar | tr-TR |
|---|---|
| `identification.methodsHint` | Bu yollardan dilediğinizi kullanabilirsiniz. Kimlik fotoğrafı isteğe bağlıdır. |
| `identification.documentImages` | Kimlik fotoğrafı (isteğe bağlı) |
| `identification.documentFront.take` | Ön yüzün fotoğrafını çek |
| `identification.documentBack.take` | Arka yüzün fotoğrafını çek |

- [ ] Step 1: failing specs → Step 2: implement → Step 3: run (`--include src/app/shared/compliance`) + lint → Step 4:
      commit (izin varsa) — `feat(compliance): the counter may add the ID document's photos, and is told every way is open`

---

### Task F1: Müşteri kartında "Kimlik kayıtları"

**Files:**
- Create: `src/angular/src/app/features/counterparties/counterparty-detail/identification-records/identification-records.ts` + `.html` + `.spec.ts`
- Create: `src/angular/src/app/features/counterparties/counterparty-detail/identification-records/identification-record-dialog.ts` + `.html` + `.spec.ts`
- Modify: `src/angular/src/app/features/counterparties/counterparty-detail/counterparty-detail.ts` + `.html`
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Consumes: `IdentificationService.getCounterpartyVerifications`, `getVerification`, `downloadVerificationFile`. Görev 2'nin
  ürettiği adları oku.

Bu parçalar yalnız müşteri kartında kullanılır, o yüzden `shared/`'a değil o özelliğin klasörüne konur.

**Sekme.**
- `counterparty-detail.ts`'teki `type DetailTab = 'notes' | 'entries' | 'crm'`'ye `'identification'` ekle.
- Sekme yalnız `session.isTenantAdmin()` iken görünür. Sekmeler başka bir role gizleniyorsa aynı deseni izle; yoksa
  `@if` ile göster.
- Sekmenin içeriği `<app-identification-records [counterpartyId]="customer.id" />`.

**`identification-records`** (liste):
- `rxResource`: `params: () => this.counterpartyId()`, `stream`: `getCounterpartyVerifications(id, suppressErrors())`.
  Hata için `app-load-error` ve yeniden dene.
- Kayıt yoksa: `app-empty-state`, metni `identification.records.empty`.
- Her satır bir düğmedir ve dokununca diyaloğu açar. İçinde şunlar yazar:
  - tarih,
  - yöntem (`identification.method.*`, 2. fazın anahtarları),
  - kimin aldığı,
  - fiş numarası, ya da "Cari tahsilat/ödeme", ya da "İşlemde kullanılmadı".
- Telefonda tek sütun kart listesi; geniş ekranda aynı liste. Satır az olduğu için `p-table` gerekmez.

**`identification-record-dialog`** (`AppDialog`; girdi `verificationId`, model `visible`):
- `getVerification(id, suppressErrors())` ile okunur.
- Bilgiler bir `dl` içinde, 2. fazın `identification.field.*` etiketleriyle yazılır. Boş alanlar yazılmaz; boş formda yalnız
  ad ve TC dolu gelir.
- **Kanıt:**
  - Tür `image/*` ise `downloadVerificationFile(id, 'Evidence')` ile `Blob` okunur ve
    `URL.createObjectURL(blob)` ile `<img class="w-full rounded-border border border-surface">` içinde gösterilir.
    Diyalog kapanınca ya da bileşen yok edilince `URL.revokeObjectURL` çağrılır (`DestroyRef.onDestroy`).
  - Tür `application/pdf` ise bir "Formu indir" düğmesi olur:
    `FileDownloadHelper.saveAs(blob, 'kimlik-{id}.pdf')`. `sale-invoice-panel.ts`'teki kullanım örnektir.
  - Her türde bir "İndir" düğmesi de olur. Denetçiye dosya olarak verilebilsin diye aynı `saveAs` kullanılır.
- **Kimlik fotoğrafı:** `documentFrontContentType` ya da `documentBackContentType` doluysa "Kimlik fotoğrafı" başlığı
  altında aynı biçimde gösterilir: `'DocumentFront'` ve `'DocumentBack'`, resimse `<img>`, PDF ise indir düğmesi. Alınmadıysa
  bölüm hiç çizilmez.
- Alt satırda şunlar yazar: "Aydınlatma metni sürümü: {{version}}" ve "Kaydı alan: {{name}}, {{date}}".

**Spec'ler:**
- liste: iki kaydı sırayla gösterir; fişe bağlı olanda fiş numarası yazar; boşken boş durum metni görünür.
- diyalog:
  - JPEG kanıtta `<img>` bir `blob:` adresiyle görünür (`URL.createObjectURL`'i `vi.fn` ile ez).
  - PDF kanıtta "Formu indir" düğmesi `saveAs`'i çağırır.
  - kapanınca `revokeObjectURL` çağrılır.
- detay: `isTenantAdmin` yanlışken sekme yoktur.

**i18n** (üç dil, alfabetik):

| Anahtar | tr-TR |
|---|---|
| `counterpartyDetail.tab.identification` | Kimlik kayıtları |
| `identification.records.empty` | Bu müşteri için kimlik kaydı yok. |
| `identification.records.forFis` | Fiş {{number}} |
| `identification.records.forEntry` | Cari tahsilat/ödeme |
| `identification.records.unused` | İşlemde kullanılmadı |
| `identification.record.title` | Kimlik kaydı |
| `identification.record.takenBy` | Kaydı alan: {{name}}, {{date}} |
| `identification.record.notice` | Aydınlatma metni sürümü: {{version}} |
| `identification.record.download` | İndir |
| `identification.record.downloadPdf` | Formu indir |
| `identification.record.documentImages` | Kimlik fotoğrafı |

İngilizce ve Almancayı aynı anlamla yaz. Sekme anahtarının adını, detaydaki mevcut sekme anahtarlarının biçimine göre
düzelt.

- [ ] Step 1: failing specs → Step 2: implement → Step 3: run (`--include src/app/features/counterparties`) + `npm run lint`
      → Step 4: commit (izin varsa) — `feat(counterparties): the owner sees a customer's identification records`

---

### Task 4: Belgeler, 375 px, doğrulama

- [ ] `docs/compliance/MASAK-KVKK.md` "9." bölümündeki notun altına "Uygulandı: uç noktalar ve ekran" ekle.
      `update-reference` skill'ini çalıştır.
- [ ] Global Constraints'teki doğrulama komutları; çıktılar rapora.
- [ ] 375×667. Throwaway DB, hafızadaki `browser-check-new-code-recipe`.
  - TenantAdmin ile 2. fazın akışından geçmiş bir müşterinin kartı → "Kimlik kayıtları" → kayıt açılır → form fotoğrafı
    görünür → "İndir" dosyayı indirir.
  - StoreStaff ile aynı kartta sekme yoktur.
  - Uç noktaya doğrudan istek 403 döner.
- [ ] `git status` → yalnız bu planın dosyaları. Kapanış raporunda her dosya adıyla sayılır.
