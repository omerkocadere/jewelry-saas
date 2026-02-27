# NSwag Konfigürasyon Denetim Raporu

**Proje**: KuyumSmart  
**Analiz Tarihi**: 22 Şubat 2026  
**Metodoloji**: 3 bağımsız AI agent (Claude, Gemini, Codex) paralel analiz → çapraz doğrulama turu → hakem kararları  
**NSwag Sürümü**: 14.6.3 · **TypeScript**: 5.9 · **Angular**: 21 · **.NET**: 10

---

## Yönetici Özeti

`backend/Api/nswag.json` dosyajının `openApiToTypeScriptClient` bölümünde, ikisi **kritik** ve biri **yüksek** öncelik olmak üzere toplam **10 sorun** tespit edildi. Ayrıca dosyada hiç kullanılmayan 2 ölü kod üretici bölümü mevcut.

| Öncelik                   | Sayı | Düzeltme Gerekiyor mu? |
| ------------------------- | ---- | ---------------------- |
| 🔴 Kritik                 | 2    | Hemen                  |
| 🟠 Yüksek                 | 1    | Yakın vadede           |
| 🟡 Orta                   | 4    | Planlı sprint          |
| ⚪ Düşük (No-op temizlik) | 3    | İsteğe bağlı           |

---

## Sorun Detayları

### 🔴 SORUN 1 — `dateTimeType: "Date"` + `typeStyle: "Interface"` Kombinasyonu (KRİTİK)

**Mevcut değer:** `"dateTimeType": "Date"` + `"typeStyle": "Interface"`

**Problem:**  
`typeStyle: "Interface"` kullanıldığında NSwag, JSON parse sırasında string'leri `Date` nesnesine dönüştürecek `jsonParseReviver` fonksiyonu _üretmez_. `jsonParseReviver: undefined` olarak kalır. Dolayısıyla TypeScript derleyicisi alanları `Date` tipi sanır, ama `HttpClient` JSON'ı parse ettikten sonra runtime'da o alanlar ISO 8601 formatında **string** olarak kalır.

**Tüm 3 ajan bu bulgu üzerinde hemfikir. Çapraz doğrulama: ✅ Onaylandı.**

**Etkilenen alanlar (api-client.ts):**

```typescript
// Şu an üretilen (YANLIŞ):
export interface SubscriptionPeriodDto {
  periodStart: Date; // ← tip: Date
  periodEnd: Date; // ← tip: Date
  paidAt: Date; // ← tip: Date
}
export interface UserProfileDto {
  lastLoginAt: Date | undefined; // ← tip: Date
}
// Daha fazlası: trashedAt, rateDate, queryDate, timestamp, created... (toplam ~10 alan)
```

**Runtime'da olan:**

```json
// API'den gelen JSON:
{ "periodStart": "2026-01-01T00:00:00Z", "lastLoginAt": null }
// HTTP Client JSON.parse sonrası:
// dto.periodStart === "2026-01-01T00:00:00Z"  ← string!  tip: Date demişti
// dto.periodStart.getFullYear()  ← CRASH: "string.getFullYear is not a function"
```

**Angular template'inde sessiz bozulma:**

```html
<!-- Bu çalışıyor gibi görünür ama "2026-01-01T00:00:00Z" string'ini format pipe'ına veriyor -->
{{ dto.periodStart | date:'dd.MM.yyyy' }}
<!-- Angular DatePipe string'i kabul eder ama bu tesadüfi bir uyum.          -->
<!-- dto.periodStart.getMonth() çağrısı yapılan herhangi bir TypeScript      -->
<!-- kodunda "TypeError: dto.periodStart.getMonth is not a function" alınır. -->
```

**Düzeltme:**  
İki seçenek var. **Seçenek A** (önerilir, Interface mimarisi korunur):

```json
"dateTimeType": "String"
```

Angular'da tarih gösterimi için `DatePipe` veya `date-fns` kütüphanesi ISO string üzerinde çalışır:

```typescript
// TypeScript kodunda:
const displayDate = new Date(dto.periodStart).toLocaleDateString('tr-TR');
// Angular template'inde:
{{ dto.periodStart | date:'dd.MM.yyyy' }}
```

**Seçenek B** (Class mimarisine geçiş — büyük kırılma değişikliği):

```json
"typeStyle": "Class",
"generateConstructorInterface": true,
"convertConstructorInterfaceData": true
```

Bu, NSwag'a `fromJS()` constructor ürettirerek ISO string'leri gerçek `Date` nesnesine dönüştürür. Ancak tüm DTO kullanım yerlerinin gözden geçirilmesi gerekir.

---

### 🔴 SORUN 2 — Tek Devasa `Client` Sınıfı (KRİTİK)

**Mevcut değer:** `"operationGenerationMode": "MultipleClientsFromOperationId"`  
**Mevcut className:** `"{controller}Client"`

**Problem:**  
Bu iki ayarın kombinasyonu, Minimal API mimarisinde her zaman **tek büyük bir `Client` sınıfı** üretir. `MultipleClientsFromOperationId` modu, operation ID'sini alt çizgiyle bölerek client adını çıkarmaya çalışır (örn. `Products_GetProduct` → `ProductsClient`). Ancak .NET 10 Minimal API + OpenAPI'de operation ID'ler bu formatta üretilmez; hepsi aynı grup altına düşer.

**Sonuç:** 4304 satır, tüm endpointlerin tek bir sınıfta toplandığı dev bir `Client`.

**Tüm 3 ajan bu bulgu üzerinde hemfikir. Çapraz doğrulama: ✅ Onaylandı.**

**Mevcut üretilen (YANLIŞ):**

```typescript
@Injectable()
export class Client {
    getProductByShortCode(...) { ... }
    getProducts(...) { ... }
    createProduct(...) { ... }
    // + tüm Users, Stores, Subscriptions, Reports, Admin metodları...
    // 4304 satır, tek dosya, tek sınıf
}
```

**Sorunları:**

- Tree-shaking çalışmaz (tüm API tek bundle'da gelir)
- Bir ürün sayfasında stores metodlarına erişilebilir (yanlış sınır)
- 1 metot değişince tüm dosya regenerate edilir, diff anlamsız olur
- Angular lazy loading ile uyumsuz

**Düzeltme:**  
Backend'de her endpoint grubuna `.WithTags()` eklenmelidir (çoğunlukla zaten vardır):

```csharp
// Api/Endpoints/Products.cs — WithTags eklenmeli
group.MapGet(GetProduct, "{id}").WithTags("Products");
// veya EndpointGroupBase class seviyesinde:
public override string GroupName => "Products"; // Bu WithTags kaynağı olabilir
```

nswag.json'da:

```json
"operationGenerationMode": "MultipleClientsFromFirstTagAndPathSegments"
```

**Beklenen sonuç:**

```typescript
@Injectable({ providedIn: 'root' })
export class ProductsClient {
    getProduct(...) { ... }
    getProducts(...) { ... }
    createProduct(...) { ... }
}

@Injectable({ providedIn: 'root' })
export class UsersClient { ... }

@Injectable({ providedIn: 'root' })
export class StoresClient { ... }
// ...
```

---

### 🟠 SORUN 3 — `markOptionalProperties: false` (YÜKSEK)

**Mevcut değer:** `"markOptionalProperties": false`

**Problem:**  
Bu ayar `false` olduğunda, backend'de nullable (`string?`, `DateTime?`) olan veya opsiyonel olan alanlar TypeScript interface'lerinde **zorunlu alan gibi** görünür (soru işareti `?` olmadan). Geliştirici bu alana güvenle erişir; runtime'da `undefined` veya `null` alarak anlamsız bir exception ile karşılaşır.

**Tüm 3 ajan bu bulgu üzerinde hemfikir. Çapraz doğrulama: ✅ Onaylandı.**

**Mevcut üretilen (YANLIŞ):**

```typescript
export interface UserProfileDto {
  lastLoginAt: Date | undefined; // soru işareti yok, zorunlu gibi görünüyor
  phoneNumber: string | undefined; // aynı sorun
}

// Geliştirici şöyle kod yazar (HATALI):
const year = dto.lastLoginAt.getFullYear(); // lastLoginAt undefined ise CRASH
```

**Olması gereken:**

```typescript
export interface UserProfileDto {
  lastLoginAt?: Date | undefined; // opsiyonel olduğu belli
  phoneNumber?: string | undefined;
}

// TypeScript compiler uyarır:
const year = dto.lastLoginAt?.getFullYear(); // optional chaining zorunlu hale gelir
```

**Düzeltme:**

```json
"markOptionalProperties": true
```

---

### 🟡 SORUN 4 — `nullValue: "Undefined"` Runtime Tip Uyumsuzluğu (ORTA)

**Mevcut değer:** `"nullValue": "Undefined"`

**Problem:**  
System.Text.Json null değerleri JSON'a `null` olarak serialize eder. JavaScript `JSON.parse` bunu `null` döndürür, `undefined` döndürmez. Ancak `nullValue: "Undefined"` ayarıyla NSwag, nullable alanları TypeScript tipinde `| null` yerine `| undefined` olarak işaretler. Bu, tip sisteminde sessiz bir yalan oluşturur.

**Hakem kararı:** Gemini haklı (`"Null"` teknik olarak daha doğru). Çapraz doğrulama: ✅ Onaylandı.

**Mevcut durum:**

```typescript
// TypeScript tip (NSwag üretimi):
lastLoginAt: Date | undefined; // | null yok

// Runtime gerçeği (System.Text.Json + JSON.parse):
// API { "lastLoginAt": null } gönderdiğinde:
dto.lastLoginAt === null; // true  (gerçek değer)
dto.lastLoginAt === undefined; // false (TypeScript beklentisi)

// Geliştirici şöyle yazarsa gizli bug:
if (dto.lastLoginAt !== undefined) {
  // BU BLOK null için de çalışır! null bilinçli olarak "atlandı" sanılıyor
}
```

**Düzeltme:**

```json
"nullValue": "Null"
```

---

### 🟡 SORUN 5 — `useSingletonProvider: false` Manuel DI Yükü (ORTA)

**Mevcut değer:** `"useSingletonProvider": false`

**Problem:**  
Bu ayar `false` olduğunda üretilen client sınıfları `@Injectable()` (parametresiz) ile işaretlenir; `providedIn: 'root'` olmaz. Bu durumda her client'ı ve `API_BASE_URL` token'ını `app.config.ts`'de manuel olarak sağlamak gerekir.

**Tüm 3 ajan bu bulgu üzerinde hemfikir. Çapraz doğrulama: ✅ Onaylandı.**

**Mevcut `app.config.ts` (GEREKSIZ YÜK):**

```typescript
providers: [
  // ...
  { provide: API_BASE_URL, useValue: environment.apiUrl },
  Client, // ← her nswag regenerasyonundan sonra GÜNCELLENMESI gerekiyor
  // Sorun 2 düzeltilince ProductsClient, UsersClient, StoresClient... buraya eklenecek
];
```

**Sorunlar:**

- nswag regenerasyonundan sonra app.config.ts manuel güncellenmezse `NullInjectorError` alınır
- Lazy-loaded module'lerde client tekrar provide edilirse birden fazla instance oluşur
- Angular 21 standalone mimarisiyle uyumsuz (best practice ihlali)

**Düzeltme:**

```json
"useSingletonProvider": true
```

Üretilen kod:

```typescript
@Injectable({ providedIn: 'root' })  // ← artık app.config.ts'e eklenmesi gerekmez
export class ProductsClient { ... }
```

`app.config.ts`'den kaldırılacak:

```typescript
// KALDIRILACAK:
{ provide: API_BASE_URL, useValue: environment.apiUrl },
Client,
// API_BASE_URL token'ı ayrı bir yerde provide edilmeye devam eder,
// ama Client/ProductsClient manuel olarak eklenmez
```

---

### 🟡 SORUN 6 — `generateClientInterfaces: false` Test Edilebilirlik Sorunu (ORTA)

**Mevcut değer:** `"generateClientInterfaces": false`

**Problem:**  
Client sınıfları için interface üretilmediğinden (`IProductsClient`, `IUsersClient` vb.), Angular birim testlerinde bu servisleri mock'lamak için ekstra boilerplate yazmak gerekir.

**Tüm 3 ajan bu bulgu üzerinde hemfikir. Çapraz doğrulama: ✅ Onaylandı (özellikle Sorun 2 ile birlikte).**

**Mevcut test kodu (ZAMAN KAYBI):**

```typescript
// Her test dosyasında manuel mock interface yazmak gerekiyor:
const mockClient = jasmine.createSpyObj('Client', ['getProducts', 'createProduct', ...]);
// Tip güvenliği yok, method imzaları yanlış olabilir
```

**Düzeltme:**

```json
"generateClientInterfaces": true
```

Üretilen:

```typescript
export interface IProductsClient {
    getProduct(id: number): Observable<ProductDto>;
    getProducts(...): Observable<PaginatedListOfProductDto>;
}

// Test:
const mockClient: IProductsClient = { getProduct: () => of(mockProduct) };
// Mock için tam tip güvenliği
```

---

### 🟡 SORUN 7 — Ölü C# Generator Bölümleri (ORTA)

**Mevcut durum:** `openApiToCSharpClient` ve `openApiToCSharpController` bölümleri `"output": null` ile dosyada duruyor.

**Problem:**

1. Her iki bölüm de `"jsonLibrary": "NewtonsoftJson"` içeriyor, oysa proje **System.Text.Json** kullanıyor. Birisi şimdi `output` değerini yanlışlıkla ayarlarsa Newtonsoft tabanlı C# client kodu üretilir.
2. `openApiToCSharpController.arrayType: "System.Collections.Generic.List"` — bu Minimal API mimarisiyle çelişiyor.
3. Dosya gereksiz yere büyüyor (~150 satır dead config).

**Düzeltme:**  
Her iki bölümü dosyadan tamamen kaldırın:

```json
// KALDIRILACAK:
"openApiToCSharpClient": { ... },
"openApiToCSharpController": { ... }
```

---

### ⚪ SORUN 8 — `generateDefaultValues: true` + Interface Uyumsuzluğu (DÜŞÜK / NO-OP)

**Problem:**  
`typeStyle: "Interface"` ile bu ayar tamamen etkisizdir. Interface'lerin runtime değeri yoktur; default değer ataması ancak class style'da anlamlıdır.

**Çapraz doğrulama:** Claude + Codex hemfikir. ✅

**Düzeltme (isteğe bağlı temizlik):**

```json
"generateDefaultValues": false
```

---

### ⚪ SORUN 9 — `generateConstructorInterface: true` + Interface No-Op (DÜŞÜK / NO-OP)

**Problem:**  
`typeStyle: "Interface"` ile `generateConstructorInterface: true` ve `convertConstructorInterfaceData: false` ayarları tamamen etkisizdir. Companion interface, sadece class tabanlı üretimde bir anlam taşır.

**Hakem kararı:** Claude + Codex hemfikir — Interface style'da her ikisi de no-op. ✅

**Düzeltme (isteğe bağlı temizlik):**

```json
"generateConstructorInterface": false,
"convertConstructorInterfaceData": false
```

---

### ⚪ SORUN 10 — `promiseType: "Promise"` Angular Template Çelişkisi (DÜŞÜK / KAFAKARIŞTıRICI)

**Problem:**  
`template: "Angular"` kullanıldığında üretilen metodlar her zaman `Observable<T>` döndürür; `promiseType` ayarının etkisi yoktur (sadece Fetch/Aurelia/Axios template'leri için geçerli). Ayar yanıltıcıdır.

**Düzeltme (isteğe bağlı belgeleme):**  
Değeri koruyun ama bir yorum ekleyin (veya değiştirin — çalışmayı etkilemez):

```json
"promiseType": "Promise"  // Angular template'de etkisiz — Observables üretilir
```

---

## Kesinleşen Kararlar (Çapraz Doğrulama)

| Konu                           | Soru                           | Karar                                                                                        |
| ------------------------------ | ------------------------------ | -------------------------------------------------------------------------------------------- |
| `nullValue`                    | "Undefined" mi "Null" mu?      | **"Null"** — System.Text.Json null yollar, JSON.parse `null` döndürür                        |
| `useAbortSignal`               | `true` faydalı mı?             | **false kalmalı** — Angular template`de implement edilmemiş, no-op                           |
| `includeHttpContext`           | `true` mu `false` mu?          | **true kalabilir** — zararsız; projedeki interceptorlar HttpContext token kullanmıyor        |
| `generateAdditionalProperties` | NSwag ayarı mı?                | **HALLÜSINASYON** — böyle bir NSwag ayarı yok; `[key: string]: any` backend şemasından gelir |
| `generateConstructorInterface` | Interface style'da anlamlı mı? | **No-op** — false yapılabilir                                                                |

---

## Önerilen Final Konfigürasyon

```json
{
  "$schema": "http://json.schemastore.org/nswag",
  "runtime": "Net100",
  "documentGenerator": {
    "fromDocument": {
      "url": "http://localhost:5122/openapi/v1.json",
      "output": null,
      "newLineBehavior": "Auto"
    }
  },
  "codeGenerators": {
    "openApiToTypeScriptClient": {
      "className": "{controller}Client",
      "typeScriptVersion": 5.9,
      "template": "Angular",
      "promiseType": "Promise",
      "httpClass": "HttpClient",
      "withCredentials": false,
      "useSingletonProvider": true,
      "injectionTokenType": "InjectionToken",
      "rxJsVersion": 7.8,
      "dateTimeType": "String",
      "nullValue": "Null",
      "generateClientClasses": true,
      "generateClientInterfaces": true,
      "generateOptionalParameters": true,
      "exportTypes": true,
      "wrapDtoExceptions": true,
      "exceptionClass": "ApiException",
      "wrapResponses": false,
      "generateDtoTypes": true,
      "operationGenerationMode": "MultipleClientsFromFirstTagAndPathSegments",
      "markOptionalProperties": true,
      "generateCloneMethod": false,
      "typeStyle": "Interface",
      "enumStyle": "StringLiteral",
      "useLeafType": false,
      "generateDefaultValues": false,
      "handleReferences": false,
      "generateTypeCheckFunctions": false,
      "generateConstructorInterface": false,
      "convertConstructorInterfaceData": false,
      "importRequiredTypes": true,
      "useGetBaseUrlMethod": false,
      "baseUrlTokenName": "API_BASE_URL",
      "queryNullValue": "",
      "useAbortSignal": false,
      "inlineNamedDictionaries": false,
      "inlineNamedAny": false,
      "includeHttpContext": true,
      "output": "../../angular/src/app/core/api/api-client.ts",
      "newLineBehavior": "Auto"
    }
  }
}
```

> **Not:** `openApiToCSharpClient` ve `openApiToCSharpController` bölümleri tamamen kaldırıldı.

---

## Değişiklik Özeti

| Ayar                           | Eski                               | Yeni                                           | Öncelik   | Neden                                                                 |
| ------------------------------ | ---------------------------------- | ---------------------------------------------- | --------- | --------------------------------------------------------------------- |
| `dateTimeType`                 | `"Date"`                           | `"String"`                                     | 🔴 Kritik | Interface style'da Date dönüşümü yapılmıyor; runtime string geliyor   |
| `operationGenerationMode`      | `"MultipleClientsFromOperationId"` | `"MultipleClientsFromFirstTagAndPathSegments"` | 🔴 Kritik | Minimal API'de tek büyük Client üretiyor; ayrılmış client'lar gerekli |
| `markOptionalProperties`       | `false`                            | `true`                                         | 🟠 Yüksek | Nullable alanlar `?` olmadan zorunlu gibi görünüyor                   |
| `nullValue`                    | `"Undefined"`                      | `"Null"`                                       | 🟡 Orta   | System.Text.Json null yollar; tip uyumsuzluğu var                     |
| `useSingletonProvider`         | `false`                            | `true`                                         | 🟡 Orta   | Standalone Angular'da manuel providers gereksinimi ortadan kalkar     |
| `generateClientInterfaces`     | `false`                            | `true`                                         | 🟡 Orta   | Client'ların mock'lanması için interface gerekli                      |
| `openApiToCSharpClient`        | (var)                              | (kaldırıldı)                                   | 🟡 Orta   | Kullanılmayan ölü config; yanlış `jsonLibrary:Newtonsoft` tuzağı      |
| `openApiToCSharpController`    | (var)                              | (kaldırıldı)                                   | 🟡 Orta   | Kullanılmayan ölü config                                              |
| `generateDefaultValues`        | `true`                             | `false`                                        | ⚪ Düşük  | Interface style'da tamamen etkisiz                                    |
| `generateConstructorInterface` | `true`                             | `false`                                        | ⚪ Düşük  | Interface style'da tamamen etkisiz (no-op)                            |

---

## Değişiklik Sırası ve Dikkat Noktaları

Değişiklikler belirli bir sıraya göre uygulanmalıdır:

### Adım 1 — Backend tag'lerini kontrol et (Sorun 2 için ön koşul)

`backend/Api/Endpoints/` altındaki her endpoint grubunun `.WithTags()` veya `GroupName` ile doğru tag'e sahip olduğunu doğrula:

```csharp
// Örnek: Api/Endpoints/Products.cs
public override string GroupName => "Products";
// Bu genellikle OpenAPI tag'i olarak kullanılır
```

### Adım 2 — nswag.json'ı güncelle

Yukarıdaki "Önerilen Final Konfigürasyon"u uygula.

### Adım 3 — Backend çalışırken nswag çalıştır

```powershell
# Terminal 1 (çalışmaya devam eder):
cd backend/Api
dotnet run

# Terminal 2 (yeni terminal!):
cd angular
npm run nswag
```

### Adım 4 — app.config.ts güncelle

`useSingletonProvider: true` sonrası ve çoklu client'lar üretildiğinde:

```typescript
// KALDIRILACAK:
Client,  // artık 'root'ta kendisi sağlıyor

// API_BASE_URL hâlâ gerekli (her client bunu kullanır):
{ provide: API_BASE_URL, useValue: environment.apiUrl },
```

### Adım 5 — Tüm import'ları güncelle

`Client` → `ProductsClient`, `UsersClient` vb. olacak. Tüm component'lerde:

```typescript
// Önce:
constructor(private client: Client) {}
// Sonra:
constructor(private productsClient: ProductsClient) {}
```

> `grep -r "Client" angular/src --include="*.ts" | grep -v api-client.ts` komutuyla tüm kullanım yerlerini bul.

### Adım 6 — `Date` → `string` olan tip değişikliklerini güncelle

`dateTimeType: "String"` sonrası tüm `Date` olan DTO alanları `string` olacak:

```typescript
// Önce:
const year = dto.periodStart.getFullYear(); // CRASH oluyordu
// Sonra (doğru):
const year = new Date(dto.periodStart).getFullYear(); // veya:
const year = parseInt(dto.periodStart.substring(0, 4));
// Angular template'de date pipe değişmiyor:
{{ dto.periodStart | date:'dd.MM.yyyy' }}  // zaten string kabul eder
```

### Adım 7 — Derlemeyi doğrula

```powershell
# Backend:
cd backend/Api
dotnet build

# Frontend:
cd angular
npm run build
```

---

## Korunan / Değiştirilmeyen Ayarlar ve Gerekçeleri

| Ayar                 | Değer                           | Korunma Gerekçesi                                                   |
| -------------------- | ------------------------------- | ------------------------------------------------------------------- |
| `typeStyle`          | `"Interface"`                   | Hafif, immutable-friendly, Angular patterns uyumlu                  |
| `enumStyle`          | `"StringLiteral"`               | Backend `JsonStringEnumConverter` kullanıyor; uyumlu                |
| `withCredentials`    | `false`                         | Bearer token header'da gönderiliyor, cookie değil                   |
| `wrapDtoExceptions`  | `true` + `wrapResponses: false` | Doğru asimetri: exception'lar wrap'li, response'lar değil           |
| `includeHttpContext` | `true`                          | Zararsız; gelecekte interceptor token ihtiyacı olabilir             |
| `queryNullValue`     | `""`                            | Mevcut metodlarda null query param'lar zaten throw ile engelleniyor |
| `handleReferences`   | `false`                         | Backend `ReferenceHandler.IgnoreCycles` kullanıyor                  |
| `useAbortSignal`     | `false`                         | Angular template'de implement edilmemiş; no-op olurdu               |
| `typeScriptVersion`  | `5.9`                           | Proje ~5.9.3 kullanıyor; uyumlu                                     |

---

_Bu rapor Claude, Gemini ve Codex AI ajanları tarafından üretilen analizlerin çapraz doğrulama sürecinden geçirilmesiyle oluşturulmuştur._
