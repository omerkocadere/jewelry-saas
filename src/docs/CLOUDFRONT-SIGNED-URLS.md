# CloudFront Signed URL — Reference Guide

## Architecture Overview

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

---

## Why This Setup?

| Requirement                                       | How it is met                                                                                                         |
| ------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------- |
| S3 bucket must be private                         | OAC — CloudFront is the only principal that can call `s3:GetObject`                                                   |
| Images visible only to authenticated users        | Query handlers return `403` before URL enrichment for private products + anonymous callers                            |
| Signed cookies unsafe in multi-tenant context     | Cookies are domain-scoped and can bleed across tenants; per-resource signed URLs are isolated                         |
| Browser caching without re-downloading on refresh | Deterministic daily-snap `Expires` → identical URLs all day → CDN cache hits + `Cache-Control: public, max-age=86400` |
| Key rotation without redeployment                 | Rotate in AWS CloudFront + update `KeyPairId` and `PrivateKeyPem` in app config; no code change                       |

---

## Signed URL Anatomy

A URL returned by the API looks like:

```
https://d14he4o9dubw23.cloudfront.net/product-images/5/123/abc_small.jpg
    ?Expires=1743811200
    &Signature=abc123~def456-ghi789_...
    &Key-Pair-Id=K2SNV56JWEM848
```

| Parameter     | Description                                                                              |
| ------------- | ---------------------------------------------------------------------------------------- |
| `Expires`     | Unix epoch seconds of expiry (midnight UTC next day)                                     |
| `Signature`   | RSA-SHA1 signature over the canned policy, URL-safe Base64 encoded (`+→-`, `=→_`, `/→~`) |
| `Key-Pair-Id` | CloudFront public key ID — identifies which key in the KeyGroup to use for verification  |

---

## Daily Snap Strategy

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

**Trade-off:** A URL generated at 23:59:59 UTC expires in ~1 second. In practice this means a product page loaded just before midnight may show broken images for the first few seconds of the new day (before the next page refresh regenerates URLs). This is an acceptable edge case for a product catalog.

---

## Caching Chain

A complete image request goes through three independent caching layers:

```
Browser (max-age=86400)
    ↓  cache miss or first load
CloudFront Edge cache (CachingOptimized policy, default TTL 86400s)
    ↓  CDN cache miss or first origin fetch
S3 Object (raw; no Cache-Control metadata needed)
```

### Layer 1 — S3

S3 stores the raw image objects. No `Cache-Control` metadata is set on upload — CDN edge TTL is governed entirely by the cache policy.

### Layer 2 — CloudFront CDN Cache

The distribution uses the **Managed-CachingOptimized** cache policy (`658327ea-f89d-4fab-a63d-7e88639e58f6`). This policy has **Query strings: None** — CloudFront validates the signed URL parameters (`Expires`, `Signature`, `Key-Pair-Id`) at the edge, then **strips them from the cache key**. The cache key is the URL path only. This means Day 2's new `Expires`/`Signature` values hit the same CDN cache entry as Day 1 (until the edge TTL expires) — high CDN cache efficiency without per-day cache churn. Default TTL: 86400 seconds.

### Layer 3 — Browser Cache

The **ResponseHeadersPolicy** attached to the distribution sends `Cache-Control: public, max-age=86400` with `Override: true` to every viewer response. This is what eliminates 304 round-trips: the browser treats images as valid for 24 hours and never issues a conditional request. Because of daily snap, the URL itself doesn't change within the same UTC day, so the same cache entry is reused all day — zero network requests on page refresh.

> **Why 304s happened:** without `Cache-Control: max-age`, browsers only had ETag/Last-Modified to go on. They sent `If-None-Match` on every page load, CloudFront responded 304, and the browser used its cached copy anyway — correct result, unnecessary round-trip. `max-age` eliminates the round-trip entirely.

---

## Configuration Reference

All keys live under `AWS:CloudFront` in `appsettings.json` / user-secrets / environment variables.

| Key                            | Required | Description                                                          |
| ------------------------------ | -------- | -------------------------------------------------------------------- |
| `AWS:CloudFront:DomainName`    | ✓        | CloudFront distribution domain, e.g. `d14he4o9dubw23.cloudfront.net` |
| `AWS:CloudFront:KeyPairId`     | ✓        | CloudFront public key ID, e.g. `K2SNV56JWEM848`                       |
| `AWS:CloudFront:PrivateKeyPem` | ✓        | RSA-2048 private key PEM — **never commit to source control**        |

When the `CloudFront` configuration section is **absent** (null `CloudFrontOptions?`), `CloudFrontSigningService` falls back to direct S3 virtual-hosted URLs. Blank values with the section present cause a startup failure (see local development note above).

### Local development

Omit the `CloudFront` section entirely. When the section is absent, `CloudFrontOptions?` binds as `null` and `[ValidateObjectMembers]` has nothing to validate — startup succeeds.

```json
{
  "AWS": {
    "Region": "eu-north-1",
    "S3": { "BucketName": "your-dev-bucket" }
  }
}
```

> **Do not** include the `CloudFront` key with empty strings. `AwsOptions` is registered with `.ValidateDataAnnotations().ValidateOnStart()`, and `[Required]` on the nested `CloudFrontOptions` properties rejects empty strings at startup.

Image URLs resolve as `https://<bucket>.s3.<region>.amazonaws.com/<key>_small.jpg`. This requires the dev S3 bucket to have public-read access (or presigned S3 URLs). **A private OAC-protected bucket returns 403 for all S3 fallback URLs** — see [Fallback Behavior in Deployed Environments](#fallback-behavior-in-deployed-environments) below.

### Staging / Production

Use `dotnet user-secrets` locally or environment variables in deployed environments. Never set `PrivateKeyPem` in `appsettings.json`.

```bash
# dotnet user-secrets
dotnet user-secrets set "AWS:CloudFront:PrivateKeyPem" "$(cat cf_private.pem)" --project Api/Api.csproj

# Environment variables (Docker / ECS / App Service)
AWS__CloudFront__DomainName=d14he4o9dubw23.cloudfront.net
AWS__CloudFront__KeyPairId=K2SNV56JWEM848
AWS__CloudFront__PrivateKeyPem=-----BEGIN RSA PRIVATE KEY-----
...
-----END RSA PRIVATE KEY-----
```

### Fallback Behavior in Deployed Environments

> **Operational hazard:** In any environment using this CloudFormation stack, the S3 bucket has `BlockPublicAccess: true` with no public-read ACL. OAC is the only access path. If the `CloudFront` config section is absent or misconfigured in staging/production, `CloudFrontSigningService` silently falls back to direct S3 URLs that **always return 403**. The app starts without error and looks healthy — all product images are broken with no obvious log entry at startup. Always verify the CloudFront section is present and correct when deploying to non-development environments.

---

## Key Generation

Generate a dedicated RSA-2048 key pair for CloudFront. Do not reuse the application's identity signing keys.

```bash
# Generate private key
openssl genrsa -out cf_private.pem 2048

# Extract public key — this is what gets uploaded to CloudFront
openssl rsa -pubout -in cf_private.pem -out cf_public.pem

# Verify
openssl rsa -check -in cf_private.pem
```

- `cf_public.pem` → CloudFormation parameter `PublicKeyPem` (or upload manually in the CloudFront console)
- `cf_private.pem` → `AWS:CloudFront:PrivateKeyPem` in app secrets; store a backup in AWS Secrets Manager
- Delete both files from local disk after storing the private key in secrets

---

## Infrastructure (CloudFormation)

Template: `src/infrastructure/cloudformation/s3-cloudfront.yaml`

### Resources

| Resource                     | Type                                     | Purpose                                                                                     |
| ---------------------------- | ---------------------------------------- | ------------------------------------------------------------------------------------------- |
| `ImageBucket`                | `AWS::S3::Bucket`                        | Private image storage; all public access blocked                                            |
| `ImageBucketPolicy`          | `AWS::S3::BucketPolicy`                  | Grants `cloudfront.amazonaws.com` `s3:GetObject`; condition pins to this distribution's ARN |
| `OriginAccessControl`        | `AWS::CloudFront::OriginAccessControl`   | SigV4 origin signing (`always`); replaces legacy OAI                                        |
| `SigningPublicKey`           | `AWS::CloudFront::PublicKey`             | RSA-2048 public key used to verify signed URL signatures                                    |
| `SigningKeyGroup`            | `AWS::CloudFront::KeyGroup`              | Groups `SigningPublicKey`; referenced as `TrustedKeyGroups` on the distribution             |
| `ImageResponseHeadersPolicy` | `AWS::CloudFront::ResponseHeadersPolicy` | Adds `Cache-Control: public, max-age=86400` to every viewer response                        |
| `CloudFrontDistribution`     | `AWS::CloudFront::Distribution`          | The distribution: https-only, `CachingOptimized` cache policy, `TrustedKeyGroups` enforced  |

### Deploy

```bash
aws cloudformation deploy \
  --template-file src/infrastructure/cloudformation/s3-cloudfront.yaml \
  --stack-name kuyumsmart-images \
  --parameter-overrides \
      BucketName=kuyumsmart \
      Environment=production \
  --parameters ParameterKey=PublicKeyPem,ParameterValue="$(cat cf_public.pem)" \
  --region eu-north-1

# Retrieve outputs
aws cloudformation describe-stacks \
  --stack-name kuyumsmart-images \
  --query 'Stacks[0].Outputs' \
  --output table
```

> **PEM newlines**: Pass `PublicKeyPem` via `--parameters ParameterKey=...,ParameterValue=...` rather than `--parameter-overrides`, as inline `--parameter-overrides` can mangle internal newlines in multi-line PEM strings on some shells. Alternatively, store the key in AWS Secrets Manager and read it with `aws secretsmanager get-secret-value`.

Stack outputs to copy into app config: `DistributionDomainName` → `AWS:CloudFront:DomainName`, `KeyPairId` → `AWS:CloudFront:KeyPairId`.

---

## Privacy & Access Control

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

---

## Signing Algorithm

CloudFront **canned policy** signing, as specified in the [AWS documentation](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/private-content-creating-signed-url-canned-policy.html):

```
policy      = {"Statement":[{"Resource":"<url>","Condition":{"DateLessThan":{"AWS:EpochTime":<epoch>}}}]}
signature   = RSASSA-PKCS1-v1_5-SHA1( UTF8(policy) )
urlSafeSig  = Base64(signature).replace('+','-').replace('=','_').replace('/','~')
signedUrl   = <url>?Expires=<epoch>&Signature=<urlSafeSig>&Key-Pair-Id=<keyPairId>
```

SHA-1 is **required** by the CloudFront canned policy specification — it is not a choice. Its use here is for URL signature authentication only, not for data integrity.

The implementation uses .NET's `RSA.SignData(data, HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1)`. No AWS SDK package is needed.

Policy inputs (`imageKey`, `url`) are validated against characters that would break the hand-built JSON string (`"`, `\`, control characters) — matching the validation added in the AWS SDK's 2025 JSON injection vulnerability fix (`AmazonCloudFrontUrlSigner.ValidatePolicyInput`).

---

## `CloudFrontSigningService` Internals

- **Singleton**: registered as `AddSingleton<ICloudFrontSigningService, CloudFrontSigningService>()`. The RSA key is imported once at startup via `RSA.ImportFromPem` — not on each request.
- **Fast-fail**: a malformed PEM string throws `CryptographicException` during DI container initialization, not on the first request. This prevents silent misconfiguration in production.
- **No captive dependency**: the service does not inject `IS3ImageService` (which is Scoped). The S3 fallback URLs are computed inline from `IOptions<AwsOptions>`.
- **Co-null invariant**: `_rsa` and `_cfOptions` are always assigned together in the constructor. Both are null (dev fallback) or both are non-null (production mode).

---

## Cache Invalidation

Because of daily snap, all users on a given day share identical signed URLs for a given image. A cache invalidation therefore invalidates for all users at once:

```bash
# Invalidate all images
aws cloudfront create-invalidation \
  --distribution-id <DistributionId> \
  --paths "/*"

# Invalidate images for a specific product (after image replacement)
aws cloudfront create-invalidation \
  --distribution-id <DistributionId> \
  --paths "/<imageKey>_small.jpg" "/<imageKey>_medium.jpg" \
          "/<imageKey>_large.jpg" "/<imageKey>_original.jpg"
```

Note: invalidating a signed URL path invalidates all signatures for that path, not just one user's URL.

---

## Future Considerations

### Key Rotation

To rotate the signing key without downtime: add the new public key to the existing `KeyGroup` (CloudFront allows multiple keys per group), update `PrivateKeyPem` and `KeyPairId` in app config, then remove the old key from the group. No redeployment needed.

### Custom Domain with TLS

Attach an `AWS::CloudFront::Distribution` `Aliases` entry + an `ACM` certificate to serve images from a custom domain (e.g. `images.kuyumsmart.com`) instead of the `*.cloudfront.net` domain.

### WAF Integration

Attach `AWS::WAFv2::WebACL` to the distribution to add rate limiting, bot protection, and geo-blocking at the CDN edge, independent of the application layer.

### CloudFront Access Logs

Enable `DistributionConfig.Logging` on the distribution to capture per-request access logs (including `Key-Pair-Id`, `Expires`) to a dedicated S3 bucket for usage analytics or security audit trails.

### Custom Signed URL Expiry per Role

The current implementation uses a fixed daily-snap expiry for all users. A future enhancement could issue shorter-lived URLs (e.g. 1-hour expiry) for unauthenticated public catalog views and full daily-snap URLs for authenticated store users.

### Multi-Region Replication

For globally distributed users, enable S3 Cross-Region Replication to replicate the image bucket to additional regions, and configure `Origins` with `OriginGroups` failover in the CloudFront distribution.

### CORS for Programmatic Image Access

The current setup serves images via standard `<img>` tags — no CORS headers are configured on S3 or the CloudFront distribution. If images need to be accessed programmatically (e.g. `<canvas>` for color extraction, `fetch()` for image processing, WebGL textures), add a `CorsConfiguration` to the S3 bucket and mirror the `Access-Control-Allow-Origin` header in a custom ResponseHeadersPolicy. Standard `<img>` tag loading is unaffected by CORS.

### Cache-Control: public vs private

Both S3 object metadata and the CloudFront ResponseHeadersPolicy send `Cache-Control: public`. This allows intermediate proxies (corporate networks, ISPs) to cache image responses. For products marked `IsPublic=false`, the image URL requires a valid signature from the API — it is never guessable — but once issued, a cached copy in a proxy could be served to other users on the same network until `max-age` expires. If stricter isolation is required, change to `Cache-Control: private` for private products. Note this only affects intermediate caches; CloudFront's edge caching is governed by its own CachePolicy (independent of viewer-side `Cache-Control` directives).
