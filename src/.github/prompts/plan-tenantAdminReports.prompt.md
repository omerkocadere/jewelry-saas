# Plan: TenantAdmin Rapor Sayfası (Reports Dashboard)

**TL;DR**: TenantAdmin'ler için ürün/mağaza/kategori/saflık bazlı rapor dashboard'u. Tek bir backend endpoint'ten tüm istatistikleri aggregate edip dönen, frontend'de summary card + doughnut/bar chartlarla gösteren sayfa. Mağaza filtresi ile toplam veya mağaza-bazlı görünüm. Performans: 3 SQL GroupBy + 1 Count sorgusu (AsNoTracking), tüm hesaplama sunucu tarafında — binlerce üründe bile hafif. `SummaryCard` ve `ChartCard` shared'a taşınacak.

## Steps

### 1. Shared Bileşenleri Taşı (Refactor)

- `angular/src/app/features/platform/dashboard/summary-card/summary-card.ts` → `angular/src/app/shared/ui/summary-card/summary-card.ts` (+ `.html`)
- `angular/src/app/features/platform/dashboard/chart-card/chart-card.ts` → `angular/src/app/shared/ui/chart-card/chart-card.ts` (+ `.html`)
- `ChartCard`'ı genişlet: `type` input'u ekle (`'line' | 'bar' | 'doughnut' | 'pie'`, default `'line'`). Mevcut `ChartCardConfig` interface'ine `type?` alanı ekle. Template'de `<p-chart [type]="config().type ?? 'line'">`
- `ChartCard`'a **yatay bar** desteği ekle: `horizontal?: boolean` input'u. `chartOptions` computed'ında `indexAxis: 'y'` olarak set et
- SuperAdmin `angular/src/app/features/platform/dashboard/dashboard.ts` import path'lerini `@shared/ui` olarak güncelle
- `angular/src/app/shared/ui/index.ts` barrel export'a ekle

### 2. Backend — DTO Oluştur

Yeni dosya: `backend/Application/Reports/Common/TenantReportDto.cs`

```
TenantReportDto:
  int TotalProducts
  decimal TotalPureGoldGrams          // Σ(WeightInGrams × KaratMultiplier)
  int TotalStores                     // (tüm aktif mağaza sayısı)
  int ActiveCategoryCount             // (ürünü olan kategori sayısı)
  List<PurityDistributionDto> PurityDistribution
  List<CategoryDistributionDto> CategoryDistribution
  List<StoreDistributionDto> StoreDistribution

PurityDistributionDto:
  int Purity                          // 8, 10, 14, 18, 22, 24
  string PurityLabel                  // "8 Ayar", "14 Ayar" vb.
  int ProductCount
  decimal PureGoldGrams               // Σ(WeightInGrams × KaratMultiplier) for this purity

CategoryDistributionDto:
  int CategoryId
  string CategoryName
  int ProductCount
  decimal PureGoldGrams

StoreDistributionDto:
  int StoreId
  string StoreName
  int ProductCount
  decimal PureGoldGrams
```

### 3. Backend — Query + Handler Oluştur

Yeni dosya: `backend/Application/Reports/GetTenantReport/GetTenantReportQuery.cs`

- `GetTenantReportQuery(int? StoreId = null) : IQuery<TenantReportDto>`
- Handler: `GetTenantReportQueryHandler(IApplicationDbContext dbContext)`
- **Tenant isolation**: EF Core global filter otomatik uygulanır, ekstra `TenantId` filtresi gerekmez
- **StoreId filtresi**: `WhereIf(request.StoreId.HasValue, p => p.StoreId == request.StoreId)` ile uygulanır
- **Soft delete**: `!p.IsDeleted` filtresi otomatik uygulanır
- **3 ayrı GroupBy sorgusu** (hepsi `AsNoTracking`):
  1. `GroupBy(p => p.Purity)` → Purity dağılımı (Count + Sum(WeightInGrams), gruplandırılmış)
  2. `GroupBy(p => new { p.CategoryId, p.Category!.Name })` → Kategori dağılımı
  3. `GroupBy(p => new { p.StoreId, p.Store!.Name })` → Mağaza dağılımı (sadece `StoreId == null` olduğunda döndürülür)
- **Has altın hesaplama**: `Purity` enum'ından `KaratPurity.GetMultiplier()` ile C# tarafında yapılır (SQL'de case expression yerine, gruplama sonrası hafızada çarpılır — sadece 6 grup)
- **PurityLabel**: `$"{(int)purity} Ayar"` formatında
- **Sıralama**: PurityDistribution → Purity ASC, CategoryDistribution → ProductCount DESC, StoreDistribution → ProductCount DESC

### 4. Backend — Endpoint Oluştur

Yeni dosya: `backend/Api/Endpoints/Reports.cs`

- `EndpointGroupBase` inherit, `GroupName => "reports"`
- `Map()` içinde: `group.MapGet(GetTenantReport).RequireAuthorization(SecurityExtensions.TenantAdminOrSuperAdminPolicy)`
- Handler: `static async Task<IResult> GetTenantReport([AsParameters] GetTenantReportQuery query, IMediator mediator)`
- Result match: `result.Match(Results.Ok, CustomResults.Problem)`

### 5. Frontend — Rapor Sayfası Component Oluştur

Yeni dosyalar:
- `angular/src/app/features/admin/reports/reports.ts`
- `angular/src/app/features/admin/reports/reports.html`

**Component yapısı**:
- `inject(Client)` — NSwag API client
- `inject(LookupDataService)` — mağaza listesi için (`stores()` signal'i zaten hazır)
- `selectedStoreId = signal<number | null>(null)` — mağaza filtresi
- `rxResource` ile data yükleme: `params: () => ({ storeId: this.selectedStoreId() })`, `stream: ({ params }) => this.client.getTenantReport(params.storeId).pipe(catchError(...))`
- `computed()` signal'ları ile chart data'larını PrimeNG Chart.js formatına dönüştürme

**Template yapısı** (yukarıdan aşağı):
1. `<app-page-header title="Raporlar" subtitle="Ürün istatistikleri ve dağılımları">`
2. **Mağaza Filtresi**: `<p-select>` — "Tüm Mağazalar" + mağaza listesi. Değiştiğinde `selectedStoreId` signal güncellenir → `rxResource` otomatik yeniden yüklenir
3. **Summary Cards satırı** (3 kart, grid layout):
   - Toplam Ürün (adet) — `pi-box` icon, `amber` renk
   - Toplam Has Altın (gram) — `pi-chart-bar` icon, `emerald` renk
   - Aktif Kategori Sayısı — `pi-tags` icon, `sky` renk
4. **Charts satırı** (2 kolon grid):
   - Sol: **Ayar (Purity) Dağılımı** — Doughnut chart (`PurityDistribution` verisinden)
   - Sağ: **Kategori Dağılımı** — Bar chart (`CategoryDistribution` verisinden)
5. **Mağaza Dağılımı** (tam genişlik, sadece "Tüm Mağazalar" seçiliyken görünür):
   - Yatay Bar chart (`StoreDistribution` verisinden, ProductCount DESC sıralamalı)
6. **Detay Tabloları** (PrimeNG `p-table`, `p-tabview` ile sekmeli):
   - Sekme 1: **Ayar Bazında** — Columns: Ayar, Ürün Adedi, Has Altın (gr)
   - Sekme 2: **Kategori Bazında** — Columns: Kategori, Ürün Adedi, Has Altın (gr)
   - Sekme 3: **Mağaza Bazında** — Columns: Mağaza, Ürün Adedi, Has Altın (gr) (sadece tüm mağazalarda)

**Loading / Error states**: `@if (reportResource.isLoading())` → `<p-skeleton>`, error → boş state mesajı

### 6. Frontend — Route Ekle

`angular/src/app/features/admin/admin.routes.ts` dosyasına yeni child route ekle:
```typescript
{ path: 'reports', loadComponent: () => import('@features/admin/reports/reports').then(m => m.Reports), title: 'Raporlar' }
```

### 7. Frontend — Menü Öğesi Ekle

Mevcut navigation menu'ye "Raporlar" öğesi ekle (`pi-chart-bar` icon, `/admin/reports` path). Mevcut menü yapısındaki `getMenuItems()` fonksiyonuna TenantAdmin altına ekle.

### 8. NSwag Client Regenerate

Backend çalışırken `npm run nswag` ile TypeScript client'ı yeniden oluştur → `getTenantReport()` metodu otomatik gelmeli.

---

## Verification

1. Backend: `dotnet build` — 0 error
2. Frontend: `ng build` — 0 error
3. Manuel test: `/admin/reports` sayfasına git → Summary card'lar, chart'lar ve tablolar doğru veri göstermeli
4. Mağaza filtresi: Belirli mağaza seçildiğinde tüm veriler o mağazaya filtrelenmeli, mağaza dağılımı chart'ı gizlenmeli
5. Boş veri: Hiç ürün yoksa "Henüz ürün bulunmuyor" mesajı gösterilmeli

---

## Decisions

- **Tek endpoint**: 4 ayrı endpoint yerine tek bir aggregate endpoint tercih edildi — daha az HTTP çağrısı, atomik veri, frontend basitliği
- **Sadece has altın gram**: Brüt gram gösterilmeyecek, kullanıcı tercihi doğrultusunda sadece `WeightInGrams × KaratMultiplier` hesaplanacak
- **C# tarafında çarpma**: `KaratPurity.GetMultiplier()` SQL'de değil, GroupBy sonrası hafızada uygulanacak (sadece 6 purity grubu, performans sorunu yok)
- **Shared bileşenler**: `SummaryCard` ve `ChartCard` → `shared/ui/` altına taşınacak, `ChartCard`'a `type` ve `horizontal` desteği eklenecek
- **Chart tipleri**: Purity → Doughnut, Kategori → Bar, Mağaza → Horizontal Bar
- **Mağaza chart görünürlüğü**: Sadece "Tüm Mağazalar" seçiliyken mağaza dağılımı gösterilir
