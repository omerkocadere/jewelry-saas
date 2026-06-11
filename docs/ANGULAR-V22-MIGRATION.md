# Angular v21 → v22 Migration Guide

> **Durum:** Uygulandı — Haziran 2026 (`feat/angular-v22-upgrade` branch'i)

> **Yayın:** 3 Haziran 2026 | [Angular v22 Blog Yazısı](https://goo.gle/angular-v22-blog)
> **Kaynak:** [Resmi Angular Update Guide](https://angular.dev/update-guide?v=21.0-22.0&l=3)

Bu kılavuz, resmi Angular Update Guide (Advanced seviye) ve CHANGELOG'a dayanır.
Her madde için **zorluk seviyesi**, **tarama komutu** ve **KuyumSmart'a özel not** içerir.

Fazları sırayla uygula. Atlamak veya sıra değiştirmek build hatalarına yol açabilir.

---

## Faz 0 — Ön Hazırlık

Hiçbir şeyi değiştirmeden önce taban çizgisini sabitle.

- [ ] Mevcut branch'in temiz build verdiğini doğrula: `ng build --configuration production`
- [ ] Testlerin geçtiğini doğrula: `ng test --watch=false`
- [ ] Yeni bir branch oluştur: `git checkout -b feat/angular-v22-upgrade`
- [ ] Git'te temiz state olduğunu doğrula: `git status`

---

## Faz 1 — Ortam Gereksinimleri `[Basic]`

### 1.1 — Node.js versiyonu

> **Zorluk:** Basic

Angular v22, **Node.js v22.22.3 veya v24.15.0+** gerektirir.

```bash
node --version
```

Eski sürümdeysen Node'u güncelle (nvm veya doğrudan installer ile), ardından devam et.

---

### 1.2 — TypeScript 6.0+

> **Zorluk:** Basic

TypeScript 5.9 ve altı artık desteklenmiyor. `ng update` bunu otomatik yükseltir.

```bash
# Mevcut versiyonu kontrol et
npx tsc --version

# ng update TypeScript'i otomatik yükseltecek (Faz 2'de)
```

**Tarama:** TypeScript yükseltmesi sonrası yeni tip hataları çıkabilir. Build çıktısını dikkatle oku.

---

### 1.3 — `fullTemplateTypeCheck` kaldırıldı → `strictTemplates`

> **Zorluk:** Basic

`fullTemplateTypeCheck` compiler option kaldırıldı. `strictTemplates` kullan.

**Tarama:**
```bash
grep -r "fullTemplateTypeCheck" src/angular/tsconfig*.json
```

```json
// ❌ ESKİ
"angularCompilerOptions": {
  "fullTemplateTypeCheck": true
}

// ✅ YENİ
"angularCompilerOptions": {
  "strictTemplates": true
}
```

---

## Faz 2 — `ng update` ile Otomatik Migration

```bash
# Ana komut — Angular Core + CLI
ng update @angular/core@22 @angular/cli@22

# Angular Material kullanıyorsan
ng update @angular/material@22
```

`ng update` şu migration'ları otomatik uygular:

| Migration | Ne Yapar |
|-----------|----------|
| TypeScript 6.0 | TypeScript'i yükseltir |
| `strictTemplates` | tsconfig'e `"strictTemplates": true` ekler |
| Diagnostics geçici kapatma | `nullishCoalescingNotNullable` ve `optionalChainNotNullable` devre dışı bırakır (Faz 9'da tekrar açılacak) |
| `ChangeDetectionStrategy.Eager` | `changeDetection` tanımlanmamış component'lere `Eager` ekler |
| `CanMatchFn` snapshot | `CanMatchFn` implementasyonlarına `currentSnapshot` parametresini ekler |
| HttpClient XHR | Upload progress kullanan yerlere `withXhr()` ekler |

> [!TIP]
> `ng update` sonrası `git diff` ile oluşan değişiklikleri mutlaka incele.
> Otomatik migration'lar bazen false-positive üretebilir.

---

## Faz 3 — Kaldırılan API'lar (Derleme Başarısız Olur)

Bunlar hard breaking change'dir; runtime hatası değil, build hatası verir.

---

### 3.1 — `ComponentFactoryResolver` ve `ComponentFactory` kaldırıldı

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "ComponentFactoryResolver\|ComponentFactory\|resolveComponentFactory" src/angular/src --include="*.ts"
```

```typescript
// ❌ ESKİ
constructor(private resolver: ComponentFactoryResolver) {}
const factory = this.resolver.resolveComponentFactory(MyComp);
this.container.createComponent(factory);

// ✅ YENİ — component class'ını doğrudan geç
this.container.createComponent(MyComp);
```

---

### 3.2 — `createNgModuleRef` → `createNgModule`

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "createNgModuleRef" src/angular/src --include="*.ts"
```

```typescript
// ❌ ESKİ
createNgModuleRef(MyModule, injector)

// ✅ YENİ
createNgModule(MyModule, injector)
```

---

### 3.3 — `provideRoutes()` kaldırıldı

> **Zorluk:** Medium

**Tarama:**
```bash
grep -r "provideRoutes" src/angular/src --include="*.ts"
```

```typescript
// ❌ ESKİ
providers: [provideRoutes(MY_ROUTES)]

// ✅ YENİ — seçenek 1
providers: [provideRouter(MY_ROUTES)]

// ✅ YENİ — seçenek 2 (multi-token)
providers: [{ provide: ROUTES, multi: true, useValue: MY_ROUTES }]
```

---

### 3.4 — Hammer.js entegrasyonu kaldırıldı

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "HammerModule\|HAMMER_GESTURE_CONFIG\|HammerGestureConfig" src/angular/src --include="*.ts"
```

Hammer.js import'u kullanıyorsan kendi gesture implementasyonunu yaz
(native `PointerEvents` API veya alternatif bir kütüphane).

```typescript
// ❌ ESKİ
import { HammerModule } from '@angular/platform-browser';
imports: [HammerModule]

// ✅ YENİ — örnek: host binding ile native listener
host: { '(pointerdown)': 'onPointerDown($event)' }
```

---

### 3.5 — AngularJS: `getAngularLib`/`setAngularLib` kaldırıldı

> **Zorluk:** Medium

**Tarama:**
```bash
grep -r "getAngularLib\|setAngularLib" src/angular/src --include="*.ts"
```

```typescript
// ❌ ESKİ
getAngularLib() / setAngularLib()

// ✅ YENİ
getAngularJSGlobal() / setAngularJSGlobal()
```

> [!NOTE]
> KuyumSmart AngularJS kullanmıyor — bu madde büyük ihtimalle N/A.

---

### 3.6 — `@angular-devkit/architect-cli` kaldırıldı

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "architect-cli" package.json
```

`@angular-devkit/architect-cli` artık mevcut değil. `@angular-devkit/architect` paketinden
`architect` CLI aracını kullan.

---

### 3.7 — Deneysel test builder'lar kaldırıldı

> **Zorluk:** Medium

**Tarama:**
```bash
grep -r "build-angular:jest\|build-angular:web-test-runner" src/angular/angular.json
```

```json
// ❌ Kaldırıldı
"@angular-devkit/build-angular:jest"
"@angular-devkit/build-angular:web-test-runner"
```

Bu builder'lardan birini kullanıyorsan standart test setup'ına geç.

---

## Faz 4 — Davranış Değişiklikleri (Runtime)

Build başarılı olur ama uygulama yanlış davranır — dikkatli test et.

---

### 4.1 — HTTP: FetchBackend artık varsayılan

> **Zorluk:** Advanced

v22'de `HttpClient` varsayılan olarak `FetchBackend` kullanır (eskiden `HttpXhrBackend`).

**Etki:** Upload progress (`reportProgress: true`) `FetchBackend`'de desteklenmez.

**Tarama:**
```bash
grep -r "reportProgress\|HttpXhrBackend\|withXhr\|withFetch" src/angular/src --include="*.ts"
```

```typescript
// Upload progress gerekiyorsa explicitly opt-in:
provideHttpClient(withXhr())

// withFetch() artık varsayılan olduğu için gereksiz (deprecated):
provideHttpClient()  // withFetch() kaldır
```

> `ng update` upload progress kullanan yerlere `withXhr()` otomatik ekler.
> Yine de `grep` sonucunu kontrol et.

---

### 4.2 — `reportProgress` deprecated → `reportUploadProgress` / `reportDownloadProgress`

> **Zorluk:** Medium

**Tarama:**
```bash
grep -r "reportProgress" src/angular/src --include="*.ts"
```

```typescript
// ❌ Deprecated
{ reportProgress: true }

// ✅ YENİ
{ reportUploadProgress: true }
// veya
{ reportDownloadProgress: true }
```

---

### 4.3 — Router: `paramsInheritanceStrategy` varsayılanı değişti

> **Zorluk:** Medium

Eski: `'emptyOnly'` → Yeni: `'always'`

Child route'lar artık **tüm** parent parametrelerini miras alır. Nested route'larda
parametre çakışması veya istenmeyen miras varsa eski değeri açıkça set et.

**Tarama:**
```bash
grep -r "paramsInheritanceStrategy" src/angular/src --include="*.ts"
```

```typescript
// Eski davranışı korumak için:
provideRouter(routes, withRouterConfig({
  paramsInheritanceStrategy: 'emptyOnly'
}))
```

---

### 4.4 — Router: `CanMatchFn`'de `currentSnapshot` artık zorunlu

> **Zorluk:** Medium

`ng update` otomatik düzeltir. Class-based `CanMatch` implementasyonu varsa kontrol et.

**Tarama:**
```bash
grep -r "CanMatchFn\|implements CanMatch" src/angular/src --include="*.ts"
```

```typescript
// ❌ ESKİ — opsiyonel parametreydi
export const myGuard: CanMatchFn = (route, segments) => { ... }

// ✅ YENİ — currentSnapshot zorunlu
export const myGuard: CanMatchFn = (route, segments, currentSnapshot) => { ... }
```

---

### 4.5 — Router: `TitleStrategy.getResolvedTitleForRoute` dönüş tipi

> **Zorluk:** Advanced

Dönüş tipi `any` → `string | undefined` oldu.

**Tarama:**
```bash
grep -r "TitleStrategy\|getResolvedTitleForRoute" src/angular/src --include="*.ts"
```

```typescript
// Custom TitleStrategy varsa güncelle:
override getResolvedTitleForRoute(snapshot: ActivatedRouteSnapshot): string | undefined {
  return super.getResolvedTitleForRoute(snapshot);
}
```

---

### 4.6 — Forms: `min`/`max` validatörü artık string kabul etmiyor

> **Zorluk:** Medium

**Tarama:**
```bash
grep -r "Validators\.min\|Validators\.max\|\[min\]=\|\[max\]=" src/angular/src --include="*.ts" --include="*.html"
```

```typescript
// ❌ ESKİ
Validators.min('5')
[min]="'10'"   // string binding

// ✅ YENİ — sadece number veya null
Validators.min(5)
[min]="10"
```

---

### 4.7 — `appRef.bootstrap()` ikinci argümanı artık `any` kabul etmiyor

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "appRef\.bootstrap\|ApplicationRef.*bootstrap" src/angular/src --include="*.ts"
```

`appRef.bootstrap(MyComp, element)` çağrısında `element` nullable olmamalı.
`document.getElementById()` kullanıyorsan null-check ekle.

```typescript
// ✅
const el = document.getElementById('my-root');
if (el) appRef.bootstrap(AppComponent, el);
```

---

### 4.8 — Kullanılmayan stiller host kaldırıldığında temizleniyor

> **Zorluk:** Medium

Angular, bir host element DOM'dan kaldırıldığında onun dinamik stillerini de kaldırır.
`ViewEncapsulation.None` ile Angular dışı DOM'u etkileyen stilin varsa bu değişiklikten etkilenebilirsin.

**Tarama:**
```bash
grep -r "ViewEncapsulation.None" src/angular/src --include="*.ts"
```

Bu component'leri elle test et — style'ların beklendiği gibi davrandığını doğrula.

---

### 4.9 — Leave animasyonları artık kaldırılan elementin dışına da yayılıyor

> **Zorluk:** Advanced

Leave animasyonları artık component sınırlarına scope'lanmış şekilde nested animasyonları destekliyor.
Animasyon kullanıyorsan önceki davranışa bağlı test senaryolarını kontrol et.

**Tarama:**
```bash
grep -r "trigger\|animate\|transition\|AnimationCallbackEvent" src/angular/src --include="*.ts"
```

---

### 4.10 — `AnimationCallbackEvent.animationComplete` imzası değişti

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -r "animationComplete\|AnimationCallbackEvent" src/angular/src --include="*.ts"
```

Animasyon event handler'ların ve ilgili testlerin yeni imzaya göre güncellendiğinden emin ol.

---

### 4.11 — SSR: Incremental Hydration artık varsayılan

> **Zorluk:** Advanced

SSR kullanıyorsan incremental hydration artık default olarak etkin.
Önceki non-incremental davranışa bağlıysın eski hale dönebilirsin:

**Tarama:**
```bash
grep -r "provideClientHydration\|withIncrementalHydration\|withNoIncrementalHydration" src/angular/src --include="*.ts"
```

```typescript
// Eski davranışı geri almak için:
provideClientHydration(withNoIncrementalHydration())
```

---

### 4.12 — SSR: CommonEngine API'ları deprecated

> **Zorluk:** Advanced

`CommonEngine` ve ilgili API'lar deprecated. `AngularNodeAppEngine` veya `AngularAppEngine`'e geç.

**Tarama:**
```bash
grep -r "CommonEngine\|@angular/ssr" src/ --include="*.ts"
```

---

## Faz 5 — Compiler ve Template Değişiklikleri

---

### 5.1 — `data-*` attribute'lar artık input/output bind etmiyor

> **Zorluk:** Basic

**Tarama:**
```bash
grep -rn "\[data-" src/angular/src --include="*.html"
```

```html
<!-- ❌ ESKİ — yanlışlıkla çalışıyordu -->
<my-comp [data-value]="someValue" />

<!-- ✅ YENİ — native data attribute istiyorsan -->
<my-comp [attr.data-value]="someValue" />

<!-- ✅ YENİ — component input istiyorsan -->
<my-comp [dataValue]="someValue" />
```

---

### 5.2 — Duplicate input/output binding artık derleme hatası

> **Zorluk:** Medium

Aynı property'ye birden fazla binding yapılması artık compile-time hata verir.

**Tarama:**
```bash
# Aynı attribute'ın iki kez geçtiği satırları bul
grep -rn "\[" src/angular/src --include="*.html" | grep -E "\[(\w+)\].*\[(\w+)\]"
```

```html
<!-- ❌ Artık derleme hatası -->
<my-comp [value]="a" [value]="b" />

<!-- ✅ Tek binding kullan -->
<my-comp [value]="selectedValue" />
```

---

### 5.3 — Optional chaining `undefined` döndürüyor (eskiden `null`)

> **Zorluk:** Medium

Template'de `?.` operatörü artık `null` yerine `undefined` döndürür.
`null` beklentisiyle karşılaştırma yapan template'ler etkilenebilir.

**Tarama:**
```bash
grep -rn "\?\." src/angular/src --include="*.html" | grep "=== null\|!== null\|== null"
```

Eski `null` davranışına ihtiyaç duyuyorsan `$safeNavigationMigration()` helper'ını kullan
(resmi migration schematic bunu işaretler).

---

### 5.4 — `nullishCoalescingNotNullable` ve `optionalChainNotNullable` diagnostics

> **Zorluk:** Medium

`ng update` bunları geçici olarak devre dışı bırakır (tsconfig'e `false` ekler).
Faz 9'da tekrar açıp uyarıları düzelt.

```json
// ng update'in eklediği geçici satırlar — Faz 9'da kaldır:
"angularCompilerOptions": {
  "nullishCoalescingNotNullable": false,
  "optionalChainNotNullable": false
}
```

---

### 5.5 — Template'de `in` keyword'ü artık hata veriyor

> **Zorluk:** Medium

`in` JavaScript keyword'ü olduğundan template expression'da kullanılamaz.

**Tarama:**
```bash
grep -rn " in " src/angular/src --include="*.html" | grep -v "@for\|@if\|<!--"
```

```html
<!-- ❌ Artık hata -->
{{ 'key' in myObject }}

<!-- ✅ YENİ — component'te computed property kullan -->
```
```typescript
readonly hasKey = computed(() => 'key' in this.myObject());
```

---

### 5.6 — Birden fazla selector eşleşmesi artık derleme hatası

> **Zorluk:** Advanced

Bir element birden fazla component selector'ıyla eşleşiyorsa compiler NG8023 hatası verir.

**Tarama:**
```bash
# Çakışan selector bulmak için build çıktısını incele:
ng build 2>&1 | grep "NG8023"
```

Selector çakışmalarını component decorator'larında düzelt.

---

### 5.7 — `strictTemplates` artık varsayılan `true`

> **Zorluk:** Medium

`ng update` bunu tsconfig'e ekler. Yeni tip hataları çıkabilir.

```bash
ng build 2>&1 | grep "error TS\|NG"
```

Hataları düzelt veya geçici olarak devre dışı bırak:

```json
"angularCompilerOptions": {
  "strictTemplates": false  // geçici, sonra düzelt
}
```

---

## Faz 6 — Change Detection: OnPush Varsayılan Oldu

> **Zorluk:** Medium

**Bu v22'nin en geniş etkili değişikliğidir.**

`changeDetection` property'si tanımlanmamış component'ler artık **OnPush** gibi davranır.

`ng update` bunlara `ChangeDetectionStrategy.Eager` ekler — bu eski davranışı korur,
ama KuyumSmart zaten zoneless çalışıyor, bu yüzden her birini gözden geçir:

**Tarama:**
```bash
grep -rn "ChangeDetectionStrategy.Eager" src/angular/src --include="*.ts"
```

```typescript
// ng update'in eklediği geçici hal (eski davranışı korur)
@Component({
  changeDetection: ChangeDetectionStrategy.Eager  // ← ng update ekledi
})

// ✅ Uzun vade hedef — signals kullanan component için gerçek OnPush:
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush
})
```

> [!NOTE]
> KuyumSmart zoneless mimaride çalışıyor. `Eager` eklenen her component'i
> tek tek incele ve signal tabanlı `OnPush`'a taşınabilenleri taşı.

---

## Faz 7 — Test Düzeltmeleri

---

### 7.1 — `ChangeDetectorRef.checkNoChanges()` kaldırıldı

> **Zorluk:** Advanced

**Tarama:**
```bash
grep -rn "checkNoChanges" src/angular/src --include="*.spec.ts" --include="*.ts"
```

```typescript
// ❌ ESKİ (testlerde)
fixture.debugElement.injector.get(ChangeDetectorRef).checkNoChanges();

// ✅ YENİ
fixture.detectChanges();
```

---

### 7.2 — `istanbul-lib-instrument` artık optional peer dependency

> **Zorluk:** Medium

Karma + code coverage kullanıyorsan `istanbul-lib-instrument` açıkça install edilmeli.

**Tarama:**
```bash
grep "istanbul-lib-instrument" package.json
cat src/angular/angular.json | grep -i "codeCoverage\|karma"
```

```bash
# Eksikse ekle:
npm install --save-dev istanbul-lib-instrument
```

---

## Faz 8 — Deprecation: Webpack Builder Geçişi

> **Zorluk:** Advanced

`@angular-devkit/build-angular` ve `@angular-devkit/build-webpack` deprecated oldu.
`@angular/build` (esbuild/application) builder'larına geç.

**Tarama:**
```bash
grep -n "build-angular\|build-webpack" src/angular/angular.json
```

```json
// ❌ Deprecated
"builder": "@angular-devkit/build-angular:application"

// ✅ YENİ
"builder": "@angular/build:application"
```

```bash
# Otomatik migration için:
ng update @angular/build
```

---

## Faz 9 — `ng serve` PORT Ortam Değişkeni

> **Zorluk:** Basic

`ng serve` artık `PORT` environment variable'ına en yüksek önceliği veriyor.
Bu değer `angular.json`'daki port veya `--port` flag'inin önüne geçer.

**Etki:** `PORT` env variable ayarlıysa beklenmedik port değişikliği yaşanabilir.

**Tarama:**
```bash
# Ortamda PORT tanımlı mı?
echo $PORT
# Windows PowerShell:
echo $env:PORT
```

CI/CD pipeline'ında veya dev ortamında `PORT` tanımlıysa `angular.json`'daki port ayarı artık etkisiz.

---

## Faz 10 — Temizlik ve Kalıcı İyileştirmeler

Bu adımlar zorunlu değil ama teknik borç birikimini önler.

### 10.1 — TypeScript diagnostics'i yeniden etkinleştir

`ng update`'in geçici kapattığı diagnostics'i aç ve uyarıları düzelt:

```json
// tsconfig.json'dan şu satırları kaldır:
"nullishCoalescingNotNullable": false,
"optionalChainNotNullable": false
```

### 10.2 — `withFetch()` kaldır (artık gereksiz)

```typescript
// ❌ Artık gereksiz
provideHttpClient(withFetch())

// ✅ Yeterli
provideHttpClient()
```

**Tarama:**
```bash
grep -rn "withFetch" src/angular/src --include="*.ts"
```

### 10.3 — `Eager` component'leri OnPush'a geçir

Faz 6'da `Eager` eklenen component'leri signal tabanlı `OnPush`'a taşı.

### 10.4 — `strictTemplates: false` geçici devre dışı bırakmalarını kaldır

Faz 5.7'de geçici `false` set ettiysen şimdi `true`'ya döndür ve hataları düzelt.

---

## Özet: Otomatik vs. Manuel

| Değişiklik | `ng update` | Manuel Faz |
|---|---|---|
| TypeScript 6.0 yükseltme | ✅ | — |
| `ChangeDetectionStrategy.Eager` ekleme | ✅ | Faz 6 |
| `CanMatchFn` snapshot parametresi | ✅ | Faz 4.4 |
| HttpClient `withXhr()` ekleme | ✅ | Faz 4.1 |
| `strictTemplates` tsconfig | ✅ | Faz 5.7 |
| Diagnostics geçici kapatma | ✅ | Faz 10.1 |
| `ComponentFactoryResolver` kaldırma | ❌ | Faz 3.1 |
| `createNgModuleRef` → `createNgModule` | ❌ | Faz 3.2 |
| `provideRoutes()` kaldırma | ❌ | Faz 3.3 |
| Hammer.js kaldırma | ❌ | Faz 3.4 |
| `fullTemplateTypeCheck` → `strictTemplates` | ❌ | Faz 1.3 |
| `data-*` attribute binding düzeltme | ❌ | Faz 5.1 |
| `paramsInheritanceStrategy` kontrolü | ❌ | Faz 4.3 |
| Forms `min`/`max` string → number | ❌ | Faz 4.6 |
| `checkNoChanges` test düzeltme | ❌ | Faz 7.1 |
| `reportProgress` → upload/download | ❌ | Faz 4.2 |
| `AnimationCallbackEvent` imza güncelleme | ❌ | Faz 4.10 |
| `TitleStrategy` dönüş tipi | ❌ | Faz 4.5 |
| Webpack → esbuild builder | ❌ | Faz 8 |
| `istanbul-lib-instrument` explicit install | ❌ | Faz 7.2 |

---

## KuyumSmart Hızlı Tarama Komutları

Migration öncesi codebase'i taramak için tüm grep komutlarını bir arada çalıştır:

```bash
cd src/angular

echo "=== ComponentFactoryResolver ==="
grep -rn "ComponentFactoryResolver\|resolveComponentFactory" src --include="*.ts"

echo "=== createNgModuleRef ==="
grep -rn "createNgModuleRef" src --include="*.ts"

echo "=== provideRoutes ==="
grep -rn "provideRoutes" src --include="*.ts"

echo "=== HammerModule ==="
grep -rn "HammerModule\|HAMMER_GESTURE_CONFIG" src --include="*.ts"

echo "=== data-* bindings ==="
grep -rn "\[data-" src --include="*.html"

echo "=== reportProgress ==="
grep -rn "reportProgress" src --include="*.ts"

echo "=== min/max string validator ==="
grep -rn "Validators\.min\|Validators\.max" src --include="*.ts"

echo "=== checkNoChanges ==="
grep -rn "checkNoChanges" src --include="*.ts" --include="*.spec.ts"

echo "=== CanMatch ==="
grep -rn "CanMatchFn\|implements CanMatch" src --include="*.ts"

echo "=== TitleStrategy ==="
grep -rn "TitleStrategy\|getResolvedTitleForRoute" src --include="*.ts"

echo "=== AnimationCallbackEvent ==="
grep -rn "animationComplete\|AnimationCallbackEvent" src --include="*.ts"

echo "=== ViewEncapsulation.None ==="
grep -rn "ViewEncapsulation.None" src --include="*.ts"

echo "=== withFetch ==="
grep -rn "withFetch\|withXhr" src --include="*.ts"

echo "=== SSR CommonEngine ==="
grep -rn "CommonEngine" src --include="*.ts"

echo "=== Webpack builder ==="
grep -n "build-angular\|build-webpack" angular.json

echo "=== istanbul ==="
grep "istanbul-lib-instrument" package.json

echo "=== Eager (ng update ekledi mi?) ==="
grep -rn "ChangeDetectionStrategy.Eager" src --include="*.ts"
```

---

## Sonraki Adımlar

Migration tamamlandıktan sonra:

1. Tüm sayfaları golden path senaryolarıyla elle test et
2. PrimeNG component'lerinin beklendiği gibi davrandığını doğrula
3. NSwag client'ı yeniden oluştur: `npm run nswag`
4. Production build'ini çalıştır: `ng build --configuration production`
5. PR açmadan önce `ng lint` çalıştır

---

> **Güncellendi:** Haziran 2026 | Kaynak: [angular.dev/update-guide](https://angular.dev/update-guide?v=21.0-22.0&l=3) + [Angular CHANGELOG v22.0.0](https://github.com/angular/angular/blob/main/CHANGELOG.md)
