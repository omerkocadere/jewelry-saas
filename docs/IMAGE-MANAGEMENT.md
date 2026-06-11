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

---

## 2. Frontend Pre-Processing

`ProductImageUpload` compresses each selected file in the browser using [`browser-image-compression`](https://www.npmjs.com/package/browser-image-compression) (~30 KB gzip, minimal transitive dependencies — currently `uzip`) before the upload request is sent.

```typescript
imageCompression(file, {
  maxSizeMB: 5, // hard ceiling matching backend validation
  maxWidthOrHeight: 2000, // caps longest side — matches backend source variant cap
  fileType: "image/webp", // converts JPEG/PNG to WebP
  initialQuality: 0.9, // Q90 — matches backend source variant quality
  useWebWorker: true, // runs in a WebWorker; UI stays responsive
});
```

The compressed file is used only if it is smaller than the original (`compressed.size < file.size`). If compression produces a larger result or throws, the original file is used as a silent fallback.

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

| Variant | Size (longest side) | Quality        | S3 key suffix  | Primary use                   |
| ------- | ------------------- | -------------- | -------------- | ----------------------------- |
| Small   | 100 px              | WebP lossy Q80 | `_small.webp`  | Thumbnails, grid lists        |
| Medium  | 400 px              | WebP lossy Q80 | `_medium.webp` | Product cards                 |
| Large   | 800 px              | WebP lossy Q80 | `_large.webp`  | Product detail view           |
| Source  | 2000 px (max)       | WebP lossy Q90 | `_source.webp` | AI APIs, upscaling, downloads |

All variants preserve aspect ratio (`ResizeMode.Max` — no cropping, no padding). A 1000×600 image resized to max 100px → 100×60, not 100×100.

**Why 2000px source:**

- GPT-4o / Claude Vision high-detail mode uses at most ~2048px — 2000px captures all available detail.
- 2× AI upscaling (2000 → 4000px) is sufficient for print-quality output.
- Storing the original full resolution (e.g. 6000px DSLR raw) wastes S3 space and AI API costs with no quality benefit.

---

## 4. S3 Key Pattern

```
{prefix}/{tenantId}/{productId}/{imageId}_{size}.webp

Example: product-images/5/123/a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6_small.webp
```

| Segment     | Source                                                            |
| ----------- | ----------------------------------------------------------------- |
| `prefix`    | `AWS:S3:ImageKeyPrefix` config (default: `product-images`)        |
| `tenantId`  | Integer tenant ID                                                 |
| `productId` | Integer product ID                                                |
| `imageId`   | `Guid.NewGuid().ToString("N")` — 32-char lowercase hex, no dashes |
| `size`      | `small` \| `medium` \| `large` \| `source`                        |

`UploadProductImageAsync` returns the key prefix (without `_{size}.webp`) which is stored in `ProductImage.ImageKey`. All URL generation appends the size suffix.

---

## 5. Deletion & Orphan Tracking

`DeleteProductImagesAsync` sends one `DeleteObjects` call per chunk of 250 image keys (AWS hard limit: 1000 objects per call; 250 keys × 4 variants = 1000 objects exactly).

**Rollback on upload failure:** If any S3 upload fails, `DeleteProductImagesAsync` is called immediately for the partially-uploaded key. If the rollback itself fails (network), the orphaned key is logged and tracked in `OrphanedS3Image` for a background retry sweep (`ImageCleanupOrchestrator`).

**Permanent product deletion:** Hard delete + S3 cleanup via `ImageCleanupOrchestrator`. DB transaction commits first — ensures data consistency if S3 deletion fails transiently.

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
- `cf_private.pem` → `AWS:CloudFront:PrivateKeyPem` in secrets; backup in AWS Secrets Manager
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
| `AWS:S3:ImageKeyPrefix`         | `product-images` | S3 key prefix for all image variants                   |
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

```bash
dotnet user-secrets set "AWS:CloudFront:PrivateKeyPem" "$(cat cf_private.pem)" --project Api/Api.csproj

# Environment variables (Docker / ECS)
AWS__CloudFront__DomainName=d3imt6smofqsnj.cloudfront.net
AWS__CloudFront__KeyPairId=K2SNV56JWEM848
AWS__CloudFront__PrivateKeyPem=-----BEGIN RSA PRIVATE KEY-----
...
-----END RSA PRIVATE KEY-----
```
