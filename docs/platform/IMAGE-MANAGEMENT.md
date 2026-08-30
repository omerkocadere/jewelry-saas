# Product Image Management

Complete reference for the KuyumSmart image pipeline: upload processing, frontend pre-compression, S3 storage variants, CDN delivery, and infrastructure.

---

## 1. Backend Upload Pipeline

All uploads pass through a fixed security + processing sequence regardless of input source (browser pre-processed WebP or raw JPEG/PNG from direct API calls):

```
Stream received
  │
  ├─ 1. Seekability check        — rejects non-seekable streams immediately
  ├─ 2. File size check          — max configurable (default 5 MB via ImageOptions)
  ├─ 3. Magic byte format check  — Image.DetectFormatAsync with RestrictedConfig (JPEG / PNG / WebP only)
  ├─ 4. Dimension pre-check      — Image.IdentifyAsync: min 200px / max 8000px, header-only read
  ├─ 5. Full decode               — Image.LoadAsync; MaxFrames=1, SkipMetadata=true
  ├─ 6. AutoOrient               — applies EXIF rotation to pixel data before stripping metadata
  └─ 7. Metadata strip           — EXIF, XMP, ICC, IPTC nulled
       │
       └─ Encode 4 variants sequentially → Upload 4 variants in parallel to S3
```

Steps 1–7 always run. There is no bypass for pre-processed input.

**Why `RestrictedConfig`:** Only JPEG, PNG, WebP decoders are registered. Unknown formats are rejected at both the magic-byte layer and the decoder level — two independent rejection points.

**Why sequential encode + parallel upload:** Encoding all 4 variants simultaneously would keep multiple full-resolution copies alive in RAM. Sequential encoding followed by parallel upload keeps peak memory at ~1 clone at a time while still parallelising the network I/O.

### Shared image utilities (`Infrastructure/Services/Images/`)

The decode, validate, normalize and encode steps live in one shared place, consumed by **both** the product pipeline and AI Studio so there is no duplicated image logic:

| File | Responsibility |
| --- | --- |
| [`ImageDecoder`](../src/backend/Infrastructure/Services/Images/ImageDecoder.cs) | Hardened ImageSharp config (JPEG/PNG/WebP only), `ValidateAsync` (header-only format/size/dimension check), `NormalizeInPlace` (AutoOrient + metadata strip) |
| [`WebpEncoding`](../src/backend/Infrastructure/Services/Images/WebpEncoding.cs) | Single source of truth for WebP encoding: quality constants (`TileQuality` 80 for small grid/table tiles, `SourceQuality` 90 for everything shown big — masters, Large, AI Studio cover art, `PrintQuality` 95 for print/4K upscale), the `SourceMaxDimension` (2048) cap + `EncodeAsync` / `EncodeResizedAsync` (resize never upscales) |
| [`ImageErrors`](../src/backend/Infrastructure/Services/Images/ImageErrors.cs) | Shared `Image.*` error vocabulary (generic — not S3-specific) |
| [`ProductImageService`](../src/backend/Infrastructure/Services/Products/ProductImageService.cs) | The product pipeline above (`IProductImageService`). Writes and deletes only — **never builds display URLs** |

> **URLs come from one place.** `ProductImageService` does not generate display URLs. Every product image URL is produced by [`ICloudFrontSigningService.GetSignedImageUrls`](../src/backend/Infrastructure/Services/CloudFront/CloudFrontSigningService.cs) in the query handlers (signed CloudFront in production, direct S3 in dev — see §6). A previous unused `GetImageUrls` method on the image service was dead code and has been removed.

---

## 2. Frontend Pre-Processing

Browser-side compression is centralized in one shared helper, **`compressImageToWebp`** ([shared/utils/image-compression.ts](../src/angular/src/app/shared/utils/image-compression.ts)), used by **both** the product image upload (`ProductImageUpload`) and **AI Studio** source upload. It wraps [`browser-image-compression`](https://www.npmjs.com/package/browser-image-compression) (~30 KB gzip, minimal transitive dependencies — currently `uzip`) and converts each selected file to WebP before the upload request is sent.

```typescript
// compressImageToWebp defaults — aligned with the backend pipeline
imageCompression(file, {
  maxSizeMB: 5, // hard ceiling matching backend validation (ImageOptions.MaxFileSizeBytes)
  maxWidthOrHeight: 2048, // caps longest side at the source standard (WebpEncoding.SourceMaxDimension)
  fileType: "image/webp", // converts JPEG/PNG to WebP
  initialQuality: 0.9, // Q90 — the single source/compression quality standard (WebpEncoding.SourceQuality)
  useWebWorker: true, // runs in a WebWorker; UI stays responsive
});
```

The compressed file is used only if it is smaller than the original (`compressed.size < file.size`). If compression produces a larger result or throws, the original file is used as a silent fallback — **the helper owns this fallback so callers never repeat it**.

> **One quality standard (Q90).** Product and AI Studio source images both encode at Q90 on the backend (`WebpEncoding.SourceQuality`), and the frontend compresses to the same Q90. A browser-compressed WebP re-encoded at Q90 is near lossless. Q90 is visually indistinguishable from Q95 for jewelry photography but produces meaningfully smaller files — less S3 storage, bandwidth, and AI-provider cost.

**Processing order:**

1. File validation (5 MB cap, JPEG/PNG/WebP format, max 5 images) runs against the **original** file before compression.
2. Files that pass validation are compressed in parallel via `Promise.all`.
3. Compressed `File` objects (WebP) replace originals everywhere: preview URLs, upload payload, `imagesChange` event.
4. On compression error (unusual format edge case), falls back to the original file silently — never blocks the upload.

**UX:** Silent processing — no size-before/after display. Canvas `drawImage` inside browser-image-compression automatically applies EXIF orientation (canvas strips EXIF), so backend `AutoOrient` is a no-op for browser uploads (but is still required for direct API uploads and direct tool access).

**Upload bandwidth impact:**

| Source                       | Before                       | After                    |
| ---------------------------- | ---------------------------- | ------------------------ |
| 5 MP phone JPEG              | ~3–5 MB                      | ~400–600 KB WebP Q90     |
| 12 MP DSLR JPEG              | ~5 MB (capped at validation) | ~500–700 KB WebP Q90     |
| Already-small WebP (≤300 KB) | ~300 KB                      | ~300 KB (minimal change) |

Reduction: **~75–85%** for typical phone/DSLR product photos.

---

## 3. Size Variants

Four variants are encoded sequentially and uploaded to S3 in parallel:

| Variant | Size (longest side) | Quality        | S3 key suffix  | Primary use                          |
| ------- | ------------------- | -------------- | -------------- | ------------------------------------ |
| Small   | 160 px              | WebP lossy Q80 | `_small.webp`  | Table-row & gallery thumbnails       |
| Medium  | 640 px              | WebP lossy Q80 | `_medium.webp` | Grid cards + table zoom-preview      |
| Large   | 1600 px             | WebP lossy Q85 | `_large.webp`  | Product detail main image · RFID handheld |
| Source  | 2048 px (max)       | WebP lossy Q90 | `_source.webp` | AI APIs, upscaling, downloads        |

**Three quality tiers, and why they differ:**

| Constant | Value | Applies to | Rationale |
| --- | --- | --- | --- |
| `TileQuality` | Q80 | Small, Medium | Genuinely small tiles; higher quality buys nothing visible at that size |
| `DisplayQuality` | Q85 | Large | The biggest variant a client is *shown* — end of the line, nothing re-encodes it |
| `SourceQuality` | Q90 | Source, AI Studio covers | Processed further downstream, so loss here compounds through later generations |

Large used to share Q90 with Source. They diverged when Large moved to 1600 px: at that resolution it carries enough real detail that the last five quality points are invisible, while costing a third of the file. Measured with the production encoder on real product photos — **Q85 is 67% of Q90's bytes, Q80 is 56%**. Q80 was rejected: inspected at 1:1 it visibly softens woven-chain and mesh texture, which is exactly what a jewellery customer judges. Source stays at Q90 because it feeds AI edit models and zoom, where quality lost once is lost in every derived image.

Net effect of 1280/Q90 → 1600/Q85: **more pixels and fewer bytes** — roughly a 35 KB median against the old 40 KB, while giving the RFID handheld ~900 px of width instead of ~720 px.

The variant set itself is the [`ProductImageVariant`](../src/backend/Domain/Products/ProductImageVariant.cs) enum, which also owns the S3 key suffixes — encode/upload, the delete sweep, URL signing, and the public image endpoint all derive from it, so adding or renaming a variant is one edit. Pixel caps and quality stay in `ProductImageService`.

Display sizes are picked per frontend surface for the **common device** (1× desktop / 2× phone — see §8), not to cover every edge (4K-retina grid, 3× flagship). Constants live in [`ProductImageService`](../src/backend/Infrastructure/Services/Products/ProductImageService.cs) and apply to **new uploads**; changing them does not re-encode existing images (each variant is a distinct S3 object).

### Device consumption (RFID handheld)

The RFID terminal does not build CDN URLs itself. It calls `GET /api/Products/image/{shortCode}?size=small|medium|large` and follows the **302** to the signed CloudFront URL — no bytes proxied through the API, so CDN caching applies normally. `size` is case-insensitive; `source` is rejected (400) so the 2048px master is never reachable anonymously. Full contract and the ShortCode-vs-EPC rationale → [INVENTORY-SCAN.md](../rfid/INVENTORY-SCAN.md).

All variants preserve aspect ratio (`ResizeMode.Max` — no cropping, no padding) and never upscale. A 1000×600 image resized to max 160px → 160×96, not 160×160; a 1500px image at the source cap stays 1500px.

**Why 2048px source (`WebpEncoding.SourceMaxDimension`):**

- Sized for the AI provider — the per-tier edit model (default `fal-ai/nano-banana-2/edit`, native ~2K output ≈ 4 MP; see [AI-JEWELRY-IMAGE-PLAYBOOK.md](../ai-studio/AI-JEWELRY-IMAGE-PLAYBOOK.md)). A 2048px-longest-side image is ~3–4 MP at most: at/above the model's output resolution, so no usable detail is lost feeding it as the reference.
- **Hard upper bound on purpose:** a larger source (e.g. 4096px ≈ 16 MP) is downscaled by the provider anyway and only wastes upload/bandwidth — and per-MP-billed models (the legacy FLUX path) would even charge for the oversized reference input. 2048 guarantees we never push an oversized image through.
- 2× AI upscaling (2048 → 4096px) is sufficient for print-quality output.
- **Both pipelines cap at the same 2048** — `ProductImageService` and `AiStudioAssetService.UploadSourceAsync`. Previously only the product pipeline downscaled; AI Studio stored sources at full resolution (up to the 8000px validation limit), so a direct API upload without the frontend pushed a multi-megapixel original to the provider. Now fixed.

---

## 4. S3 Key Pattern

```
{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp

Example: product-images/5/123/a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6_small.webp
```

| Segment     | Source                                                            |
| ----------- | ----------------------------------------------------------------- |
| `prefix`    | `AWS:S3:ImageKeyPrefix` config — required, per environment (see [§4.1](#41-ortam-i̇zolasyonu)) |
| `tenantId`  | Integer tenant ID                                                 |
| `productId` | Integer product ID (lets the bucket be browsed per product) |
| `imageId`   | `Guid.NewGuid().ToString("N")` — 32-char lowercase hex, no dashes |
| `size`      | `small` \| `medium` \| `large` \| `source`                        |

`UploadProductImageAsync` returns the key prefix (without `_{size}.webp`) which is stored in `ProductImage.ImageKey`. All URL generation appends the size suffix.

### 4.1 Ortam İzolasyonu

Tek bir bucket (`kuyumsmart`) var; ortamları ayıran şey bucket değil, **key prefix'leri**. Her ortam kendi
prefix'lerini `appsettings.{Environment}.json` içinde belirtir; base dosyada değer yoktur ve ikisi de
`required` olduğundan eksik bırakan bir ortam **açılışta hata verir** — sessizce prod'un deposuna yazamaz.

| Ortam | `ImageKeyPrefix` | `AiStudioKeyPrefix` |
| --- | --- | --- |
| Production | `product-images` | `ai-studio` |
| Staging / Development | `product-images-test` | `ai-studio-test` |

> Staging ve Development aynı satırda çünkü aynı **veritabanını** paylaşıyorlar (`TestConnection`;
> `DatabaseServiceExtensions` prod dışındaki her ortamı ona bağlar). Depolama alanı veritabanını takip eder —
> tersi, tek bir veritabanının kayıtlarını iki ayrı prefix'e dağıtırdı.

**Prefix ayrımı tek başına yetmez.** Test veritabanı periyodik olarak prod'dan restore ediliyor, dolayısıyla
her restore sonrası test ortamı **prod'a ait anahtarlar** taşır. Orada bir ürünü silmek — test ederken son
derece olağan bir iş — `DeleteProductImagesAsync`'e prod'un anahtarlarını verir ve prod'un canlı servis ettiği
dosyaları siler. Bu yüzden sınır config'den varsayılmaz, **işlem anında zorlanır**:

`EnvironmentScopedObjectStorage`, `IObjectStorage`'ı sarmalar ve her **mutasyonun** hedef anahtarının bu
ortamın prefix'lerinden birinin altında olmasını şart koşar (`S3Options.WritablePrefixes`). Okumalar
kasıtlı olarak serbesttir: restore edilmiş bir test veritabanının prod'un fotoğraflarını göstermesi
*beklenen* davranıştır ve okumak kimseye zarar vermez. `CopyAsync` yalnız **hedefinden** denetlenir — kaynak
bir okumadır, ki bu test'te restore edilmiş bir ürün fotoğrafından AI render üretmeyi mümkün kılar.

Hata modeli port'un kendi ayrımını izler: tekil işlemler `ObjectStorageScopeViolationException` fırlatır;
`DeleteManyAsync` reddedilen anahtarları **veri** olarak `Failed` içinde döndürür ve izin verilenleri yine de
siler. Tekil silme çağrılarının hepsi best-effort olduğundan reddedilen bir silme kullanıcıya yansımaz —
log'a düşer, dosya prod'da kalır. Bu bir savunma katmanıdır; önüne bucket policy veya ortam başına IAM
kimliği konması gerekir. Testleri: `Tests/Common/EnvironmentScopedObjectStorageTests.cs`.

---

**Upload is a non-transactional side effect — it runs outside the retriable DB write.** Connection-resiliency retry (`EnableRetryOnFailure`) can replay a transactional delegate, and a replay must never re-run the upload. So handlers upload first, then persist the `ProductImage` row in a short DB write; on failure they delete the uploaded key (compensation). There is no bucket-scanning orphan reconciliation — a delete that itself fails only leaves cost-only orphans, surfaced via the `StorageDeletionsFailed` metric (see §5). `CreateProduct` is two-phase: the product row commits first (productId is then known and stable), then images upload and attach.

---

## 5. Deletion & Orphan Handling

`DeleteProductImagesAsync` expands each image key into its 4 variant objects and issues a single `IObjectStorage.DeleteManyAsync` call. The chunking lives in the storage port (`S3ObjectStorage.DeleteManyAsync`), which splits the flattened object-key list into batches of 1000 (the AWS `DeleteObjects` hard limit) — so 250 image keys × 4 variants = 1000 objects fill exactly one batch.

**Rollback on upload failure:** If any S3 upload fails, `DeleteProductImagesAsync` is called immediately for the partially-uploaded key. If the rollback itself fails (network), the objects become cost-only orphans (no integrity risk) — counted via the `StorageDeletionsFailed` metric, not actively reclaimed.

**Permanent product deletion:** Hard delete + best-effort S3 cleanup via `IProductImageService.DeleteProductImagesAsync` (fire-and-forget). DB transaction commits first — ensures data consistency if S3 deletion fails transiently.

**Orphan philosophy — accept + observe:** Failed deletes are **rare** (S3 `DeleteObject` is idempotent and the SDK retries transient faults) and **cost-only**. There is deliberately no orphan-tracking table or background retry sweeper (that would be a partial solution anyway — it misses crash/partial-upload orphans). All cleanup deletes (`DeleteProductImagesAsync`, `DeleteJobAssetsAsync`) are best-effort/fire-and-forget and funnel through `IObjectStorage.DeleteManyAsync`; that single choke point increments the `StorageDeletionsFailed` OpenTelemetry counter for every failed object, so coverage never depends on each caller. Alert on it (e.g. `increase(kuyumsmart_storage_deletions_failed_total[1h]) > N`); if real orphan accumulation is ever proven, add a periodic bucket↔DB **reconciliation** job (covers all orphan sources) rather than per-failure tracking.

---

## 6. CloudFront Signed URLs

### Architecture Overview

Product images are stored in a **private S3 bucket** and served exclusively through a **CloudFront distribution secured with Origin Access Control (OAC)**. Every image URL the API returns to clients is a **CloudFront Signed URL** that expires at midnight UTC the next day.

```
                                  ┌──────────────────────────────────────┐
  API Response                    │         CloudFront Edge (POP)         │
  (signed URL)                    │                                       │
    Browser ──────────────────────►  1. Validate signed URL signature     │
                                  │  2. Check KeyGroup (TrustedKeyGroups) │
                                  │  3. Verify Expires > now              │
                                  │  4. Serve from CDN cache OR fetch     │
                                  │     from S3 via OAC (SigV4)          │
                                  │  5. Apply ResponseHeadersPolicy       │
                                  │     (Cache-Control: public,           │
                                  │      max-age=86400)                   │
                                  └──────────────────────────────────────┘
                                                    │
                                          (OAC — only access path)
                                                    │
                                  ┌─────────────────▼────────────────────┐
                                  │      Private S3 Bucket               │
                                  │  PublicAccessBlock: all true         │
                                  │  No public ACLs                      │
                                  └──────────────────────────────────────┘
```

An unsigned or expired URL receives `403 Forbidden` from the CloudFront edge — the request never reaches S3.

### Why This Setup?

| Requirement                                       | How it is met                                                                                                         |
| ------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| S3 bucket must be private                         | OAC — CloudFront is the only principal that can call `s3:GetObject`                                                   |
| Images visible only to authenticated users        | Query handlers return `403` before URL enrichment for private products + anonymous callers                            |
| Signed cookies unsafe in multi-tenant context     | Cookies are domain-scoped and can bleed across tenants; per-resource signed URLs are isolated                         |
| Browser caching without re-downloading on refresh | Deterministic daily-snap `Expires` → identical URLs all day → CDN cache hits + `Cache-Control: public, max-age=86400` |
| Key rotation without redeployment                 | Rotate in AWS CloudFront + update `KeyPairId` and `PrivateKeyPem` in app config; no code change                       |

### Signed URL Anatomy

```
https://d3imt6smofqsnj.cloudfront.net/product-images/5/123/abc_small.webp
    ?Expires=1743811200
    &Signature=abc123~def456-ghi789_...
    &Key-Pair-Id=K2SNV56JWEM848
```

| Parameter     | Description                                                                              |
| ------------- | ---------------------------------------------------------------------------------------- |
| `Expires`     | Unix epoch seconds of expiry (midnight UTC next day)                                     |
| `Signature`   | RSA-SHA1 signature over the canned policy, URL-safe Base64 encoded (`+→-`, `=→_`, `/→~`) |
| `Key-Pair-Id` | CloudFront public key ID — identifies which key in the KeyGroup to use for verification  |

### Daily Snap Strategy

The API computes expiry as **midnight UTC of the next calendar day**, not as a sliding `now + 24h`:

```csharp
// CloudFrontSigningService.cs
var utcNow = DateTimeOffset.UtcNow;
var expiresOn = new DateTimeOffset(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, TimeSpan.Zero)
    .AddDays(1);
```

**Why this matters for caching:**

- A URL generated at 09:00 and one generated at 17:00 on the same UTC day produce **identical `Expires` values**, and therefore **identical signatures**.
- Two different users loading the same product on the same day receive identical URLs → both hit the same CDN cache entry.
- The browser caches the URL for `max-age=86400` seconds without any network round-trip.

**Trade-off:** A URL generated at 23:59:59 UTC expires in ~1 second. A product page loaded just before midnight may show broken images for the first few seconds of the new day (before the next page refresh regenerates URLs). This is an acceptable edge case for a product catalog.

### Server-Side Memoization

The daily snap also makes the signature **reusable in-process**, which the service exploits: `SignCanned` memoizes `url → signedUrl` for the rest of the UTC day.

This matters because `AmazonCloudFrontUrlSigner.GetCannedSignedURL` re-reads the PEM and re-imports the RSA key on **every** call, and callers sign in bulk — a product grid signs 4 variants per row, and the AI Studio library signs up to 48 URLs per page (24 assets × asset + source), repeated for every infinite-scroll page and every filter change. Since all same-day callers snap to one `Expires`, those signatures are byte-identical, so caching them is a pure win with no behavioural change.

- **Rollover:** the whole table is a single swappable object (`DailyUrlCache`), so a new UTC day is one atomic reference write rather than a `Clear()` racing concurrent readers. Yesterday's now-expired URLs can never be served.
- **Bound:** `MaxCachedUrlsPerDay = 20_000`. Past the cap, signing simply goes uncached — no eviction churn. It is a guard against a crawl over a huge catalog pinning memory in a singleton, not a tuning knob; real traffic sits orders of magnitude below it.
- The service is registered as a **singleton**, so the cache is process-wide.

### Caching Chain

```
Browser (max-age=86400)
    ↓  cache miss or first load
CloudFront Edge cache (CachingOptimized policy, default TTL 86400s)
    ↓  CDN cache miss or first origin fetch
S3 Object (raw)
```

**CloudFront cache key:** The `Managed-CachingOptimized` policy (`658327ea-f89d-4fab-a63d-7e88639e58f6`) has **Query strings: None** — CloudFront validates signed URL parameters at the edge then **strips them from the cache key**. The cache key is path-only. Day 2's new `Expires`/`Signature` values hit the same CDN cache entry as Day 1 (until edge TTL expires) — no per-day cache churn.

**Browser cache:** The `ResponseHeadersPolicy` sends `Cache-Control: public, max-age=86400` with `Override: true`. This eliminates 304 round-trips — browsers treat images as valid for 24 hours.

> **Why 304s happened without this:** without `Cache-Control: max-age`, browsers only had ETag/Last-Modified to go on and sent `If-None-Match` on every page load. CloudFront responded 304 — correct result, unnecessary round-trip. `max-age` eliminates the round-trip entirely.

### Privacy & Access Control

```
GET /products/{shortCode}   (anonymous request)
        │
        ▼
  GetProductByShortCodeQuery
        │
        ├─ product.IsPublic == false  →  Result.Failure(403)      ← URL generation never happens
        │
        └─ product.IsPublic == true   →  EnrichDetailImages()
                                               │
                                               ▼
                                    CloudFrontSigningService
                                    .GetSignedImageUrls(imageKey)
                                               │
                                               ▼
                                    Signed URLs (expire at midnight UTC)
```

Authenticated users always go through the enrichment path. If a user's session expires mid-day, any signed URLs already rendered in their browser remain valid until midnight UTC. This is the accepted trade-off of the daily snap strategy.

### Signing Algorithm

CloudFront **canned policy** signing:

```
policy      = {"Statement":[{"Resource":"<url>","Condition":{"DateLessThan":{"AWS:EpochTime":<epoch>}}}]}
signature   = RSASSA-PKCS1-v1_5-SHA1( UTF8(policy) )
urlSafeSig  = Base64(signature).replace('+','-').replace('=','_').replace('/','~')
signedUrl   = <url>?Expires=<epoch>&Signature=<urlSafeSig>&Key-Pair-Id=<keyPairId>
```

SHA-1 is **required** by the CloudFront canned policy spec — it is not a choice. Its use here is for URL signature authentication only, not data integrity.

Policy inputs (`imageKey`, `url`) are validated against characters that would break the hand-built JSON string (`"`, `\`, control characters) — matching the validation from the AWS SDK's 2025 JSON injection vulnerability fix.

### `CloudFrontSigningService` Internals

- **Singleton**: RSA key imported once at startup via `RSA.ImportFromPem` — not on each request.
- **Fast-fail**: malformed PEM throws `CryptographicException` during DI initialization, not on the first request.
- **Dev fallback**: when `CloudFront` config section is absent, `CloudFrontOptions?` is `null` and the service falls back to direct S3 virtual-hosted URLs (requires public-read bucket in dev).
- **Co-null invariant**: `_rsa` and `_cfOptions` are always both null (dev) or both non-null (production).

> **Operational hazard:** In production the S3 bucket has `BlockPublicAccess: true`. If the CloudFront config section is absent or misconfigured, the fallback returns direct S3 URLs that **always return 403**. The app starts without error — all product images silently break. Always verify the CloudFront section is present and correct when deploying.

### Key Generation

```bash
openssl genrsa -out cf_private.pem 2048
openssl rsa -pubout -in cf_private.pem -out cf_public.pem
openssl rsa -check -in cf_private.pem
```

- `cf_public.pem` → CloudFormation parameter `PublicKeyPem`
- `cf_private.pem` → `AWS__CloudFront__PrivateKeyPem` in `src/backend/Api/.env` (git-ignored); backup in AWS Secrets Manager
- Delete both files from local disk after storing the private key

### Key Rotation

Add the new public key to the existing `KeyGroup` (CloudFront supports multiple keys per group), update `PrivateKeyPem` and `KeyPairId` in app config, then remove the old key. No redeployment needed.

### Cache Invalidation

```bash
# Invalidate all images
aws cloudfront create-invalidation --distribution-id <DistributionId> --paths "/*"

# Invalidate one product's images (after image replacement)
aws cloudfront create-invalidation \
  --distribution-id <DistributionId> \
  --paths "/<imageKey>_small.webp" "/<imageKey>_medium.webp" \
          "/<imageKey>_large.webp" "/<imageKey>_source.webp"
```

### Infrastructure (CloudFormation)

Template: `src/infrastructure/cloudformation/s3-cloudfront.yaml`

| Resource                     | Type                                     | Purpose                                                                         |
| ---------------------------- | ---------------------------------------- | ------------------------------------------------------------------------------- |
| `ImageBucket`                | `AWS::S3::Bucket`                        | Private image storage; all public access blocked                                |
| `ImageBucketPolicy`          | `AWS::S3::BucketPolicy`                  | Grants `cloudfront.amazonaws.com` `s3:GetObject`; pins to this distribution ARN |
| `OriginAccessControl`        | `AWS::CloudFront::OriginAccessControl`   | SigV4 origin signing (`always`); replaces legacy OAI                            |
| `SigningPublicKey`           | `AWS::CloudFront::PublicKey`             | RSA-2048 public key used to verify signed URL signatures                        |
| `SigningKeyGroup`            | `AWS::CloudFront::KeyGroup`              | Groups `SigningPublicKey`; referenced as `TrustedKeyGroups`                     |
| `ImageResponseHeadersPolicy` | `AWS::CloudFront::ResponseHeadersPolicy` | Adds `Cache-Control: public, max-age=86400` to every viewer response            |
| `CloudFrontDistribution`     | `AWS::CloudFront::Distribution`          | https-only, `CachingOptimized` cache policy, `TrustedKeyGroups` enforced        |

```bash
aws cloudformation deploy \
  --template-file src/infrastructure/cloudformation/s3-cloudfront.yaml \
  --stack-name kuyumsmart-images \
  --parameter-overrides BucketName=kuyumsmart Environment=production \
  --parameters ParameterKey=PublicKeyPem,ParameterValue="$(cat cf_public.pem)" \
  --region eu-north-1
```

Stack outputs to copy into app config: `DistributionDomainName` → `AWS:CloudFront:DomainName`, `KeyPairId` → `AWS:CloudFront:KeyPairId`.

---

## 7. Configuration Reference

| Config key                      | Default          | Description                                            |
| ------------------------------- | ---------------- | ------------------------------------------------------ |
| `AWS:S3:ImageKeyPrefix`         | — (required)     | S3 key prefix for all image variants — per environment ([§4.1](#41-ortam-i̇zolasyonu)) |
| `AWS:S3:AiStudioKeyPrefix`      | — (required)     | S3 key prefix for every AI Studio object — per environment ([§4.1](#41-ortam-i̇zolasyonu)) |
| `AWS:S3:BucketName`             | —                | S3 bucket name                                         |
| `AWS:Region`                    | —                | AWS region, e.g. `eu-north-1`                          |
| `AWS:CloudFront:DomainName`     | —                | CloudFront domain (omit in dev for S3 fallback)        |
| `AWS:CloudFront:KeyPairId`      | —                | CloudFront public key ID                               |
| `AWS:CloudFront:PrivateKeyPem`  | —                | RSA-2048 private key PEM (secrets only — never commit) |
| `ImageOptions:MaxFileSizeBytes` | 5 MB             | Max upload size enforced in `S3ImageService`           |
| `ImageOptions:MinResolution`    | 200              | Min dimension in pixels (width and height)             |
| `ImageOptions:MaxResolution`    | 8000             | Max dimension in pixels (width and height)             |

### Local Development

Omit the `CloudFront` section entirely — `CloudFrontOptions?` binds as `null` and the service falls back to direct S3 URLs.

```json
{
  "AWS": {
    "Region": "eu-north-1",
    "S3": { "BucketName": "your-dev-bucket" }
  }
}
```

> **Do not** include the `CloudFront` key with empty strings. `[Required]` on `CloudFrontOptions` properties rejects empty strings at startup.

### Staging / Production

Secrets are set in **`src/backend/Api/.env`** (loaded by DotNetEnv; git-ignored; real OS/CI env vars override it). Nested keys use `__`:

```bash
# src/backend/Api/.env
AWS__CloudFront__DomainName=d3imt6smofqsnj.cloudfront.net
AWS__CloudFront__KeyPairId=K2SNV56JWEM848
AWS__CloudFront__PrivateKeyPem=-----BEGIN RSA PRIVATE KEY-----\n...\n-----END RSA PRIVATE KEY-----
```

In Docker / ECS, provide the same `AWS__*` keys as real environment variables (they take precedence over `.env`).

---

## 8. Frontend Rendering (NgOptimizedImage)

**Fixed variant per surface, not responsive srcset.** Each surface binds a single fixed variant — there is deliberately **no** `srcset`/`sizes`/per-DPR selection. Rationale: the backend already ships only the variant(s) each surface needs (so a client-side responsive `srcset` would have to re-inflate the response with extra signed URLs), Large is sharp on every screen incl. retina, and the payloads are small enough that per-DPR byte-tuning would not repay its complexity on this internal-admin + QR-detail catalog. Source (2048px) is never bound to a display surface — it stays reserved for AI processing, export, and downloads.

Measured over all 2 040 product images in the production bucket:

| Variant | Median | Mean | p90 | Max |
| ------- | -----: | ---: | --: | ---: |
| Small   |   1 KB | 2 KB |  3 KB |   6 KB |
| Medium  |  13 KB | 16 KB | 31 KB | 128 KB |
| Large   |  40 KB | 54 KB | 109 KB | 419 KB |
| Source  | 203 KB | 295 KB | 606 KB | 3.5 MB |

> These are the images stored **before** Large moved from 1280 px / Q90 to 1600 px / Q85. Changing the
> constants does not re-encode anything, so the bucket holds a mix. Measured with the production encoder,
> 1600 px costs 1.30× the bytes of 1280 (1440 → 1.20×, 1920 → 1.77×) while Q85 costs 0.67× of Q90 — the two
> roughly cancel, so expect new Large files near a **35 KB median and a 95 KB p90**, slightly below the old
> 1280/Q90 figures despite carrying 1.56× the pixels.

Photo content drives the spread far more than the pixel cap does — a plain band on white sits near the median, a detailed piece with texture and reflections lands near p90. Quote the median and p90 together; a single "typical" figure misleads.

Per surface:

| Surface | Variant (px) | Sent by |
| --- | --- | --- |
| Product table row thumbnail | Small (160) | list query (`MainImage.SmallUrl`) |
| Product table click-to-zoom preview | Medium (640) | list query (`MainImage.MediumUrl`) |
| Product grid card | Medium (640) | list query (`MainImage.MediumUrl`) |
| Product detail main image | Large (1600) | detail enrichment (`Images[].LargeUrl`) |
| Product detail gallery thumbnail | Small (160) | detail enrichment (`Images[].SmallUrl`) |

The list query sends `Small + Medium` ([`GetProductsQuery`](../src/backend/Application/Products/GetProducts/GetProductsQuery.cs)); detail enrichment sends `Small + Large` ([`ProductEnrichment.EnrichDetailImages`](../src/backend/Application/Products/Common/ProductEnrichment.cs)). Each surface binds one fixed variant — no responsive `srcset`.

**Pass-through loader.** The app-wide `IMAGE_LOADER` ([`app.config.ts`](../src/angular/src/app/app.config.ts)) returns `config.src` unchanged — the backend already returns the exact signed URL and the CDN has no on-the-fly resizing, so NgOptimizedImage must not rewrite it. Grid/detail images set `disableOptimizedSrcset` to opt out of automatic density-srcset generation.

**Why NgOptimizedImage at all (vs a plain `<img>`):** automatic `loading=lazy`, `priority` handling, `fill` mode, and dev-time CLS/oversize warnings.

**LCP.** Above-the-fold images are marked `priority` (eager + `fetchpriority=high`): the product grid's first row (`$index < 5`) and the product-detail main image. Everything else keeps the default `loading=lazy`.

**Preconnect.** A static `<link rel="preconnect" crossorigin>` to the CloudFront domain sits in [`index.html`](../src/angular/src/index.html), beside the font preconnects. That link both warms the DNS+TLS handshake and satisfies NgOptimizedImage's preconnect check, so no extra blocklist is needed to silence its dev warning.

The host is hardcoded there rather than read from `environment.cdnUrl` (that key no longer exists) because a preconnect only pays off if DNS+TLS start during HTML parse, in parallel with the bundle download. Injecting the link from an app initializer — which is what this used to do — runs it *after* `main.js` has downloaded, parsed and executed, by which point there is almost nothing left to overlap. The same domain serves dev and prod (dev also signs CloudFront URLs; see §6 — the committed config keeps the CloudFront section and the backend requires `PrivateKeyPem` at startup), so one static tag covers both. **⚠ Update it here if the distribution domain changes.**
