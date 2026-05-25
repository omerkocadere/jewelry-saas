# NSwag TypeScript Client Generation — Reference Guide

**Proje**: KuyumSmart
**NSwag Sürümü**: 14.6.3 · **TypeScript**: 5.9 · **Angular**: 21 · **.NET**: 10

---

## Genel Bakış

NSwag, backend'in OpenAPI spec'inden Angular için TypeScript HTTP client sınıfları üretir. Tüm konfigürasyon `src/backend/Api/nswag.json` dosyasındadır. Üretilen dosya `src/angular/src/app/core/api/api-client.ts`'dir ve **asla manuel düzenlenmemelidir**.

### Akış

```
Backend OpenAPI Spec ──► NSwag ──► api-client.ts
(localhost:5122/openapi/v1.json)    (nswag.json)    (src/angular/src/app/core/api/)
```

---

## Üretilen Client Mimarisi

NSwag, her backend endpoint grubunu (tag) ayrı bir Angular service olarak üretir. Şu anda **13 client** mevcuttur:

| Client Sınıfı                  | Interface                       | Tag Kaynağı               |
| ------------------------------ | ------------------------------- | ------------------------- |
| `ExchangeRatesClient`          | `IExchangeRatesClient`          | `ExchangeRates`           |
| `ProductsClient`               | `IProductsClient`               | `Products`                |
| `ReportsClient`                | `IReportsClient`                | `Reports`                 |
| `SettingsClient`               | `ISettingsClient`               | `Settings`                |
| `StoresClient`                 | `IStoresClient`                 | `Stores`                  |
| `SubscriptionsClient`          | `ISubscriptionsClient`          | `Subscriptions`           |
| `TenantCategorySettingsClient` | `ITenantCategorySettingsClient` | `TenantCategorySettings`  |
| `UsersClient`                  | `IUsersClient`                  | `Users`                   |
| `CacheManagementClient`        | `ICacheManagementClient`        | `CacheManagement` (Admin) |
| `DashboardClient`              | `IDashboardClient`              | `Dashboard` (Admin)       |
| `ImpersonationClient`          | `IImpersonationClient`          | `Impersonation` (Admin)   |
| `ShortCodesClient`             | `IShortCodesClient`             | `ShortCodes` (Admin)      |
| `TenantsClient`                | `ITenantsClient`                | `Tenants` (Admin)         |

> **Not:** `UsersClient` içinde ASP.NET Core Identity endpoint'leri de bulunur (`/api/Users/identity/login`, `/api/Users/identity/refresh` vb.). Bunlar `MapIdentityApi<ApplicationUser>()` ile `/identity` sub-group altında eklenir. Custom endpoint'ler (register, getProfile vb.) ile birlikte aynı client içinde yer alır.

Her client `@Injectable({ providedIn: 'root' })` olarak üretilir. `app.config.ts`'de tek tek listelemek gerekmez — sadece `API_BASE_URL` token'ı sağlanır.

---

## Tag Sistemi — Client Ayrışımı Nasıl Çalışır

Backend'de her endpoint grubu `EndpointGroupBase`'den türer. `WebApplicationExtensions.MapGroup()` metodu, her grubun `GroupName` property'sini (yoksa sınıf adını) alır ve otomatik olarak `.WithTags()` ekler:

```csharp
// src/backend/Api/Extensions/WebApplicationExtensions.cs
public static RouteGroupBuilder MapGroup(this WebApplication app, EndpointGroupBase group)
{
    var groupName = group.GroupName ?? group.GetType().Name;
    return app.MapGroup($"/api/{groupName}").WithTags(groupName).ProducesProblem(StatusCodes.Status400BadRequest);
}
```

NSwag'ın `operationGenerationMode: "MultipleClientsFromFirstTagAndOperationId"` ayarı bu tag'i kullanarak her tag için ayrı bir client sınıfı üretir.

**Yeni endpoint grubu eklerken:** `EndpointGroupBase`'den türetmek yeterlidir — tag otomatik uygulanır. NSwag regenerasyonunda yeni client otomatik oluşur.

---

## Konfigürasyon Referansı

### `nswag.json` — Tam Dosya

```json
{
  "$schema": "https://json.schemastore.org/nswag",
  "runtime": "Net100",
  "defaultVariables": null,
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
      "moduleName": "",
      "namespace": "",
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
      "clientBaseClass": null,
      "wrapResponses": false,
      "wrapResponseMethods": [],
      "generateResponseClasses": false,
      "protectedMethods": [],
      "configurationClass": null,
      "useTransformOptionsMethod": false,
      "useTransformResultMethod": false,
      "generateDtoTypes": true,
      "operationGenerationMode": "MultipleClientsFromFirstTagAndOperationId",
      "includedOperationIds": [],
      "excludedOperationIds": [],
      "markOptionalProperties": true,
      "generateCloneMethod": false,
      "typeStyle": "Interface",
      "enumStyle": "StringLiteral",
      "useLeafType": false,
      "classTypes": [],
      "extendedClasses": [],
      "extensionCode": null,
      "generateDefaultValues": false,
      "excludedTypeNames": [],
      "excludedParameterNames": [],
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
      "templateDirectory": null,
      "serviceHost": null,
      "serviceSchemes": null,
      "output": "../../angular/src/app/core/api/api-client.ts",
      "newLineBehavior": "Auto"
    }
  }
}
```

### Ayar Bazlı Açıklamalar

#### Tip Üretimi

| Ayar                              | Değer             | Açıklama                                                                                                                                                                                                                                                                                                                                                                                                      |
| --------------------------------- | ----------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `typeStyle`                       | `"Interface"`     | DTO'lar TypeScript `interface` olarak üretilir. Class'a göre daha hafif (runtime overhead yok), tree-shaking uyumlu, immutability dostu.                                                                                                                                                                                                                                                                      |
| `dateTimeType`                    | `"String"`        | C# `DateTime`/`DateTimeOffset` alanları TypeScript `string` olarak üretilir. Interface style'da `jsonParseReviver` alanı `undefined` kalır — tarih dönüşüm mantığı eklenmez. HTTP response'taki ISO 8601 string'ler zaten string olarak kalır, tip sistemiyle runtime uyumu sağlanmış olur. Angular `DatePipe` ISO string'lerle doğrudan çalışır.                                                             |
| `nullValue`                       | `"Null"`          | C# nullable alanlar TypeScript'te `\| null` olarak üretilir. `System.Text.Json` null'ı JSON'a `null` olarak serialize eder, `JSON.parse` bunu `null` döndürür — `\| undefined` ile uyumsuzluk olurdu.                                                                                                                                                                                                         |
| `markOptionalProperties`          | `true`            | Backend'de nullable/opsiyonel alanlar TypeScript'te `?:` ile işaretlenir. TypeScript compiler, erişimde optional chaining (`?.`) kullanılmasını zorunlu kılar. **Not:** Bu ayarın doğru çalışması için backend'de `OpenApiExtensions.MarkRequiredProperties` schema transformer'ı non-nullable C# property'lerini OpenAPI `required` olarak işaretler. Bu transformer olmadan tüm alanlar opsiyonel üretilir. |
| `enumStyle`                       | `"StringLiteral"` | Enum'lar string literal union olarak üretilir (`"Monthly" \| "Yearly"`). Backend `JsonStringEnumConverter` ile uyumlu.                                                                                                                                                                                                                                                                                        |
| `generateDefaultValues`           | `false`           | Interface style'da etkisiz — interface'lerin runtime değeri yoktur.                                                                                                                                                                                                                                                                                                                                           |
| `generateConstructorInterface`    | `false`           | Interface style'da etkisiz — constructor interface sadece class style için geçerlidir.                                                                                                                                                                                                                                                                                                                        |
| `convertConstructorInterfaceData` | `false`           | Yukarıdakiyle birlikte etkisiz.                                                                                                                                                                                                                                                                                                                                                                               |

#### Client Üretimi

| Ayar                         | Değer                                         | Açıklama                                                                                                                                                                                                                                                                                                                                                    |
| ---------------------------- | --------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `operationGenerationMode`    | `"MultipleClientsFromFirstTagAndOperationId"` | Her OpenAPI tag'i (endpoint grubu) için ayrı bir client sınıfı üretir. Operation ID'ler `IEndpointRouteBuilderExtensions`'daki custom `MapGet/Post/Put/Patch/Delete` metodları tarafından `.WithName(handler.Method.Name)` ile her endpoint'e ayrı ayrı verilir. Tag'ler ise `WebApplicationExtensions.MapGroup`'taki `.WithTags(groupName)` ile uygulanır. |
| `className`                  | `"{controller}Client"`                        | Client sınıf adı tag'den türetilir: `Products` tag → `ProductsClient`.                                                                                                                                                                                                                                                                                      |
| `generateClientClasses`      | `true`                                        | Concrete client sınıflarını üretir.                                                                                                                                                                                                                                                                                                                         |
| `generateClientInterfaces`   | `true`                                        | Her client için eşleşen interface üretir (`IProductsClient`). Birim testlerde mock'lama için tam tip güvenliği sağlar.                                                                                                                                                                                                                                      |
| `useSingletonProvider`       | `true`                                        | `@Injectable({ providedIn: 'root' })` üretir. `app.config.ts`'de her client'ı tek tek listelemek gerekmez.                                                                                                                                                                                                                                                  |
| `generateOptionalParameters` | `true`                                        | Opsiyonel API parametreleri TypeScript'te de opsiyonel üretilir.                                                                                                                                                                                                                                                                                            |

#### HTTP & Angular Entegrasyonu

| Ayar                 | Değer              | Açıklama                                                                                                                                                                                                                                              |
| -------------------- | ------------------ | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `template`           | `"Angular"`        | Angular `HttpClient` kullanan client kodu üretir. Metodlar `Observable<T>` döndürür.                                                                                                                                                                  |
| `httpClass`          | `"HttpClient"`     | Angular'ın native `HttpClient` servisi.                                                                                                                                                                                                               |
| `injectionTokenType` | `"InjectionToken"` | Base URL için Angular `InjectionToken` kullanır.                                                                                                                                                                                                      |
| `baseUrlTokenName`   | `"API_BASE_URL"`   | Client'ların inject ettiği token adı. `app.config.ts`'de sağlanır.                                                                                                                                                                                    |
| `rxJsVersion`        | `7.8`              | Angular 21 ile uyumlu RxJS sürümü.                                                                                                                                                                                                                    |
| `withCredentials`    | `false`            | NSwag `false` olduğunda üretilen kodda `withCredentials` hiç yer almaz. Runtime'da `credentialsInterceptor` tüm isteklere `withCredentials: true` ekler (cookie-based auth). Bu ayar NSwag'da değiştirilmese bile interceptor doğru davranışı sağlar. |
| `includeHttpContext` | `true`             | Metodlara opsiyonel `httpContext` parametresi ekler. Interceptor'larda bağlam ayırt etmek için kullanılabilir.                                                                                                                                        |
| `promiseType`        | `"Promise"`        | Angular template'de etkisiz — sadece Fetch/Axios template'leri için geçerli. Angular her zaman `Observable` üretir.                                                                                                                                   |

#### Diğer

| Ayar                | Değer   | Açıklama                                                                                                                             |
| ------------------- | ------- | ------------------------------------------------------------------------------------------------------------------------------------ |
| `wrapDtoExceptions` | `true`  | API hatalarını `ApiException` class'ı ile wrap eder. Structured error handling (status code, message, response body).                |
| `wrapResponses`     | `false` | Yanıtları ekstra wrapper'a sarmaz — direkt DTO döndürülür.                                                                           |
| `handleReferences`  | `false` | API yanıtlarında JSON `$ref`/`$id` referans formatı kullanılmıyor. `false` olması doğru — aktifleştirilmesi gereksiz overhead ekler. |
| `useAbortSignal`    | `false` | Angular template'de implement edilmemiş — aktifleştirilse bile etkisiz.                                                              |
| `queryNullValue`    | `""`    | `null` olan query parametreleri `throw` ile reddedilir, `undefined` olanlar URL'den tamamen çıkarılır.                               |
| `exportTypes`       | `true`  | DTO interface'leri ve type'lar `export` edilir.                                                                                      |

---

## Üretilen Kod Yapısı

### Client Sınıfı

```typescript
@Injectable({ providedIn: 'root' })
export class ProductsClient implements IProductsClient {
    private http: HttpClient;
    private baseUrl: string;
    protected jsonParseReviver: ((key: string, value: any) => any) | undefined = undefined;

    constructor(
        @Inject(HttpClient) http: HttpClient,
        @Optional() @Inject(API_BASE_URL) baseUrl?: string
    ) {
        this.http = http;
        this.baseUrl = baseUrl ?? "http://localhost:5122/";
    }

    getProducts(...): Observable<PaginatedListOfProductSummaryDto> { ... }
    createProduct(...): Observable<number> { ... }
    // ...
}
```

### DTO Interface

```typescript
// Basitleştirilmiş gösterim değil — aşağıdaki gerçek üretilen ProductDto'nun bire bir kopyasıdır:
export interface ProductDto {
  profitMargin?: number | null; // nullable → ?: ... | null
  description?: string | null;
  metalRateDisplay?: number | null;
  metalRateProvider?: string | null;
  mainImageUrl?: string | null;
  images: ProductImageDto[]; // required typed array
  isOwner: boolean;
  accessWarnings: string[];
  id: number;
  code: string;
  pricingMode: PricingMode; // required enum → string literal union
  metalType: MetalType;
  purity: Karat; // required enum (not nullable)
  grossWeight?: number | null;
  netWeight?: number | null;
  workmanship?: number | null;
  fixedCost?: number | null;
  fixedCostCurrency: DisplayCurrency;
  categoryId: number;
  categoryName: string;
  state: ProductState;
  isPublic: boolean;
  price: number;
  currencyCode: DisplayCurrency;
  shortCode: string;
  storeId: number;
  storeName: string;

  [key: string]: any; // index signature (additionalProperties)
}
```

### Enum (String Literal)

```typescript
export type PricingMode = "GramBased" | "FixedCost";
export type Karat = "None" | "8K" | "10K" | "14K" | "18K" | "22K" | "24K" | "800" | "835" | "925" | "999";
export type BillingCycle = "Monthly" | "Yearly";
```

### Exception Handling

```typescript
export class ApiException extends Error {
  status: number;
  response: string;
  headers: { [key: string]: any };
  result: any;
  // ...
}
```

---

## Angular Entegrasyonu

### `app.config.ts`'de Gereken Tek Şey

```typescript
import { API_BASE_URL } from "./core/api/api-client";

providers: [
  // API Base URL (clients are providedIn: 'root' via NSwag useSingletonProvider)
  { provide: API_BASE_URL, useValue: environment.apiUrl },
];
```

Client'lar `providedIn: 'root'` olduğundan ayrıca listelenmeye gerek yoktur.

### Component'lerde Kullanım

```typescript
// Signal-based (rxResource — veri yükleme)
private productsClient = inject(ProductsClient);

products = rxResource({
    loader: () => this.productsClient.getProducts()
});

// Mutasyon (subscribe)
this.productsClient.createProduct(code, purity, ...)
    .subscribe({ next: (id) => { ... }, error: (err) => { ... } });
```

### Testlerde Mock'lama

```typescript
// Interface sayesinde tip güvenli mock:
const mockClient: IProductsClient = {
  getProducts: () => of(mockPaginatedResult),
  createProduct: () => of(42),
  // ...
};

TestBed.configureTestingModule({
  providers: [{ provide: ProductsClient, useValue: mockClient }],
});
```

---

## Regenerasyon

### Komut

```powershell
# Terminal 1 — backend çalışıyor olmalı:
cd src/backend/Api && dotnet run

# Terminal 2 — ayrı terminalde:
cd src/angular && npm run nswag
```

`npm run nswag` şu komutu çalıştırır:

```
cd ../src/backend/Api && dotnet nswag run nswag.json && cd ../../angular
```

### ⚠️ Önemli Kurallar

1. **Backend çalışır durumda olmalıdır** — NSwag `http://localhost:5122/openapi/v1.json` adresinden spec'i çeker.
2. **Ayrı terminalde çalıştırın** — `npm run nswag` aynı terminalde çalıştırılırsa `dotnet run` process'ini öldürebilir.
3. **`api-client.ts` asla manuel düzenlenmez** — her regenerasyonda üzerine yazılır.
4. **Backend API değişikliğinden sonra** mutlaka `npm run nswag` çalıştırılmalıdır.

---

## Tarih (DateTime) Alanları Kullanımı

Backend `DateTime` alanları TypeScript'te `string` olarak üretilir (ISO 8601 formatında):

```typescript
// DTO'daki tip:
trashedAt: string;        // "2026-01-15T10:30:00Z"
periodStart: string;      // "2026-03-01T00:00:00Z"
lastLoginAt?: string | null; // "2026-04-01T08:22:15Z" veya null

// Angular template'de DatePipe ile kullanım (string kabul eder):
{{ dto.trashedAt | date:'dd.MM.yyyy' }}
{{ dto.periodStart | date:'dd.MM.yyyy HH:mm' }}

// TypeScript'te Date nesnesine çevirme (gerekirse):
const date = new Date(dto.periodStart);
const year = date.getFullYear();
```

---

## Nullable Alan Kullanımı

Nullable alanlar `?: ... | null` olarak üretilir. TypeScript strict mode'da optional chaining zorunlu hale gelir:

```typescript
// Doğru ✅
const phone = dto.phoneNumber ?? "N/A";
const year = dto.lastLoginAt ? new Date(dto.lastLoginAt).getFullYear() : null;

// Yanlış ❌ — TypeScript hata verir
const phone = dto.phoneNumber.toUpperCase(); // TS2532: Object is possibly 'null'
```

---

## Yeni Endpoint Grubu Ekleme

1. `src/backend/Api/Endpoints/` altında `EndpointGroupBase`'den türeyen bir sınıf oluşturun:

```csharp
public class Notifications : EndpointGroupBase
{
    public override void Map(RouteGroupBuilder groupBuilder)
    {
        groupBuilder
            .MapGet(GetNotifications, string.Empty)
            .Produces<NotificationDto[]>(StatusCodes.Status200OK)
            .RequireAuthorization();
    }

    static async Task<IResult> GetNotifications(IMediator mediator) { ... }
}
```

2. `MapEndpoints()` otomatik keşfeder — tag `"Notifications"` otomatik uygulanır.
3. Backend'i çalıştırıp `npm run nswag` ile yeniden üretin.
4. Angular tarafında `NotificationsClient` ve `INotificationsClient` otomatik oluşur.

Admin endpoint'leri `Endpoints/Admin/` altına konulur. `GroupName` override edilmezse sınıf adı kullanılır.

---

## Korunan Ayarlar ve Gerekçeleri

| Ayar                                               | Değer             | Gerekçe                                                                                                                                                   |
| -------------------------------------------------- | ----------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `typeStyle`                                        | `"Interface"`     | Hafif, immutable-friendly, tree-shaking uyumlu. Angular data model best practice.                                                                         |
| `enumStyle`                                        | `"StringLiteral"` | Backend `JsonStringEnumConverter` kullanıyor — birebir uyumlu.                                                                                            |
| `withCredentials`                                  | `false`           | NSwag `false` olduğunda üretilen kodda `withCredentials` hiç yer almaz; runtime'da `credentialsInterceptor` bunu `true` olarak ekler (cookie-based auth). |
| `wrapDtoExceptions: true` + `wrapResponses: false` | —                 | Exception'lar structured (`ApiException`), normal response'lar direkt DTO.                                                                                |
| `handleReferences`                                 | `false`           | API'de JSON `$ref`/`$id` referans formatı kullanılmıyor; gereksiz.                                                                                        |
| `useAbortSignal`                                   | `false`           | Angular template'de implement edilmemiş; aktifleştirilse bile no-op.                                                                                      |
| `queryNullValue`                                   | `""`              | `null` → throw, `undefined` → parametre URL'den çıkarılır.                                                                                                |

---

## Future Considerations

### `typeStyle: "Class"` Geçişi

Interface style `jsonParseReviver` alanını üretir ancak `undefined` olarak bırakır — tarih dönüşüm mantığı eklenmez. Eğer gelecekte DTO'larda computed property veya `fromJS()`/`toJSON()` dönüşümü gerekirse, class style'a geçiş değerlendirilebilir. Bu büyük bir kırılma değişikliğidir — tüm DTO kullanım yerleri gözden geçirilmelidir.

### `useAbortSignal`

Angular `HttpClient` zaten `takeUntilDestroyed()` ve `unsubscribe` ile cancellation destekler. NSwag Angular template'de `AbortSignal` implement edildiğinde, uzun süren istekleri cancel etmek için kullanılabilir.

### `wrapResponses`

Şu an `false`. Eğer gelecekte response headers'a (pagination metadata, rate limiting bilgisi vb.) client tarafında erişim gerekiyorsa, `wrapResponses: true` yapılıp spesifik metodlar `wrapResponseMethods`'a eklenebilir.

### Dosya Bölme

Tüm client'lar ve DTO'lar tek `api-client.ts` dosyasında üretilir (~5900 satır). NSwag'ın mevcut sürümü dosya bazlı bölme desteklemiyor. Eğer dosya boyutu sorun olursa, NSwag yerine farklı bir code generator (örn. `openapi-typescript-codegen`, `@hey-api/openapi-ts`) değerlendirilebilir.

### Index Signature (`[key: string]: any`)

Üretilen DTO interface'lerinde `[key: string]: any` index signature bulunur. Bu, OpenAPI spec'in `additionalProperties` desteğinden kaynaklanır. Strict tip güvenliği için backend'de `[JsonExtensionData]` attribute veya schema'da `additionalProperties: false` ayarlanması değerlendirilebilir.
