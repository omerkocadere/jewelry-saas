# NSwag TypeScript Client Generation Setup

## 📋 Yapılan Değişiklikler ve Nedenler

### 1. **nswag.json Konfigürasyonu**

#### Runtime: `Net90`

- **.NET 10** için gerekli
- Önceki değer `Net80` idi (.NET 8 için)

#### Document Source: `http://localhost:5122/openapi/v1.json`

- Backend'inizin OpenAPI spec endpoint'i
- Generation sırasında backend **çalışıyor olmalı**

#### TypeScript Version: `5.9`

- **Angular 21**'in gerektirdiği minimum versiyon
- Önceki değer `4.3` idi (eski)

#### Template: `Angular`

- Angular'ın **HttpClient** servisini kullanır
- **Dependency Injection** destekler
- Alternatif `Fetch` template'inden daha modern (Angular ekosistemi için)

#### InjectionToken Type: `InjectionToken`

- Angular'ın modern DI mekanizması
- Önceki `OpaqueToken` deprecated (Angular 4'ten beri)
- Type-safe, test edilebilir

#### RxJS Version: `7.8`

- **Angular 21** ile uyumlu
- Reactive programming için gerekli (Observable, pipe, operators)

#### Generate Optional Parameters: `true`

- API endpoint'lerinde opsiyonel parametreler için **type safety**
- TypeScript'in `?` operatörünü kullanır

#### Wrap DTO Exceptions: `true`

- API hatalarını **ApiException** class'ı ile wrap eder
- Structured error handling imkanı (status code, message, response body)

#### Type Style: `Interface`

- DTOs için **interface** kullanır (class yerine)
- **Neden?**
  - Daha hafif (no runtime overhead)
  - Tree-shaking friendly
  - Angular best practice (data models için)
  - Immutability'yi teşvik eder

#### Output Path: `../../angular/src/app/core/api/api-client.ts`

- Angular projesinde standart lokasyon
- `core` klasörü: shared/singleton servisleri için
- `api` klasörü: backend communication için

---

## 🎯 Angular Tarafında Yapılan Değişiklikler

### 1. **Klasör Yapısı**

```
angular/src/app/core/api/
├── api-config.ts       → API_BASE_URL InjectionToken tanımı
└── api-client.ts       → NSwag tarafından generate edilecek (henüz yok)
```

### 2. **api-config.ts**

- `API_BASE_URL` InjectionToken'ı tanımlar
- **Neden InjectionToken?**
  - String gibi non-class değerleri inject etmek için type-safe yöntem
  - Test'lerde mock URL sağlamayı kolaylaştırır
  - Environment'a göre farklı URL'ler kullanabilme

### 3. **app.config.ts**

- `provideHttpClient()` eklendi
  - **Angular 15+ standalone API**
  - `HttpClientModule` yerine geçer (deprecated)
  - NSwag'ın Angular template'i HttpClient inject eder
- `API_BASE_URL` provider eklendi
  - Tüm generated client'lar bu token'ı inject eder
  - `useValue: 'http://localhost:5122'` → backend URL'i

### 4. **package.json**

- `generate-api-client` script eklendi
- Komut: Backend'e gidip `nswag run` çalıştırır, sonra Angular'a geri döner

---

## 🚀 Kullanım

### İlk Kurulum

```powershell
# NSwag CLI'yi global olarak kur (bir kere)
dotnet tool install -g NSwag.ConsoleCore
```

### TypeScript Client Generation

```powershell
# Yöntem 1: Backend'den çalıştır
cd backend/Api
dotnet run  # Backend'i başlat (başka terminal)
nswag run nswag.json

# Yöntem 2: Angular'dan npm script ile
cd angular
npm run generate-api-client  # Backend çalışıyor olmalı!
```

### Generated Client Kullanımı

```typescript
import { Component, inject } from "@angular/core";
import { ProductsClient } from "./core/api/api-client";

@Component({
  selector: "app-products",
  template: `
    @if (products) {
    <div>{{ products.length }} ürün bulundu</div>
    }
  `,
})
export class ProductsComponent {
  // Modern Angular DI - inject() function
  private productsClient = inject(ProductsClient);
  products: any[] = [];

  ngOnInit() {
    // RxJS Observable döner (async pipe ile de kullanılabilir)
    this.productsClient.getProductByShortCode("ABC").subscribe({
      next: (product) => console.log(product),
      error: (err) => console.error("API Error:", err),
    });
  }
}
```

---

## 🔄 Ne Zaman Regenerate Etmeli?

TypeScript client'ı şu durumlarda yeniden generate edin:

- ✅ Backend'de yeni endpoint eklediğinizde
- ✅ DTO/Model değişikliklerinde
- ✅ Request/Response şeması değiştiğinde
- ✅ OpenAPI metadata güncellendiğinde (summary, description, tags)

---

## ⚠️ Önemli Notlar

### 1. Backend Çalışmalı

- `nswag run` komutu `http://localhost:5122/openapi/v1.json`'a HTTP isteği atar
- Backend ayakta değilse generation başarısız olur

### 2. Generated Dosyayı Commit Etmeli miyiz?

- **Evet (önerilen):** Tüm takım aynı client'ı kullanır, build tutarlıdır
- **Hayır:** Her geliştirici kendi generate eder (daha esnek ama tutarsızlık riski)

### 3. .gitignore

Eğer commit etmek istemezseniz:

```gitignore
# angular/.gitignore
src/app/core/api/api-client.ts
```

### 4. CI/CD Pipeline

Build pipeline'ınızda:

```yaml
# Örnek: GitHub Actions
- name: Start Backend
  run: dotnet run --project backend/Api &

- name: Wait for API
  run: sleep 10

- name: Generate TypeScript Client
  run: |
    cd backend/Api
    nswag run nswag.json
```

---

## 📚 Referanslar

- [NSwag Wiki - TypeScript Generator](https://github.com/RicoSuter/NSwag/wiki/TypeScriptClientGenerator)
- [NSwag Wiki - Angular Template](https://github.com/RicoSuter/NSwag/wiki/TypeScriptClientGenerator-Angular)
- [Angular - HttpClient](https://angular.dev/guide/http)
- [Angular - Dependency Injection](https://angular.dev/guide/di)
- [TypeScript Handbook](https://www.typescriptlang.org/docs/handbook/intro.html)

---

## 🎓 Best Practices Özeti

1. **Interface > Class** DTOs için (hafif, tree-shakeable)
2. **InjectionToken** non-class dependencies için
3. **provideHttpClient()** modern standalone API
4. **inject()** function modern DI (constructor yerine)
5. **RxJS 7.8+** async operations için
6. **TypeScript 5.9+** Angular 21 requirement
7. **API_BASE_URL** environment'a göre değiştirilebilir
8. **Regenerate** her backend değişikliğinde

---

**Son Güncelleme:** 23 Kasım 2025  
**Angular Versiyonu:** 21.0.0  
**.NET Versiyonu:** 10.0  
**NSwag Versiyonu:** 14.2.0 (MSBuild), 14.6.3 (AspNetCore)
