# Satış fişine fatura kesme — uygulama planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans (seçilen yöntem: satır içi yürütme) or
> superpowers:subagent-driven-development to implement this plan task-by-task. Her faz bir `Task`.

## Context

E-fatura altyapısı (Innova PayFlex, e-Arşiv / e-Fatura, özel matrah) bugün yalnız ikas siparişleri için
çalışıyor. Mağazadaki tezgâh satışı (fiş = `SaleDocument`) faturalanamıyor; oysa ürün tanıtımı "fatura
satıştan kopmaz" diyor. Bu plan aynı fatura motorunu ikinci bir kaynağa, satış fişine açar.

Motor yeniden kullanılabilir durumda, ama dört yerde ikas'a ya da internet satışına bağlı:

- Fatura kaydı (`OrderInvoice`) ikas sipariş kimliğiyle anahtarlı; fişi gösterecek yeri yok.
- `OrderInvoiceIssuer` doğrudan `IkasInvoiceSource` alıyor ve her gönderimden sonra ikas'a yazmaya çalışıyor.
- Her e-Arşiv "internet satışı" olarak gidiyor; yalnız internet satışı ön eki kabul ediliyor; web adresi ve
  kargo firması zorunlu.
- Ayarlar `/api/marketplace/invoicing` altında, Marketplace modülüne kilitli. Yalnız Core planı olan mağaza
  bugün fatura ayarı kaydedemiyor.

Hedef: sade bir ilk sürüm. Satışın göründüğü her yerde "Fatura kes" var, önizleme gösterilir, işçilik payı ve
KDV oranı düzenlenebilir, aynı satışa ikinci fatura kesilemez.

## Kararlar (kullanıcı onaylı, bağlayıcı)

| Konu | Karar |
|---|---|
| Kapsam | Yalnız **satış** fişleri. Alış, hurda, takas bu sürümde yok. |
| Buton yeri | Satışın gösterildiği her yer: fiş detayı, fiş listesi, cari hareketler. |
| Yetki | Kesme, yenileme, PDF: yalnız sahip ve stok sorumlusu (`CanManageStorePolicy`). Personel yapamaz. |
| Müşteri | Müşterisiz fişe fatura yok. Alıcı her zaman fişin müşterisi. |
| TCKN | Bireysel müşteride TCKN yoksa `11111111111` kullanılır; TCKN zorlanmaz. |
| Vergi varsayılanı | Fişin türüne göre gelir, kesmeden önce **işçilik payı (%)** ve **KDV (%)** düzenlenebilir. |
| Altın fişi | Takı, sarrafiye ve külçe aynı: ikas kuralı (özel matrah 805, ayarlardaki işçilik payı, %20 KDV). |
| Sabit fiyatlı fiş | Saat, aksesuar: tutarın tamamı %20 KDV'li normal satış faturası. |
| Tetikleme | Yalnız elle, butonla. Fişler için otomatik kesim yok. |
| Fiş iptali | Faturalı fiş iptal edilebilir; onay penceresi fatura numarasını ve "faturayı PayFlex'ten ayrıca iptal edin" uyarısını gösterir. |

MASAK-KVKK belgesinden gelen, soru sorulmadan sabitlenenler: fatura kaydı alıcı verisi tutmaz (müşteri
kartına bağlanır, alıcı kesim ve PDF anında okunur); PDF saklanmaz; kimlik verisi loga, bildirime, S3'e
gitmez; açık rıza kutusu yok.

Gümüş fişi kullanıcıya sorulmadı; plan mantıklı varsayılanı koyar (özel matrah 808, aynı pay, %20) ve
PayFlex test servisinde doğrulanacaklar listesine alır.

## Genel kısıtlar

- **Canlı fatura asla kesilmez.** `Invoicing:AllowLive` kapalı kalır; ikas'a yazılmaz. Tüm doğrulama
  Simulation modunda, PayFlex denemeleri yalnız test servisinde.
- PayFlex test bilgileri hiçbir repo dosyasına yazılmaz (`PAYFLEX_TEST_*` ortam değişkenleri).
- Eski veri için uyumluluk katmanı yok: tablo ve DTO adları serbestçe değişir.
- Backend her zaman launch profile ile (`dotnet run`); `--no-launch-profile` Production'ı prod DB'ye açar.
- Kullanıcının 5122'deki backend'i `bin`'i kilitler: derleme ve test `--artifacts-path src/backend/Tests/bin/alt`
  ile; Orval üretimi 5123'teki ikinci örnekten.
- Docker Desktop açık olmalı; testlerde atlanan (Skipped) 0 olmalı. 7 `PayFlexTestEnvironmentTests` test
  bilgisi olmadan atlanır, bu beklenir.
- `src/angular/src/app/core/api/` elle düzenlenmez.
- Ürün metninde "mağaza". Altı yerelleştirme dosyasının hepsi.
- Çalışma ana klasörde, `feat/sale-invoicing` dalında yürür (kullanıcı kararı, 2026-10-03; worktree yok).
- Her faz, testleri yeşilken bu dala yerel olarak commit'lenir. Push ve PR yalnız kullanıcı isteyince.
- Commit mesajları İngilizce, sonu: `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Hedef tasarım

### Fatura edilebilir satış: tek kural, tek yer

`Application/Sales/Invoicing/Common/SaleInvoiceRules.cs` içinde, olgular üzerinde saf bir fonksiyon. Listeler
de kesim de bunu kullanır. Para/mal ayrımı için mevcut `GoodsKindExtensions.ItemToGoodsKind` ve
`ToGoodsKind(TenderKind)` (`Application/Sales/Common/GoodsKind.cs`) kullanılır.

| Sıra | Koşul | Tutmazsa hata kodu |
|---|---|---|
| 1 | Fiş `Completed` | `Invoicing.Sale.Cancelled` |
| 2 | Müşterisi var | `Invoicing.Sale.CustomerRequired` |
| 3 | Para birimi TRY | `Invoicing.Invoice.UnsupportedCurrency` |
| 4 | Hiçbir tahsilat kalemi mal değil (takas, alış yok) | `Invoicing.Sale.NotASale` |
| 5 | En az bir mal kalemi var | `Invoicing.Sale.NothingSold` |

Fatura toplamı = mal kalemlerinin `LineTotal` toplamı. Nakit kalemler (para üstü, döviz) toplama girmez.

### Vergi planı

`Domain/Invoicing/` içinde soyut `InvoicePlan` ve iki somut plan. Tek kayıtta birleştirilmez: standart
faturada pay ve özel matrah alanları ölü kalırdı.

| Fiş türü (`SaleKind`) | Şema (`TaxScheme`) | Varsayılan | Satırlar |
|---|---|---|---|
| Gold | `GoldSpecialBase` (805) | pay = ayarlardaki, KDV 20 | Altın %0 + İşçilik |
| Silver | `SilverSpecialBase` (808) | pay = ayarlardaki, KDV 20 | Gümüş %0 + İşçilik |
| FixedCost | `Standard` | KDV 20 | Satılan her ürün bir satır |

- `SpecialBasePlan.Create(scheme, total, currency, laborSharePercent, vatPercent, items)`
- `StandardPlan.Create(currency, vatPercent, items)`: satır başına `net = RoundMoney(brüt / (1 + oran))`,
  `kdv = brüt − net`; toplamlar satırların toplamı, kuruşu kuruşuna kapanır.
- `TaxSchemes`: kod ve gerekçe metni, metal satır adı, `DefaultVatPercent = 20`,
  `AllowedVatPercents = [1, 10, 20]`. `GoldJewelryTax` silinir. %0 KDV istisna faturası gerektirir, kapsam dışı.
- `InvoicedItem` isteğe bağlı `Total` kazanır (standart planın satırları saklanan kalemlerden yeniden kurulur).

### Fatura kaydı

`OrderInvoice` adı fiş için yalan olur; yalnız yalan söyleyecek adlar değişir.

| Eski | Yeni |
|---|---|
| `OrderInvoice`, tablo `OrderInvoices` | `Invoice`, `Invoices` |
| `OrderInvoiceStatus`, `OrderInvoiceLine` | `InvoiceStatus`, `InvoiceLine` |
| `ChannelOrder` | `InvoiceSource` (`.Order(...)`, `.Sale(tenantId, saleDocumentId, documentNo)`) |
| `OrderInvoiceIssuer`, `OrderInvoiceStateDto`, `OrderInvoiceFile` | `InvoiceIssuer`, `InvoiceStateDto`, `InvoiceFile` |
| `OrderNumber` kolonu | `SourceNumber` |

Gerçekten ikas siparişine ait olanlar adını korur: `IssueOrderInvoiceCommand`, `PreviewOrderInvoiceQuery`,
`OrderInvoiceDraft`, `OrderInvoiceStates`, `GetUnresolvedOrderInvoicesQuery`.

`Invoice` yeni alanlar: `int? SaleDocumentId`, `TaxScheme Scheme`, `decimal VatPercent`; `Channel`,
`ExternalOrderId` ve `LaborSharePercent` nullable olur. Kaynak türü saklanmaz, hangi alanın dolu olduğundan
türetilir. `Infrastructure/Data/Configurations/InvoiceConfiguration.cs`:

```
CHECK  CK_Invoices_OneSource: ya SaleDocumentId dolu, ya (Channel + ExternalOrderId) dolu
UNIQUE (TenantId, Channel, ExternalOrderId, Mode)  WHERE ExternalOrderId IS NOT NULL
UNIQUE (TenantId, SaleDocumentId, Mode)            WHERE SaleDocumentId IS NOT NULL
LiveNotRecorded ve Status IN (4,5) indeksleri:     AND ExternalOrderId IS NOT NULL
FK SaleDocumentId -> SaleDocuments, OnDelete Restrict
```

İkinci unique indeks "aynı satışa ikinci fatura yok" güvencesidir: mevcut "önce kaydı al, sonra PayFlex'i
çağır" akışı ve `DbUpdateException` yarış yakalaması aynen çalışır. Güvence mod başınadır (demo faturası
gerçeğini engellemez), ikas'taki gibi.

### Motor

- `Application/Invoicing/Common/InvoiceIssuer` kaynaktan bağımsız olur:
  `IssueAsync(settings, InvoiceSource source, InvoiceDraft draft, origin, ct)`,
  `FindAsync(source, mode, ct)`, `RefreshAsync(...)`, `DownloadPdfAsync(...)`.
- `InvoiceDraft(InvoicePlan Plan, InvoiceBuyer Buyer, DateTimeOffset SoldAt, OnlinePayment? Payment)`.
  `Payment` boşsa tezgâh satışıdır.
- ikas'a geri yazım fatura kilidinin içinde kalmak zorunda; bu yüzden sarmalayıcıya taşınmaz,
  `IChannelInvoiceRecorder` olarak enjekte edilir (`IkasInvoiceRecorder`, bugünkü `RecordInChannelAsync`
  gövdesi) ve yalnız sipariş kaynaklı faturada çağrılır.
- Eksik ön ek `RouteAsync` içinde, kayıt alınmadan önce reddedilir.

### PayFlex ve ayarlar

- `PayFlexAccount(Environment, InstitutionId, Username, OnlineEArchivePrefix?, CounterEArchivePrefix?,
  EInvoicePrefix, SenderAlias)` ve `PrefixFor(kind, sourceKind)`. En az bir e-Arşiv ön eki zorunlu.
- `PayFlexClient.VerifyAsync` verilen her ön eki kendi türüne göre doğrular (tezgâh ön eki "arşiv" olmalı,
  "internet" olmamalı).
- `SellerIdentity.IsComplete` web adresini istemez; `InvoicingSettings.CanIssue(sourceKind)` internet
  satışı için web adresi ve kargoyu ayrıca ister. `SetAutoIssue` internet koşulunu kullanır.
- `PayFlexContractMapper`: özel matrahta tip 6, standartta tip 1; tezgâh e-Arşiv'inde `InvoiceSaleType = 1`,
  `OnlineSaleInfo` ve `OrderReference` yok; not "Fiş No: …"; şemanın kodu ve gerekçesi; KDV oranı plandan;
  fatura düzeyinde vergi alt toplamı **oran başına bir tane** (bugün satır başına); `TaxableAmount`
  standart satırda satır tutarı.
- `DemoInvoiceRenderer`: fiş ifadeleri, web ve kargo satırı yalnız varsa.

### Modül kapısı

- Yeni `Api/Endpoints/Invoicing.cs`: `/api/invoicing`, `RequiredModule => None`, `TenantAdminPolicy`;
  ayarlar GET/PUT, mod, PayFlex hesabı PUT/DELETE. `SubscriptionStatusMiddleware.ReadOnlyPaths` listesine
  `/api/invoicing` eklenir.
- `MarketplaceInvoicing.cs` yalnız `auto-issue` ve `unresolved` ile kalır.
- Angular ayar sayfası `features/invoicing/` altına, rota `/admin/invoicing` (plandan bağımsız mağaza,
  kullanıcı, abonelik ekranlarının yanına).

### API (Sales grubu, Core)

`Api/Endpoints/Sales.cs`, `supervisor` grubu (`CanManageStorePolicy`). Fişe erişim her handler'da
`VaultAccess.EnsureReadableAsync` ile (fişi açmakla aynı kural; `FindWritableAsync` kapalı kasayı reddeder,
kullanılmaz).

| Uç | Döner |
|---|---|
| `GET /api/Sales/{id}/invoice` | `InvoiceStateDto` (diyalog için) |
| `GET /api/Sales/{id}/invoice/preview?laborSharePercent=&vatPercent=` | `SaleInvoicePreviewDto` |
| `POST /api/Sales/{id}/invoice` gövde `{ mode, laborSharePercent?, vatPercent? }` | `InvoiceStateDto` |
| `POST /api/Sales/{id}/invoice/refresh` | `InvoiceStateDto` |
| `GET /api/Sales/{id}/invoice/file` | PDF |

- `SaleInvoicePreviewDto`: `Mode, Scheme, BuyerName, BuyerIsCompany, BuyerIdentified, LaborSharePercent?,
  VatPercent, DefaultLaborSharePercent?, DefaultVatPercent, AllowedVatPercents, Figures`. Kimlik no ve adres
  **yok**. Rakamları hep sunucu hesaplar; istemciden rakam kabul edilmez.
- `SaleInvoiceBadgeDto(InvoiceStatus? Status, InvoicingMode Mode, string? InvoiceNumber, bool CanIssue)`:
  `SaleDocumentDto.Invoice`, `SaleDocumentListItemDto.Invoice`, `CurrentAccountEntryDto.Invoice` (yalnız
  fişten doğan, düzeltme olmayan satırlar). `null` = gösterilecek ve yapılacak bir şey yok.
- Doğrulayıcılar: pay 0 ile 100 arası (uçlar hariç), KDV `AllowedVatPercents` içinde.

### Alıcı

`SaleInvoiceDraft.BuyerOf(Customer)`, her istekte müşteri kartından okunur (çöp kutusundaki müşteri dahil).

- Kurumsal: `TaxNumber` rakamları 10 ya da 11 hane olmalı, yoksa `Invoicing.Sale.CustomerTaxNumberInvalid`;
  unvan `FullName`.
- Bireysel: `NationalId`, yoksa `InvoiceBuyer.UnidentifiedPerson`.
- Adres: `Address ?? "-"`, ilçe `"-"`, `City ?? "-"`, ülke "Türkiye" (ikas'taki yedeklerle aynı).
- Test modunda mevcut `PayFlexInvoiceComposer.BuyerFor` kişiyi "TEST ALICI" ile değiştirir.

### Ön yüz

- `shared/invoicing/` (iki tüketici olduğu için): `invoice-figures/` (taşınır; satırlar `$index` ile izlenir),
  `invoice-labels.ts` (`ikas-labels.ts` içindeki genel fatura etiketleri), `sale-invoice-chip/`,
  `sale-invoice-dialog/`. Dosyadan içe aktarılır, `@shared/ui` barrel'ından değil.
- **Tek diyalog işi yapar ve kendisi onaydır** (üstüne ikinci onay penceresi yok): alıcı satırı, iki alan
  (işçilik payı, KDV seçimi), sunucunun yeniden hesapladığı rakamlar (`debounced` + `rxResource`), mod
  uyarısı, "Fatura kes". Fatura varsa durum, yenile, PDF indir. İlk önizleme varsayılanları getirir, form
  onlardan doldurulur.
- **Ekran başına tek diyalog örneği**, satır başına değil; çip yalnız `(open)` yayar.
- Çip yalnız `canManageStore()` için düğmedir; diğer roller düz durum etiketi görür.
- Giriş noktaları:
  - `features/pos/sale-detail/`: durum satırında çip; iptal onayına fatura cümlesi.
  - `features/pos/sale-list/`: kart `<li>` olur, çip `<a>` dışındaki şeritte (düğme bağlantının içine girmez).
  - `features/customers/customer-detail/customer-entries/`: fişe bağlantı (bugün yok) ve çip.
- Kasa hareketleri ve ürün detayı zaten fişe bağlanıyor; ek iş yok.
- `notification-bell.ts`: fiş faturası bildirimi `/sales/{id}` açar; durdurma bildirimi `/admin/invoicing`.

## Fazlar

### Task 1: Faz 0 — Yeniden adlandırma ve taşıma (davranış değişmez)

Yukarıdaki ad tablosu; nötr dosyalar `Application/Marketplace/Invoicing/` altından `Application/Invoicing/`
altına (Common, GetSettings, UpdateSettings, ChangeMode, SavePayFlexAccount, RemovePayFlexAccount).
`Application/DependencyInjection.cs`, `Infrastructure/Services/Invoicing/*`, `InvoiceAutoIssueJob.cs`.
i18n anahtar ön eki `marketplace.invoicing.` yerine `invoicing.` (mekanik; grep sıfır dönmeli).
Test: `OrderInvoiceTests` yerine `InvoiceTests`; `Tests/Invoicing/*` yalnız ad düzeltmesiyle yeşil.

### Task 2: Faz 1 — Domain

`Invoice.cs`, `InvoiceSource.cs`, `TaxScheme.cs`, `InvoicePlan.cs`, `SpecialBasePlan.cs`, `StandardPlan.cs`,
`InvoicingSettings.cs`, `InvoicingErrors.cs` (nötr hatalar "sipariş" demez).
Testler: `InvoiceTests` (fiş kaynaklı kayıt, kanala asla yazılmaz), `SpecialBasePlanTests` (808, başka KDV
oranı), yeni `StandardPlanTests` (her kalem bir satır, toplam kuruşa kapanır, saklanan kalemlerden aynı plan),
`InvoicingSettingsTests` (tezgâh faturası kargo ve web istemez, ön ek seçimi).

### Task 3: Faz 2 — Yapılandırma ve migration

`InvoiceConfiguration.cs`, `InvoicingSettingsConfiguration.cs`, `IApplicationDbContext.cs`,
`ApplicationDbContext.cs`. Migration `GeneralizeInvoices`; elle kontrol: `RenameTable` / `RenameColumn`
üretilmiş olmalı (sil-yarat değil).

### Task 4: Faz 3 — Motor

`InvoiceIssuer`, `IChannelInvoiceRecorder`, `IkasInvoiceRecorder`, `OrderInvoiceDraft`,
`PayFlexInvoiceComposer`, `PayFlexModels`, `PayFlexClient.VerifyAsync`, `PayFlexContractMapper`,
`DemoInvoiceRenderer`. Kaynak korumaları: `InvoiceAutoIssueRun.Unsettled` (ikinci yarı yalnız sipariş),
`GetUnresolvedOrderInvoicesQuery` (yalnız sipariş), `InvoicingNotifier` (yük `SaleDocumentId?` taşır).
Testler: `OrderInvoiceRequestTests`, `PayFlexInvoiceComposerTests`, `PayFlexContractMapperTests` uyarlanır;
eklenir: tezgâh e-Arşiv'i normal satıştır ve `OnlineSaleInfo` taşımaz, standart fatura oran başına tek alt
toplam taşır, gümüş 808 taşır, KDV oranı planınkidir.

### Task 5: Faz 4 — Satış dilimi

`Application/Sales/Invoicing/`: `Common/{SaleInvoiceRules, SaleInvoiceDraft, SaleInvoiceReader,
SaleInvoiceBadges}.cs`, `PreviewSaleInvoice`, `IssueSaleInvoice`, `RefreshSaleInvoice`, `GetSaleInvoice`,
`GetSaleInvoiceFile` (komut ve handler aynı dosyada, doğrulayıcı ayrı). `GetSaleByIdQuery`, `GetSalesQuery`,
`GetCurrentAccountEntriesQuery` rozet ekler.
Testler (`Tests/Sales/Invoicing/`): `SaleInvoiceRulesTests` (ret başına bir vaka), `SaleInvoiceDraftTests`
(altın 805, sabit fiyat kalem başına satır, para üstü toplam dışı, TCKN'siz birey, vergi no'suz şirket ret),
`SaleInvoiceRequestTests` (SQL: ikinci dokunuş reddedilir, eşzamanlı iki kayıt tek fatura bırakır, stok
sorumlusu yalnız çalıştığı kasanın fişini keser, fiş faturası ikas'a yazılmaz, tur bekleyen fiş faturasını
sonuçlandırır, "Kesilemeyenler" yalnız sipariş tutar). Test sınıfı faturalarını `DisposeAsync` içinde siler;
`TestSupport/EmptyDrawer.cs` önce faturaları siler (Restrict FK 16 seeder'ı kırmasın).

### Task 6: Faz 5 — API ve backend yerelleştirme

`Sales.cs`, yeni `Invoicing.cs`, `MarketplaceInvoicing.cs`, `SubscriptionStatusMiddleware.cs`,
`ModuleGateEndpointFilterTests` (`None` listesine `Invoicing`), `AppTranslations.{tr,en,de}.json`:
`Invoicing.Sale.*`, `Invoicing.Invoice.*` (nötr), `Invoicing.Settings.OnlineSaleIncomplete`,
`Invoicing.PayFlex.{PrefixNotForCounterSales, CounterPrefixMissing, OnlinePrefixMissing}`, doğrulama ve
alan adları.

### Task 7: Faz 6 — İstemci üretimi

5123'te yeni kodla ikinci örnek, ardından Orval.

### Task 8: Faz 7 — Ön yüz

`shared/invoicing/*`, `features/invoicing/*` (ayar ekranı: web, kargo, internet ön eki, otomatik kesim yalnız
`canUseModule('Marketplace')` ile; tezgâh ön eki yalnız `canUseModule('Core')` ile),
`features/admin/admin.routes.ts`, `features/marketplace/marketplace.routes.ts`, `core/layout/menu-items.ts`,
`notification-bell.ts`, üç giriş noktası, üç i18n dosyası (`invoicing.sale.*`, `invoicing.scheme.*`,
`invoicing.line.*`, `invoicing.settings.counterPrefix.*`, `sale.cancelInvoiceNote.*`,
`currentAccount.openFis`). PrimeNG `InputNumber` / `Select` işaretlemesi yazılmadan önce `#primeng` MCP'sine
bakılır (bu oturumda bağlanamadı).
Spec'ler: `sale-invoice-dialog.spec.ts`, taşınan `invoicing-settings.spec.ts`, bölünen `ikas-labels.spec.ts`.

### Task 9: Faz 8 — PayFlex test servisi denemeleri

(aşağıdaki tablo; isteğe bağlı `PayFlexTestEnvironmentTests`).

### Task 10: Faz 9 — Belgeler

`update-reference` becerisi: `docs/marketplace/IKAS-INTEGRATION.md`,
`docs/marketplace/PAYFLEX-EINVOICE-NOTES.md` §9.0, `docs/pos/POS-SALES-SYSTEM.md`,
`docs/compliance/MASAK-KVKK.md` (yurt dışı aktarım maddesi yalnız `OrderInvoice` ve ikas'ı anıyor). Kullanıcı
kararı kayda geçer: külçe altın sarrafiye gibi değerlendirilir.

## Yeniden kullanılacaklar

| İhtiyaç | Mevcut |
|---|---|
| Fişe erişim | `VaultAccess.EnsureReadableAsync`, `.Accessible(currentUser)` — `Application/Vaults/Common/VaultAccess.cs` |
| Para mı mal mı | `GoodsKindExtensions` — `Application/Sales/Common/GoodsKind.cs` |
| Geçerli mod | `GetInvoicingModeAsync` — `InvoicingSettingsExtensions.cs` |
| Yuvarlama, ad bölme, test alıcısı | `ValuationMath.RoundMoney`, `InvoiceParty.SplitName`, `PayFlexInvoiceComposer.BuyerFor` |
| Akış örneği (ön yüz) | `features/marketplace/ikas/ikas-order-invoice/order-invoicing.ts` |
| Diyalog | `app-dialog` (`shared/ui/dialog`), `SIGNAL_FORM`, `submitToApi` |
| Komut, indirme, okuma | `runBusy` + `lastValueFrom`, `FileDownloadHelper.saveAs`, `valueOr` / `heldValue`, `suppressErrors()` |
| Listede satırın değişmesi | `ikas-orders.ts` içindeki `invoiceMoves` yerel eşleme deseni |
| Fiş iptal onayı | `ConfirmDialogHelper.confirmCancel` |

## PayFlex test servisinde doğrulanacaklar

| Deneme | Reddedilirse |
|---|---|
| Tezgâh e-Arşiv'i: normal satış ön eki, `InvoiceSaleType` 1, `OnlineSaleInfo` yok, 805 | Fiş faturası yalnız Simulation'da kalır (PayFlex modlarında kendi hatasıyla reddedilir), Innova'ya sorulur. |
| Standart fatura (tip 1), kalem başına satır, %20, oran başına tek alt toplam | KDV fatura toplamından hesaplanıp en büyük kalana göre dağıtılır; son çare tek satır. |
| Gümüş 808, 805 ile aynı yerde | Gümüş fişleri PayFlex modlarında kendi hatasıyla reddedilir; demo çalışır. |
| Özel matrahta %1 ya da %10 | Özel matrah şemalarında KDV seçimi 20 ile sınırlanır. |
| `VerifyAsync`: normal ön ek tezgâh için geçer, internet ön eki tezgâh için kalır | — |

## Doğrulama

```powershell
dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt
dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt   # Docker açık, Skipped 0
cd src/angular; npm run lint
cd src/angular; npx ng build --output-path <scratch>/ngbuild
```

Ayrıca: `marketplace.invoicing.` ve `OrderInvoices` için grep sıfır; chunk tablosunda `shared/invoicing`
`main` içine düşmemiş olmalı.

**Tarayıcı, 375×667, yalnız Simulation.** Yeni API 5123'te (`ASPNETCORE_ENVIRONMENT=Development`), SPA 4300'de
`/api` proxy'siyle. Her kesimden önce mod rozeti "demo" okunmalı.

- **Sahip:** `/admin/invoicing` kargo ve web adresi olmadan kaydolur. Müşterili, para üstü verilen bir altın
  satışında "Fatura kes": diyalog mal toplamını gösterir; pay ve KDV değişince rakamlar yeniden gelir; kesim
  `DEMO-…` numarası verir, PDF iner; ikinci kesim reddedilir. Çip `/sales` listesinde ve veresiye fişin cari
  satırında görünür. Müşterisiz fiş, takas ve hurda alışı kendi ret mesajını gösterir. Sabit fiyatlı fiş
  kalem başına %20'lik satır gösterir. Fiş iptal onayı fatura numarasını anar.
- **Stok sorumlusu:** çalıştığı kasanın fişinde aynısı; başka mağazanın fişinde 403.
- **Personel:** düz etiket, düğme yok. Sonra API'ye doğrudan: `GET /api/Sales/{id}/invoice`, `/preview`,
  `/file` ve `POST /invoice` hepsi 403 dönmeli (ekran değil, uç reddetmeli).

## Bilinen sınırlar ve muhasebeciye sorulacaklar

- Cari hareketlerde yalnız bakiye bırakan (veresiye) fişler görünür; peşin satışın faturası fiş ekranından
  ve fiş listesinden kesilir.
- Fatura iptali ve iade bu sürümde yok; iptal edilen faturalı fişin faturası PayFlex'ten ayrıca iptal edilir.
- Müşteri kartında ilçe alanı yok, faturada "-" basılır; `TaxNumber` için hane kuralı yok.
- Müşterinin üstlendiği kart komisyonu fatura toplamına girmez.
- Sabit fiyatla fiyatlanmış altın ürün standart fatura alır; şema düzenlenemez, yalnız oranlar.
- Muhasebeci: külçenin özel matrahla kesilmesi (notlarda külçe için 230 istisna kodu geçiyor), sabit işçilik
  payının KDV 23 matrahı sayılması, gümüşte altınla aynı payın kullanılması, `11111111111` kullanımı.
