# S3 Presigned URL Migration Plan

> **Status:** Phase 1 & 2 Implemented (Phase 3: AWS Console — pending deployment)  
> **Created:** 2026-03-31  
> **Target:** .NET 10 / AWSSDK.S3  
> **Priority:** Security (Medium-High)  
> **Estimated Impact:** Backend only (no frontend changes)

---

## Table of Contents

1. [Executive Summary](#1-executive-summary)
2. [Current State Analysis](#2-current-state-analysis)
   - 2.1 [Architecture Overview](#21-architecture-overview)
   - 2.2 [What's Working Well](#22-whats-working-well)
   - 2.3 [Security Gaps](#23-security-gaps)
3. [Problem Statement](#3-problem-statement)
4. [Solution: S3 Presigned URLs](#4-solution-s3-presigned-urls)
   - 4.1 [Why Presigned URLs (KISS)](#41-why-presigned-urls-kiss)
   - 4.2 [How It Works](#42-how-it-works)
   - 4.3 [Alternatives Considered](#43-alternatives-considered)
5. [Implementation Plan](#5-implementation-plan)
   - Phase 1: [Upload Hardening (Cache-Control)](#phase-1-upload-hardening)
   - Phase 2: [Presigned URL Implementation](#phase-2-presigned-url-implementation)
   - Phase 3: [S3 Bucket Lockdown (AWS Console)](#phase-3-s3-bucket-lockdown)
6. [File-by-File Change Specification](#6-file-by-file-change-specification)
7. [Code Examples](#7-code-examples)
8. [Deployment Strategy](#8-deployment-strategy)
9. [Verification & Testing](#9-verification--testing)
10. [Performance Considerations](#10-performance-considerations)
11. [Future: CloudFront Migration Path](#11-future-cloudfront-migration-path)
12. [Risk Assessment](#12-risk-assessment)
13. [Decision Log](#13-decision-log)

---

## 1. Executive Summary

KuyumSmart şu anda ürün görsellerini S3'e yüklüyor ve **kalıcı doğrudan S3 URL'leri** (`https://kuyumsmart.s3.eu-north-1.amazonaws.com/...`) üretiyor. Bu URL'ler hiçbir zaman expire olmaz.

**Problem:** Tenant admin bir ürünü `IsPublic=false` yaptığında, API artık URL sunmayı bırakıyor — ama daha önce bu URL'yi bir yere kaydeden herkes görsellere **sonsuza kadar** erişebilir.

**Çözüm:** S3 bucket'ını tamamen private yap + backend'de `GetPreSignedURL()` ile **1 saatlik TTL'li presigned URL'ler** üret. URL süresi dolduğunda → `403 Forbidden`. Sıfır yeni altyapı gerektirir (CloudFront, Lambda@Edge vb. yok).

Ek olarak: upload pipeline'a **Cache-Control** header'ları eklenir.

---

## 2. Current State Analysis

### 2.1 Architecture Overview

```
┌─────────────┐     multipart/form-data      ┌──────────────┐     PutObject      ┌──────────┐
│   Angular    │ ──────────────────────────▶  │  .NET API     │ ────────────────▶  │  AWS S3   │
│   Frontend   │                              │  Minimal API  │                    │  Bucket   │
└─────────────┘                              └──────────────┘                    └──────────┘
                                                    │                                  │
                                                    │ GetImageUrls()                   │
                                                    │ (string concatenation)           │
                                                    ▼                                  │
                                              Direct S3 URL returned to client ◀───────┘
                                              https://kuyumsmart.s3.eu-north-1.amazonaws.com/...
                                              (permanent, never expires)
```

**Key Pattern:** `product-images/{tenantId}/{productId}/{imageId}_{size}.jpg`  
**4 Size Variants:** small (100px), medium (400px), large (800px), original  
**URL Format:** Virtual-hosted-style: `https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/abc_medium.jpg`

### 2.2 What's Working Well

| Aspect | Status | Details |
|--------|--------|---------|
| Format Validation | ✅ | Magic bytes (`DetectFormatAsync`) + extension check |
| EXIF Stripping | ✅ | EXIF, XMP, ICC, IPTC profiles removed (privacy + size) |
| Multi-size Generation | ✅ | 4 variants (100/400/800/original) with aspect ratio preservation |
| Parallel Upload | ✅ | `Task.WhenAll` for 4 sizes simultaneously |
| Atomic Rollback | ✅ | Partial S3 failure → successfully uploaded files cleaned up |
| Orphan Tracking | ✅ | `OrphanedS3Image` entity for failed deletion background retry |
| Result Pattern | ✅ | No exceptions for business logic; `Result<T>` throughout |
| Size Limits | ✅ | 5MB max, 200-8000px resolution range |
| Key Privacy | ✅ | `ImageKey` is `[JsonIgnore]` on DTO — never sent to client |
| Health Check | ✅ | `S3HealthCheck` registered, verifies bucket access on startup |
| Config Validation | ✅ | `ValidateOnStart()` on `AwsOptions` and `ImageOptions` |
| Tenant Isolation | ✅ | Key prefix includes `tenantId` for folder-level isolation |

### 2.3 Security Gaps

| # | Gap | Severity | Impact |
|---|-----|----------|--------|
| **G1** | **Permanent direct S3 URLs** — anyone with a URL can access forever | 🔴 High | Product unpublish (IsPublic=false) has no effect on previously shared URLs |
| **G2** | **No Cache-Control header** — browsers/CDN can't cache optimally | 🟢 Low | Performance issue, not security; images are GUID-keyed (content-addressable) |
| **G3** | **No CloudFront CDN** — all traffic goes directly to S3 | 🟢 Low | Performance/cost; planned in IMPLEMENTATION-PLAN.md but not blocking |

> **Not — SSE hakkında:** AWS, Ocak 2023'ten itibaren tüm yeni S3 object upload'larını otomatik olarak SSE-S3 (AES256) ile şifreliyor. `PutObjectRequest`'te explicit set etmeye gerek yoktur — kaldırıldı. Kaynak: [AWS S3 Encryption Docs](https://docs.aws.amazon.com/AmazonS3/latest/userguide/serv-side-encryption.html)

---

## 3. Problem Statement

### Senaryo

1. Tenant admin bir ürün oluşturuyor ve 3 görsel yüklüyor
2. Ürün `IsPublic=true` ve `State=Active` — QR kod ile halka açık
3. Bir kullanıcı ürünü QR ile görüntülüyor, tarayıcısında şu URL'ler cache'leniyor:
   ```
   https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/abc_large.jpg
   https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/abc_medium.jpg
   ```
4. Admin ürünü `IsPublic=false` yapıyor
5. API artık bu ürünün URL'lerini döndürmüyor (doğru ✅)
6. **Fakat:** Kullanıcının elindeki URL'ler hâlâ çalışıyor → `200 OK` (yanlış ❌)

### Neden Önemli

- **Gizlilik ihlali:** Yayından kaldırılmış ürün görselleri hâlâ erişilebilir
- **Ticari sır:** Henüz tanıtılmamış koleksiyon görselleri sızabilir
- **KVKK/GDPR:** Görsellerde kişisel veri varsa (özel tasarım, müşteri adına üretim) erişim kontrol edilemiyor
- **Müşteri güveni:** "Ürünümü kaldırdım ama görseller hâlâ internette" durumu

---

## 4. Solution: S3 Presigned URLs

### 4.1 Why Presigned URLs (KISS)

S3 Presigned URL, AWS SDK tarafından imzalanan zaman sınırlı bir URL'dir. URL'de gömülü olan imza ve expire parametreleri sayesinde S3, URL'nin geçerliliğini her istekte doğrular.

**KISS değerlendirmesi:**

| Kriter | Presigned URL | CloudFront Signed URL | Backend Proxy |
|--------|--------------|----------------------|---------------|
| Yeni AWS altyapı | ❌ Yok | CloudFront dist. + OAC + key pair | ❌ Yok |
| Kod değişikliği | 1 metot (~15 satır) | 1 metot + config | Yeni controller + streaming |
| Maliyet | $0 ek | CloudFront data transfer ücreti | Sunucu bandwidth + CPU |
| Latency | Doğrudan S3 | Edge cache (daha hızlı) | Sunucu üzerinden geçiş (daha yavaş) |
| Karmaşıklık | Düşük | Orta | Yüksek |
| CDN Caching | ❌ | ✅ | ❌ |

**Karar:** Presigned URL en az değişiklikle en etkili çözüm. CloudFront gelecekte performans optimizasyonu olarak eklenebilir.

### 4.2 How It Works

```
BEFORE (current):
  GetImageUrls(imageKey) → string concatenation → permanent URL
  "https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/abc_large.jpg"

AFTER (presigned):
  GetImageUrls(imageKey) → s3Client.GetPreSignedURL() → 1-hour TTL URL
  "https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/abc_large.jpg
    ?X-Amz-Algorithm=AWS4-HMAC-SHA256
    &X-Amz-Credential=AKIA.../20260331/eu-north-1/s3/aws4_request
    &X-Amz-Date=20260331T120000Z
    &X-Amz-Expires=3600
    &X-Amz-SignedHeaders=host
    &X-Amz-Signature=abc123..."
```

**Akış:**

```
1. Kullanıcı ürün detayını ister
2. Backend DB'den ProductImage.ImageKey'leri alır
3. Her key için s3Client.GetPreSignedURL() çağırır (sync, ağ çağrısı yok)
4. 1 saatlik presigned URL'ler DTO'da client'a döner
5. Client presigned URL'yi <img src="..."> olarak kullanır
6. S3 URL'deki imzayı ve süreyi doğrular → 200 OK veya 403 Forbidden
7. 1 saat sonra URL expire olur → yeni API isteği gerekir
```

**Ürün unpublish senaryosu:**

```
1. Admin IsPublic=false yapar
2. API artık GetImageUrls() çağırmaz → yeni presigned URL üretilmez
3. Daha önce üretilmiş presigned URL'ler en fazla 1 saat daha çalışır
4. 1 saat sonra → 403 Forbidden (S3 imza expired)
5. ✅ Erişim kesildi
```

### 4.3 Alternatives Considered

#### Alternative A: Backend Image Proxy

```
Client → Backend /api/images/{id} → S3 GetObject → Stream to client
```

**Pros:** Tam erişim kontrolü, anlık revoke, CDN cache bypass  
**Cons:**
- Tüm görsel trafiği backend üzerinden geçer (bandwidth + CPU maliyeti)
- Her product detail sayfası 4×N images stream eder
- Horizontal scaling gerektirir
- **KISS ilkesine aykırı** — ürün gizliliği için tüm mimariyi değiştirmek aşırı

**Verdict:** ❌ Over-engineering. Presigned URL aynı güvenliği sağlıyor.

#### Alternative B: CloudFront Signed URLs + OAC

```
Client → CloudFront (edge cache) → S3 (OAC ile private access)
```

**Pros:** CDN caching, edge delivery, düşük latency, signed URL ile erişim kontrolü  
**Cons:**
- Yeni AWS altyapısı gerekir: CloudFront distribution, Origin Access Control, CloudFront key pair
- Signed URL üretimi RSA key pair gerektirir (Key Management)
- Development/staging ortamlarında da CloudFront gerekir
- Daha karmaşık debugging (invalidation, cache TTL vs signed URL TTL)

**Verdict:** ⏳ Gelecekte performans optimizasyonu olarak eklenecek. Şimdi presigned URL yeterli.

#### Alternative C: S3 Object Tagging + Bucket Policy

```
Product unpublish → S3 PutObjectTagging(IsPublic=false)
Bucket policy: Deny GetObject where tag IsPublic != true
```

**Pros:** S3 seviyesinde erişim kontrolü, URL değişikliği gerektirmez  
**Cons:**
- Her product state değişikliğinde 4×N S3 tag güncelleme gerekir
- Tag-based policy'ler condition key'ler ile karmaşık
- Race condition riski (API cevabı verdi ama tag henüz güncellenmedi)
- S3 tag limiti: 10 tag/obje

**Verdict:** ❌ Daha karmaşık ve fragile. Presigned URL daha basit aynı sonucu verir.

---

## 5. Implementation Plan

### Phase 1: Upload Hardening

**Goal:** PutObject'e Cache-Control ekle — presigned URL'den bağımsız iyileştirme.  
**Risk:** Düşük (yeni upload'lar etkilenir, mevcut objeler değişmez)  
**Dependencies:** Yok

#### Step 1.1: Cache-Control Header

**Dosya:** `backend/Infrastructure/Services/S3/S3ImageService.cs`  
**Metot:** `UploadToS3Async()` (satır ~315)

`PutObjectRequest`'e `Headers.CacheControl = "public, max-age=31536000, immutable"` ekle.

**Neden `immutable`?**
- Image key'ler GUID içeriyor (`product-images/5/123/{GUID}_large.jpg`)
- Görseller hiçbir zaman yerinde güncellenmez — silinip yenisi yüklenir
- `immutable` directive ile tarayıcılar conditional request (304) bile yapmaz
- `max-age=31536000` = 1 yıl (RFC 9111 maximum)
- Presigned URL'ler TTL sonrası expire olsa da, presigned URL'nin tamamı cache key olduğundan aynı URL tekrar kullanılmaz

---

### Phase 2: Presigned URL Implementation

**Goal:** `GetImageUrls()` metodunu presigned URL üretecek şekilde değiştir.  
**Risk:** Orta (tüm image URL'ler değişir, frontend davranışı test edilmeli)  
**Dependencies:** Phase 3'ten ÖNCE deploy edilmeli

#### Step 2.1: AwsOptions'a TTL Konfigürasyonu Ekle (Opsiyonel)

**Dosya:** `backend/Infrastructure/Configuration/AwsOptions.cs`

`S3Options` sınıfına `PresignedUrlExpirationMinutes` property'si ekle (default: 60).

```csharp
public class S3Options
{
    [Required]
    public required string BucketName { get; init; }

    /// <summary>
    /// Presigned URL expiration in minutes. Default: 60 (1 hour).
    /// Maximum: 10080 (7 days for IAM user credentials).
    /// </summary>
    [Range(5, 10080)]
    public int PresignedUrlExpirationMinutes { get; init; } = 60;
}
```

**appsettings.json güncellemesi:**

```json
"AWS": {
    "Region": "eu-north-1",
    "S3": {
        "BucketName": "kuyumsmart",
        "PresignedUrlExpirationMinutes": 60
    }
}
```

#### Step 2.2: GetImageUrls() Metodunu Güncelle

**Dosya:** `backend/Infrastructure/Services/S3/S3ImageService.cs`  
**Metot:** `GetImageUrls()` (satır ~251)

**Mevcut implementasyon (kaldırılacak):**

```csharp
public ProductImageUrls GetImageUrls(string imageKey)
{
    var region = awsOptions.Region;
    var bucket = awsOptions.S3.BucketName;
    var baseUrl = $"https://{bucket}.s3.{region}.amazonaws.com/{imageKey}";

    return new ProductImageUrls
    {
        Small = $"{baseUrl}_small.jpg",
        Medium = $"{baseUrl}_medium.jpg",
        Large = $"{baseUrl}_large.jpg",
        Original = $"{baseUrl}_original.jpg",
    };
}
```

**Yeni implementasyon:**

```csharp
public ProductImageUrls GetImageUrls(string imageKey)
{
    var expiration = DateTime.UtcNow.AddMinutes(awsOptions.S3.PresignedUrlExpirationMinutes);

    return new ProductImageUrls
    {
        Small = GeneratePresignedUrl($"{imageKey}_small.jpg", expiration),
        Medium = GeneratePresignedUrl($"{imageKey}_medium.jpg", expiration),
        Large = GeneratePresignedUrl($"{imageKey}_large.jpg", expiration),
        Original = GeneratePresignedUrl($"{imageKey}_original.jpg", expiration),
    };
}

private string GeneratePresignedUrl(string key, DateTime expiration)
{
    var request = new GetPreSignedUrlRequest
    {
        BucketName = awsOptions.S3.BucketName,
        Key = key,
        Expires = expiration,
        Verb = HttpVerb.GET,
    };

    return s3Client.GetPreSignedURL(request);
}
```

**Önemli notlar:**
- `GetPreSignedURL()` senkron metottur — ağ çağrısı yapmaz, sadece imza hesaplar
- Bu yüzden interface signature'ı değişmez: `ProductImageUrls GetImageUrls(string imageKey)` (sync kalır)
- `DateTime.UtcNow` kullanmak önemli — S3 UTC bekler
- `HttpVerb.GET` — sadece okuma için URL üretiyoruz

#### Step 2.3: Etkilenen Call Site'lar (Değişiklik Gerekmez ✅)

`GetImageUrls()` call site'ları — interface aynı kalıyor, otomatik olarak presigned URL döner:

| Dosya | Satır | Açıklama | Değişiklik |
|-------|-------|----------|------------|
| `Application/Products/Common/ProductEnrichment.cs` | ~94 | Detail view image enrichment | ❌ Yok |
| `Application/Products/GetProducts/GetProductsQuery.cs` | ~148 | List view main image thumbnail | ❌ Yok |
| `Application/Products/GetDeletedProducts/GetDeletedProductsQuery.cs` | ~75 | Trash view thumbnail | ❌ Yok |

#### Step 2.4: Frontend Etkisi (Değişiklik Gerekmez ✅)

Frontend URL'leri opaque string olarak tüketiyor:

```typescript
// product-image-upload.ts — mevcut images SmallUrl kullanıyor
<img [src]="imgUrl" ... />

// product-detail.ts — Galleria component'ı URL'leri direkt kullanıyor
<p-galleria [value]="images()">
```

Presigned URL'ler hâlâ geçerli HTTP URL'ler — `<img src="...">` kullanımı değişmez. Tek dikkat: URL'ler daha uzun olacak (~400-500 karakter vs ~120 karakter). Angular/HTML string uzunluk limiti yok, sorun olmaz.

---

### Phase 3: S3 Bucket Lockdown

**Goal:** S3 bucket'ına public access'i tamamen kapa.  
**Risk:** 🔴 Yüksek — Phase 2 deploy edilmeden yapılırsa tüm görseller kırılır!  
**Dependencies:** Phase 2 kodunun production'da çalışıyor olması ZORUNLU

#### Step 3.1: S3 Block Public Access Aktif Et

**AWS Console / CLI:**

```bash
aws s3api put-public-access-block \
  --bucket kuyumsmart \
  --public-access-block-configuration \
    BlockPublicAcls=true,\
    IgnorePublicAcls=true,\
    BlockPublicPolicy=true,\
    RestrictPublicBuckets=true
```

#### Step 3.2: Public Read Bucket Policy Kaldır (Varsa)

```bash
# Mevcut policy'yi incele
aws s3api get-bucket-policy --bucket kuyumsmart

# Public read izni veren statement varsa kaldır
aws s3api delete-bucket-policy --bucket kuyumsmart
```

#### Step 3.3: IAM Role İzinlerini Doğrula

Backend EC2/ECS task role şu izinlere sahip olmalı:

```json
{
    "Version": "2012-10-17",
    "Statement": [
        {
            "Effect": "Allow",
            "Action": [
                "s3:GetObject",
                "s3:PutObject",
                "s3:DeleteObject"
            ],
            "Resource": "arn:aws:s3:::kuyumsmart/product-images/*"
        },
        {
            "Effect": "Allow",
            "Action": "s3:GetBucketLocation",
            "Resource": "arn:aws:s3:::kuyumsmart"
        }
    ]
}
```

**Not:** `GetBucketLocation` S3HealthCheck için gerekli.

#### Step 3.4: Doğrulama

```bash
# Direct URL artık 403 dönmeli
curl -v "https://kuyumsmart.s3.eu-north-1.amazonaws.com/product-images/5/123/test_large.jpg"
# Expected: 403 Forbidden

# Presigned URL çalışmalı
# (Backend'den alınan presigned URL ile test)
curl -v "<presigned-url-from-api>"
# Expected: 200 OK
```

---

## 6. File-by-File Change Specification

### 6.1 `backend/Infrastructure/Services/S3/S3ImageService.cs`

| Metot | Değişiklik | Açıklama |
|-------|-----------|----------|
| `UploadToS3Async()` | Modify | Cache-Control ekle |
| `GetImageUrls()` | Rewrite | Direct URL → Presigned URL |
| `GeneratePresignedUrl()` | New (private) | Presigned URL helper |

### 6.2 `backend/Infrastructure/Configuration/AwsOptions.cs`

| Sınıf | Değişiklik | Açıklama |
|-------|-----------|----------|
| `S3Options` | Add property | `PresignedUrlExpirationMinutes` (default: 60) |

### 6.3 `backend/Api/appsettings.json`

| Section | Değişiklik | Açıklama |
|---------|-----------|----------|
| `AWS.S3` | Add key | `PresignedUrlExpirationMinutes: 60` |

### 6.4 Değişiklik Gerektirmeyen Dosyalar

| Dosya | Neden |
|-------|-------|
| `Application/Common/Interfaces/Services/IS3ImageService.cs` | Interface signature aynı (sync presign) |
| `Application/Products/Common/ProductEnrichment.cs` | `GetImageUrls()` call site — interface aynı |
| `Application/Products/Common/ProductImageDto.cs` | URL string alanları — tip aynı |
| `Application/Products/GetProducts/GetProductsQuery.cs` | `GetImageUrls()` call site |
| `Application/Products/GetDeletedProducts/GetDeletedProductsQuery.cs` | `GetImageUrls()` call site |
| `Application/Products/GetByShortCode/GetProductByShortCodeQuery.cs` | `EnrichDetailImages()` üzerinden |
| Tüm Angular dosyaları | URL'ler opaque string — hiçbir değişiklik yok |

---

## 7. Code Examples

### 7.1 UploadToS3Async — Before

```csharp
private async Task<Result> UploadToS3Async(string key, Stream stream)
{
    try
    {
        PutObjectRequest request = new()
        {
            BucketName = awsOptions.S3.BucketName,
            Key = key,
            InputStream = stream,
            ContentType = "image/jpeg",
        };

        await s3Client.PutObjectAsync(request);
        return Result.Success();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to upload {Key} to S3", key);
        return Result.Failure(S3ImageErrors.UploadFailed);
    }
}
```

### 7.2 UploadToS3Async — After

```csharp
private async Task<Result> UploadToS3Async(string key, Stream stream)
{
    try
    {
        PutObjectRequest request = new()
        {
            BucketName = awsOptions.S3.BucketName,
            Key = key,
            InputStream = stream,
            ContentType = "image/jpeg",
        };

        request.Headers.CacheControl = "public, max-age=31536000, immutable";

        await s3Client.PutObjectAsync(request);
        return Result.Success();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Failed to upload {Key} to S3", key);
        return Result.Failure(S3ImageErrors.UploadFailed);
    }
}
```

### 7.3 GetImageUrls — Before

```csharp
public ProductImageUrls GetImageUrls(string imageKey)
{
    var region = awsOptions.Region;
    var bucket = awsOptions.S3.BucketName;
    var baseUrl = $"https://{bucket}.s3.{region}.amazonaws.com/{imageKey}";

    return new ProductImageUrls
    {
        Small = $"{baseUrl}_small.jpg",
        Medium = $"{baseUrl}_medium.jpg",
        Large = $"{baseUrl}_large.jpg",
        Original = $"{baseUrl}_original.jpg",
    };
}
```

### 7.4 GetImageUrls — After

```csharp
public ProductImageUrls GetImageUrls(string imageKey)
{
    var expiration = DateTime.UtcNow.AddMinutes(awsOptions.S3.PresignedUrlExpirationMinutes);

    return new ProductImageUrls
    {
        Small = GeneratePresignedUrl($"{imageKey}_small.jpg", expiration),
        Medium = GeneratePresignedUrl($"{imageKey}_medium.jpg", expiration),
        Large = GeneratePresignedUrl($"{imageKey}_large.jpg", expiration),
        Original = GeneratePresignedUrl($"{imageKey}_original.jpg", expiration),
    };
}

private string GeneratePresignedUrl(string key, DateTime expiration)
{
    var request = new GetPreSignedUrlRequest
    {
        BucketName = awsOptions.S3.BucketName,
        Key = key,
        Expires = expiration,
        Verb = HttpVerb.GET,
    };

    return s3Client.GetPreSignedURL(request);
}
```

### 7.5 S3Options — After

```csharp
public class S3Options
{
    [Required]
    public required string BucketName { get; init; }

    /// <summary>
    /// Presigned URL expiration in minutes. Default: 60 (1 hour).
    /// Must be between 5 minutes and 7 days (10080 minutes).
    /// </summary>
    [Range(5, 10080)]
    public int PresignedUrlExpirationMinutes { get; init; } = 60;
}
```

---

## 8. Deployment Strategy

### Deployment Order — KRİTİK ⚠️

```
Phase 1 ──────▶ Phase 2 ──────▶ Phase 3
(SSE + Cache)    (Presigned)     (Bucket Lock)
     │               │                │
     │ Can deploy     │ MUST deploy    │ MUST deploy
     │ independently  │ BEFORE Phase 3 │ AFTER Phase 2
     ▼               ▼                ▼
  No breaking     No breaking     BREAKING for
  change          change*          direct URLs
                                    
  * URL format changes but
    frontend handles it
    transparently
```

### Step-by-Step Deployment

1. **Phase 1 deploy** → `dotnet build` → `dotnet test` → deploy
   - Mevcut objeler etkilenmez, yeni upload'lar SSE + Cache-Control ile gelir
   - Geri alınabilir: risk yok

2. **Phase 2 deploy** → test → deploy
   - API artık presigned URL dönüyor
   - Bucket hâlâ public → hem presigned hem direct URL'ler çalışır (geçiş dönemi)
   - Frontend transparently handles (URL string daha uzun, işlevsel fark yok)
   - Geri alınabilir: eski deploy'a rollback

3. **Phase 3 bucket lock** → AWS Console'da Block Public Access aktif et
   - Direct URL'ler anında 403 olur
   - Presigned URL'ler çalışmaya devam eder
   - ⚠️ **Geri alınamaz değil** ama dikkatle yapılmalı — Block Public Access kaldırılırsa eski durum geri gelir

### Rollback Plan

| Phase | Rollback |
|-------|----------|
| Phase 1 | Kod rollback. Mevcut SSE objeler okunabilir kalır. |
| Phase 2 | Kod rollback. Bucket hâlâ public olduğundan direct URL'ler çalışır. |
| Phase 3 | AWS Console'da Block Public Access kaldır (acil durum). |

---

## 9. Verification & Testing

### 9.1 Unit Tests

```csharp
// Verify GetImageUrls returns URLs containing presigned signature parameters
[Fact]
public void GetImageUrls_Returns_Presigned_Urls_With_Signature()
{
    // Arrange
    var service = CreateS3ImageService(/* mock s3Client */);
    
    // Act
    var urls = service.GetImageUrls("product-images/5/123/abc");
    
    // Assert
    urls.Small.Should().Contain("X-Amz-Signature=");
    urls.Small.Should().Contain("X-Amz-Expires=");
    urls.Medium.Should().Contain("X-Amz-Signature=");
    urls.Large.Should().Contain("X-Amz-Signature=");
    urls.Original.Should().Contain("X-Amz-Signature=");
}
```

### 9.2 Integration Test (E2E)

```bash
# 1. Upload test image
POST /api/products (with image)

# 2. Get product detail — verify presigned URL format
GET /api/products/{id}
# Response.images[0].smallUrl should contain "X-Amz-Signature"

# 3. Access presigned URL directly — should work
curl -v "<smallUrl from step 2>"
# Expected: 200 OK, Content-Type: image/jpeg

# 4. Wait for TTL expiry (or use short TTL in test config)
# Then access same URL
curl -v "<same smallUrl>"
# Expected: 403 Forbidden (AccessDenied)
```

### 9.3 Manual Regression Checklist

- [ ] Ürün oluştur + 3 görsel yükle → görseller görünüyor
- [ ] Ürün düzenle → mevcut görseller görünüyor, yeni görsel eklenebiliyor
- [ ] Ürün sil → trash'teki thumbnail görünüyor
- [ ] QR kod ile ürün görüntüle → görseller görünüyor
- [ ] `IsPublic=false` yap → QR kod "bulunamadı" döndürüyor
- [ ] Ürün listesi → thumbnail'ler görünüyor
- [ ] Ürün detay → gallery çalışıyor (tüm boyutlar)
- [ ] Presigned URL'yi kopyala → 1 saat sonra erişim kesilmiş

---

## 10. Performance Considerations

### Presigned URL Generation Overhead

`GetPreSignedURL()` senkron bir hesaplama yapar (HMAC-SHA256 imzalama). Ağ çağrısı yok.

**Benchmark tahmini:**
- Tek URL: ~0.01-0.05ms
- 4 URL (1 image): ~0.05-0.2ms
- 20 URL (5 images × detail): ~0.25-1ms
- 40 URL (10 products × list): ~0.5-2ms

Bu süreler ihmal edilebilir düzeyde. HTTP round-trip (50-200ms) yanında görünmez.

### Caching Stratejisi (İleride)

Eğer performans sorunu olursa:

```csharp
// IMemoryCache ile 5-dakikalık presigned URL cache'i
// Key: imageKey, Value: ProductImageUrls, TTL: 5 min (< 60 min presigned TTL)
private ProductImageUrls GetOrCreatePresignedUrls(string imageKey)
{
    return memoryCache.GetOrCreate($"presigned:{imageKey}", entry =>
    {
        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
        return GetImageUrls(imageKey);
    })!;
}
```

**Şu an eklenmeyecek** — premature optimization. Performans sorunu ölçüldüğünde eklenecek.

### Browser Caching Davranışı

Presigned URL'lerin her biri unique bir cache key oluşturur (imza + timestamp parametreleri yüzünden). Bu demek oluyor ki:

- Aynı ürün detay sayfasını yeniledikçe, tarayıcı her seferinde yeni URL ile istek yapar
- `Cache-Control: public, max-age=31536000, immutable` S3 seviyesinde set edilmiş olsa da, browser cache key URL'nin tamamı olduğundan presigned URL değiştiğinde cache miss olur
- **Gerçek dünyada:** Kullanıcı ürün detayına her girişte görselleri yeniden indirir. Presigned URL ile bu davranış beklenen ve güvenli.
- **CloudFront gelecekte eklenirse:** CloudFront edge cache aynı origin key'i cache'leyebilir, presigned URL parametrelerini strip ederek → cache hit oranı artar

---

## 11. Future: CloudFront Migration Path

Presigned URL çözümü yerine CloudFront'a geçiş istenildiğinde:

### Mimari

```
Client → CloudFront (edge cache) → S3 (Origin Access Control ile private)
                │
                └── CloudFront Signed URL (TTL: 1 saat)
                    veya CloudFront Signed Cookie (tek cookie ile tüm görsellere erişim)
```

### Gerekli Değişiklikler

1. AWS CloudFront distribution oluştur (`eu-north-1` origin)
2. Origin Access Control (OAC) oluştur — CloudFront'un S3'e erişimi için
3. S3 bucket policy'ye CloudFront OAC izni ekle
4. CloudFront key pair oluştur (RSA-2048)
5. `AwsOptions`'a `CloudFront` section ekle:
   ```json
   {
       "CloudFront": {
           "DistributionDomain": "d1234567890.cloudfront.net",
           "KeyPairId": "KXXXXXXXXXX",
           "PrivateKeyPath": "/path/to/private_key.pem"
       }
   }
   ```
6. `GetImageUrls()` implementasyonunu `AmazonCloudFrontUrlSigner.GetCannedSignedURL()` kullanacak şekilde değiştir
7. Interface aynı kalır: `ProductImageUrls GetImageUrls(string imageKey)`

**Not:** Interface değişmediği için frontend ve application layer dokunulmaz. Sadece infrastructure layer'da implementasyon değişir. Bu da presigned URL çözümünün doğru abstraction seviyesinde olduğunu doğrular.

---

## 12. Risk Assessment

| Risk | Olasılık | Etki | Mitigation |
|------|----------|------|------------|
| Phase 3'ü Phase 2'den önce aktif etme | Düşük | 🔴 Yüksek (tüm görseller kırılır) | Deployment checklist, Phase 2 doğrulama |
| IAM credential expiry → presigned URL'ler çalışmaz | Düşük | 🔴 Yüksek | EC2 instance role / ECS task role kullan (auto-rotate) |
| Presigned URL TTL çok kısa → kullanıcı deneyimi kötü | Orta | 🟡 Orta | 1 saat yeterli; config'den ayarlanabilir |
| S3 SDK `GetPreSignedURL` davranış değişikliği | Çok düşük | 🟡 Orta | SDK major version pinle, changelog takip et |
| Browser presigned URL'yi cache'lemez → performans | Orta | 🟢 Düşük | Beklenen davranış; CloudFront ile çözülür |
| Uzun presigned URL'ler bazı sistemlerde sorun | Çok düşük | 🟢 Düşük | HTTP spec URL limit yok; modern browser'lar 2000+ char destekler |

---

## 13. Decision Log

| # | Karar | Alternatif | Neden |
|---|-------|-----------|-------|
| D1 | Presigned URL | CloudFront Signed URL | Sıfır yeni altyapı. CloudFront gelecekte eklenebilir, interface aynı kalır. |
| D2 | 1 saat TTL | 15 dk / 6 saat | Access token lifetime (1 saat) ile tutarlı. Daha kısa = sık regeneration. |
| D3 | Cache-Control immutable | no-cache | GUID key'li görseller hiçbir zaman güncellenmez. immutable güvenli. |
| D4 | Config'den TTL | Hardcoded | Ortam başına farklı TTL ihtiyacı (dev: 5dk, prod: 60dk). |
| D5 | Sync presign (interface değişmez) | Async refactor | AWS SDK `GetPreSignedURL()` zaten sync ve CPU-only. Async gereksiz. |
| D6 | İlk aşamada cache yok | IMemoryCache | Premature optimization. Presign CPU cost ihmal edilebilir. |

---

## Appendix: AWS Documentation References

- [S3 Presigned URLs](https://docs.aws.amazon.com/AmazonS3/latest/userguide/using-presigned-url.html) — Official docs
- [.NET SDK GetPreSignedURL Example](https://docs.aws.amazon.com/AmazonS3/latest/API/s3_example_s3_Scenario_PresignedUrl_section.html) — Code example
- [Securing S3 Presigned URLs](https://aws.amazon.com/blogs/compute/securing-amazon-s3-presigned-urls-for-serverless-applications/) — AWS Compute Blog
- [S3 Block Public Access](https://docs.aws.amazon.com/AmazonS3/latest/userguide/access-control-block-public-access.html) — Bucket lockdown
