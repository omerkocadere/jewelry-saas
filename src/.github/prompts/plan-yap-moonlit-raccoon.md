# Plan: Satış akışı + Liste/Filtre + Kiosk düzeltmeleri

## Context

4 görev var, hepsi product yönetim akışıyla ilgili:

1. **Satış akışı zenginleştirme** — Şu an `MarkAsSold` sadece `Product.State = Sold` yapıyor. Satış tutarı, satış zamanı, satan kullanıcı bilgisi kaydedilmiyor. Kullanıcı sat butonuna basınca tutar girilebilen bir modal açılsın (mevcut fiyat ön-doldur). Liste ekranında bu bilgiler kolon olarak görünsün ve filtrelenebilsin (kullanıcıyı `tenant-autocomplete` benzeri bir autocomplete ile seçtiren).
2. **Super admin product list'te tenant kolonu boş** — Backend response'unda `tenantName` hiç gelmiyor. `ProductBaseDto`'da alan yok, Mapster projection eksik.
3. **Kiosk → detail → edit modalda klavye yazmıyor** — `BarcodeScannerService` `{ intercept: true }` ile keydown'u capture-phase'de yakalayıp `preventDefault` ediyor, edit modal açıldığında da hâlâ aktif olduğu için form input'larına karakter geçmiyor.
4. **Kiosk mobil header butonları sayfayı yenileyene kadar tıklanmıyor** — Önceki sayfadan (büyük ihtimal product-detail drawer veya başka bir overlay) kalan orphaned bir mask/backdrop header'ı kapatıyor olabilir. Sadece mobilde olması viewport boyutuyla ilgili. İncelenmesi gereken senaryo.

---

## Görev 1 — Satış akışı

### Backend

**Domain — `backend/Domain/Products/Product.cs`**
Yeni alanlar ekle:
- `decimal? SoldPrice` — `HasPrecision(18, 2)`
- `string? SoldCurrencyCode` — TRY/USD/EUR vb. (Product.CurrencyCode ile aynı tip)
- `DateTime? SoldAt`
- `int? SoldByUserId` — `ApplicationUser.Id` (FK)
- `string? SoldByUserFullName` — denormalize snapshot (kullanıcı sonradan silinse/değişse bile satış kaydı bozulmasın diye)

**EF Configuration — `backend/Infrastructure/Data/Configurations/ProductConfiguration.cs`**
- `SoldPrice.HasPrecision(18, 2)`
- `SoldByUserFullName.HasMaxLength(200)`
- `SoldByUserId` için FK + `OnDelete(DeleteBehavior.SetNull)`
- Filtre/sort için index: `HasIndex(p => new { p.TenantId, p.SoldAt })` ve `HasIndex(p => new { p.TenantId, p.SoldByUserId })`

**Migration**
```
dotnet ef migrations add ProductSaleMetadata --project backend/Infrastructure --startup-project backend/Api --output-dir Data/Migrations
```

**Command — `backend/Application/Products/MarkAsSold/MarkAsSoldCommand.cs`** (mevcut dosya değiştirilecek)
- Record imzası: `MarkAsSoldCommand(int Id, decimal SalePrice, string CurrencyCode) : ICommand, ITenantScoped, ICacheInvalidating`
- Validator (yeni dosya `MarkAsSoldCommandValidator.cs`): `SalePrice > 0`, `CurrencyCode` notEmpty + max 3-5
- Handler: idempotency check kalsın; aktif değilse hata. Aktifse:
  - `product.SoldPrice = command.SalePrice`
  - `product.SoldCurrencyCode = command.CurrencyCode`
  - `product.SoldAt = DateTime.UtcNow`
  - `product.SoldByUserId = currentUser.UserId`
  - `product.SoldByUserFullName = $"{user.FirstName} {user.LastName}"` — `IApplicationDbContext.Users` üzerinden tek sorgu (cache'lenebilir; `currentUser`'da claim olarak yoksa DB'den çek)
  - `product.State = ProductState.Sold`

**MarkAsAvailable — `backend/Application/Products/MarkAsAvailable/`**
- Tekrar Active'e alınınca satış metadata'sını sıfırla (`SoldPrice = null`, `SoldAt = null`, `SoldByUserId = null`, `SoldByUserFullName = null`, `SoldCurrencyCode = null`).

**Endpoint — `backend/Api/Endpoints/Products.cs`**
- Mevcut `PATCH /products/{id}/sold` body alacak: `{ salePrice: number, currencyCode: string }`. NSwag client buna göre yenilenecek.

**ProductBaseDto / ProductSummaryDto — `backend/Application/Products/Common/ProductBaseDto.cs`**
- Yeni alanlar: `SoldPrice`, `SoldCurrencyCode`, `SoldAt`, `SoldByUserId`, `SoldByUserFullName`.

**ProductDetailDto** — aynı alanları detail DTO'da da expose et (kiosk/detail ekranı için).

**Liste filtre + sort — `backend/Application/Products/GetProducts/GetProductsQuery.cs`**
- Yeni filter alanları: `SoldByUserId? : int?`, `SoldAfter? : DateTime?`, `SoldBefore? : DateTime?` (UI ihtiyacına göre).
- `WhereIf(request.SoldByUserId, p => p.SoldByUserId == request.SoldByUserId!.Value)`
- `WhereIf(request.SoldAfter, p => p.SoldAt >= request.SoldAfter!.Value)` ve before benzer.
- `OrderBy` zaten request.OrderBy üzerinden geliyor; client `"soldAt desc"`, `"soldByUserFullName asc"` gönderebilecek (sıra tutması için Mapster property eşleşmesi yeterli).

### Yeni: kullanıcı arama endpoint'i (autocomplete için)

`tenant-autocomplete` deseninin ayna eşi. Süper admin değil tenant kullanıcısı için: aynı tenant içindeki kullanıcılar.

**Yeni — `backend/Application/Users/Search/SearchUsersQuery.cs`**
- `record SearchUsersQuery(string? Term) : IQuery<List<UserSearchDto>>, ITenantScoped`
- `UserSearchDto(int Id, string FullName)` (FirstName + " " + LastName)
- Handler `dbContext.Users` üzerinde `WhereIf(term, u => (u.FirstName + " " + u.LastName).Contains(term!) || u.Email.Contains(term!))`. Tenant filtresi global filter ile uygulanıyor (ApplicationUser tenant entity ise; eğer değilse el ile `Where(u => u.TenantId == currentUser.TenantId!.Value)`).
- İlk 20 sonuç, sıralama `FullName asc`.

**Endpoint — `backend/Api/Endpoints/Users.cs`**
- `GET /api/users/search?term=...` → `RequireAuthorization()` (default tenant kullanıcısı yeterli, filtre kullanım için).

### Localization (6 dosya)

`AppTranslations.tr/en/de.json` ve `i18n tr-TR/en-US/de-DE.json`:
- `productDetail.markAsSoldDialog.title`, `.priceLabel`, `.currencyLabel`, `.confirm`, `.cancel`
- `products.list.soldAt`, `.soldBy`, `.soldPrice`, `.filters.soldBy`, `.filters.soldDateRange`
- Yeni hata kodları (`Product.MarkAsSold.InvalidPrice` vb.) için key'ler.

### Frontend

**NSwag regen** — backend bittikten sonra `dotnet run` + `npm run nswag`.

**Yeni component — `angular/src/app/features/products/mark-as-sold-dialog/mark-as-sold-dialog.{ts,html}`**
- `p-dialog` modal, `productId`, `defaultPrice`, `defaultCurrency` input'ları, `saved` output.
- Reactive form: `salePrice` (Number, default `defaultPrice`, `Validators.required + min(0)`), `currencyCode` (default product currency).
- Submit'te `productsClient.markAsSold(id, { salePrice, currencyCode })`.

**`product-detail.ts:288 confirmMarkAsSold()` değişikliği**
- ConfirmDialog yerine yeni `mark-as-sold-dialog`'u aç.
- Default fiyat = `p.price`, default currency = `p.currencyCode`.

**Yeni component — `angular/src/app/shared/components/user-autocomplete/user-autocomplete.{ts,html}`**
- `tenant-autocomplete.ts` birebir kopyalanıp `UsersClient.searchUsers` çağıran versiyonu. ControlValueAccessor.

**Product-list filtre formuna `soldByUserId` alanı ekle** + `app-user-autocomplete` kullan.

**Product-list tablosuna kolonlar:**
- `Sold At` (`p.soldAt | date`), `Sold By` (`p.soldByUserFullName`), `Sold Price` (`p.soldPrice | appCurrency:p.soldCurrencyCode`).
- `pSortableColumn="soldAt"` vb.
- Sadece `state === 'Sold'` olan satırlarda dolu görünsün — boşsa `'-'`.

**Product-detail görünümü** — `state === 'Sold'` ise SOLD overlay altında küçük bir blokta `soldAt`, `soldByUserFullName`, `soldPrice` göster (admin ise).

---

## Görev 2 — Super admin tenant kolonu boş

### Root cause
- `ProductBaseDto` (`backend/Application/Products/Common/ProductBaseDto.cs`) içinde `TenantName` alanı yok.
- `ProductMappingConfig.cs` `Tenant.Name`'i projection'a eklemiyor.
- Frontend `product-list.html` `{{ product.tenantName }}` bekliyor → hep boş → tablo `'-'` gösteriyor.

### Fix
- `ProductBaseDto.cs` → `public string? TenantName { get; set; }` ekle.
- `Application/Products/Common/ProductMappingConfig.cs` → `.Map(d => d.TenantName, s => s.Tenant!.Name)` ekle. (Süper admin'de tenant filter atlanıyor; tenant load edilmediyse `.Include(p => p.Tenant)` veya direkt projection EF Core üzerinden navigation property okuyacaktır — `ProjectToType` zaten join üretir.)
- Sıralama için `OrderBy("tenantName asc")` desteklemesi: System.Linq.Dynamic.Core property string'i otomatik resolve ediyor, ek iş yok.
- Liste cache tag'ı `products` (varsa) için fark yok.

Tek migration veya yeni komut yok; sadece DTO + mapping.

---

## Görev 3 — Kiosk → detail → edit modalda klavye yazmıyor

### Root cause
`BarcodeScannerService` `kiosk.ts:55`'te `{ intercept: true }` ile başlatılıyor. `intercept: true`, scanner'ın `keydown`'u document üzerinden capture phase'de yakalayıp `preventDefault` ettiği anlamına geliyor (HID barcode scan'i sayfa içine "yazılmasın" diye). Edit modal açıldığında scanner hâlâ aktif → form input'larına karakter ulaşmıyor.

### Fix opsiyonu (önerilen): edit modal açıkken intercept'i devre dışı bırak

`BarcodeScannerService`'in mevcut API'sini incele (Phase 4'te dosya `angular/src/app/core/services/barcode-scanner.service.ts` okunacak). İki yaklaşım:

**A.** Servise `pause()`/`resume()` veya `setIntercept(boolean)` ekle. ProductDetail içinde `createOrEditDialogVisible` signal'ı `effect` ile dinleyip `true` iken pause, `false` iken resume.

**B.** Daha basit: `BarcodeScannerService.scans$({ intercept: true })` çağrısı subscribe olunca event listener attach ediyorsa, `effect`'le edit modal açıkken kiosk `barcodeScannerService.suspend()` (yoksa eklenecek) çağırır.

**Tercih:** A (explicit `setEnabled(boolean)` veya `pause/resume`). Servisteki state'i bir `signal<boolean>` ile yönet, intercept handler içinde `if (!this.enabled()) return;` ile early-return.

ProductDetail tarafında: `effect(() => { if (this.createOrEditDialogVisible()) barcodeScanner.pause(); else barcodeScanner.resume(); })`.

Gerçek API'yi gördükten sonra final imza belirlenecek.

---

## Görev 4 — Kiosk mobil header butonları çalışmıyor (refresh sonra çalışıyor)

### Root cause hipotezleri (Phase 4'te DOM inspect ile doğrulanacak)

**En olası:** Kiosk'a başka bir sayfadan navigate edildiğinde önceki sayfadaki PrimeNG overlay (drawer/dialog mask) tam olarak yok edilmiyor; mobile viewport'ta orphaned mask `position: fixed inset: 0` ile header'ı kapatıyor. Refresh edince DOM temizleniyor → buton tıklanabilir hale geliyor. `product-detail.ts:262 goHome()` üzerindeki yorum bu sorunun mevcut olduğunu zaten not etmiş.

**Diğer ihtimaller:**
- `body` üzerinde kalan `overflow: hidden` / `pointer-events` style'ı (drawer `[blockScroll]="true"`'dan).
- Önceki AppShell'in mobile menü mask'i.

### Fix yönü
1. Konuya nereden navigate edildiğinde reproduce edildiğini tespit (genellikle product-detail drawer'dan back ile ana ekran → kiosk girişi). DOM'da `body > div.p-drawer-mask` veya benzeri orphan element ara.
2. Çözüm:
   - Önce orphan kaynağını bul (büyük ihtimal product-detail.ts:262 yorumundaki senaryo başka kod yolundan tetikleniyor — `onDrawerHide` `visible.set(false)` çağırıyor ama navigate eşzamanlı olursa aynı bug).
   - `onDestroy`'da/`navigateOnClose`'da `document.querySelectorAll('.p-drawer-mask, .p-overlay-mask').forEach(el => el.remove())` defansif temizlik (son çare).
   - Tercih: kiosk component'ı `OnInit`'inde `body` style'ı sıfırla (`document.body.style.overflow = ''; document.body.classList.remove('p-overflow-hidden')`) ve orphan PrimeNG mask elementlerini temizle.

Bu görev keşif gerektiriyor; reproduce adımları doğrulanmadan kod yazılmamalı. Phase 4'te servis/komponent okuyup tetikleyiciyi bulacağız.

---

## Critical Files

**Backend**
- `backend/Domain/Products/Product.cs`
- `backend/Domain/Products/ProductErrors.cs`
- `backend/Infrastructure/Data/Configurations/ProductConfiguration.cs`
- `backend/Application/Products/MarkAsSold/MarkAsSoldCommand.cs` (+ yeni `MarkAsSoldCommandValidator.cs`)
- `backend/Application/Products/MarkAsAvailable/*` (reset metadata)
- `backend/Application/Products/Common/ProductBaseDto.cs`
- `backend/Application/Products/Common/ProductMappingConfig.cs`
- `backend/Application/Products/GetProducts/GetProductsQuery.cs`
- `backend/Application/Users/Search/SearchUsersQuery.cs` (yeni)
- `backend/Application/Users/Common/UserSearchDto.cs` (yeni)
- `backend/Api/Endpoints/Users.cs`
- `backend/Api/Endpoints/Products.cs`

**Frontend**
- `angular/src/app/core/api/api-client.ts` (NSwag regen)
- `angular/src/app/features/products/product-detail/product-detail.{ts,html}`
- `angular/src/app/features/products/product-list/product-list.{ts,html}`
- `angular/src/app/features/products/mark-as-sold-dialog/*` (yeni)
- `angular/src/app/shared/components/user-autocomplete/*` (yeni; `tenant-autocomplete` deseninden)
- `angular/src/app/core/services/barcode-scanner.service.ts` (pause/resume API)
- `angular/src/app/features/products/kiosk/kiosk.ts` (orphan overlay temizleme)

**Localization (6 dosya)**
- `backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
- `angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

---

## Reuse Notes

- `tenant-autocomplete.ts` → `user-autocomplete` için birebir kalıp.
- `QueryableExtensions.WhereIf` → tüm yeni filtreler için zorunlu kullanım.
- `ConfirmDialogHelper` artık satış için kullanılmayacak (custom modal); ama `markAsAvailable` için kalmaya devam edebilir.
- `Result.Match(Results.Ok, CustomResults.Problem)` deseni endpoint'lerde aynı.

---

## Verification

**Backend**
- `dotnet build` (backend/Api).
- Migration uygula: `dotnet ef database update --project backend/Infrastructure --startup-project backend/Api`.
- Postman/Scalar ile:
  - `PATCH /api/products/{id}/sold` body `{ "salePrice": 12345.67, "currencyCode": "TRY" }` → 204.
  - `GET /api/products` → response'ta `tenantName`, `soldAt`, `soldBy*`, `soldPrice` alanları dolu.
  - `GET /api/users/search?term=ali` → kullanıcı listesi.
  - SuperAdmin login → product list'te tenantName her satırda dolu.

**Frontend (manuel)**
- Sat butonu → modal açılır, fiyat ön-dolu, kullanıcı düzeltir, onaylar, listede yeni Sold At/Sold By kolonu dolu.
- Liste filtre paneli → "Satan kullanıcı" autocomplete → kullanıcı seç → tablo o kullanıcının sattıklarına filtrelenir.
- SuperAdmin görünümünde tenant kolonu dolu.
- Kiosk → barcode scan → detail drawer → edit ikonu → modal açılınca form input'larına klavyeyle yazılabiliyor.
- Mobile (Chrome DevTools device toolbar, iPhone 12) → kiosk'a navigate → header butonları ilk tıkta tepki veriyor (kamera, theme, exit).

**Tests**
- `MarkAsSoldCommandHandler` için unit test: aktif değil → hata; satış metadata atanıyor; idempotent (zaten Sold ise tekrar çağrılırsa metadata değişmez).
- `MarkAsAvailable` için reset davranışı testi.
- `GetProductsQuery` için tenantName projection testi (SuperAdmin senaryosu).
