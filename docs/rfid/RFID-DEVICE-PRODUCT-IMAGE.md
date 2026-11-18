# RFID Terminal — Product Image Integration Brief

**Audience:** the coding agent (or developer) working on the Android RFID handheld app.
**Your job:** show the product photo when a tag is read.

## 0. Host — read this first

The image endpoint lives on the **main KuyumSmart API**, *not* on the RFID API.

| | Base URL |
| --- | --- |
| **Production** | `https://app.kuyumsmart.com.tr` |
| RFID API (stored-procedure service) | `https://rfid.kuyumsmart.com.tr` — **does not serve this endpoint** |

So the full production URL is:

```
https://app.kuyumsmart.com.tr/api/Products/image/{shortCode}?size=medium
```

You will need **two base URLs** in the app: the existing RFID one for the stored-procedure calls, and this one for images. Keep them as separate constants — they are separate services.

Do not send this request to `rfid.kuyumsmart.com.tr`; there is no `Products` controller there. Routing it through that host would also require a backend allowlist change (the main API's `AllowedHosts` accepts only `app.kuyumsmart.com.tr` and `kuyumsmart.com.tr`, and rejects any other `Host` header with 400).

**Deployment status:** the stored-procedure change (§2.1) is already applied to the production database. The API endpoint itself is **not deployed yet** — it is built, tested and verified locally, but still awaiting commit and release. Confirm with the backend team that it is live before you wire the UI to production; until then point your build at a staging/local instance.

---

## 1. What you are getting

When the operator reads an RFID tag you have an **EPC**. You need a picture. This brief tells you how to get from one to the other.

The chain is three steps, and you already do step 1 today:

```
1. Scan session opens   →  RFID_GetProductSnapshot returns the store's product list
                           (this list NOW ALSO CONTAINS ShortCode — that's the new part)

2. Operator reads a tag →  you have an EPC → look it up in that list → ShortCode

3. Load the image       →  GET /api/Products/image/{shortCode}?size=medium
```

There is **no new SQL call**, **no login** and **no URL building**: one HTTP GET with a value you already downloaded,
carrying the device key header (§3).

---

## 2. What changed on the server

### 2.1 `RFID_GetProductSnapshot` — second result set gained columns

The SP signature (name and parameters) is **unchanged**. The second result set now returns:

| Column        | Type               | Note                                                        |
| ------------- | ------------------ | ----------------------------------------------------------- |
| `Code`        | `nvarchar(20)`     | product code / SKU                                           |
| `ProductId`   | `int`              |                                                              |
| `EPC`         | `char(24)`         | matches the tag you read                                     |
| `GrossWeight` | `decimal(9,2)`     | **added** — `0` when unset                                   |
| `NetWeight`   | `decimal(9,2)`     | `0` when unset                                               |
| `IsInStock`   | `bit`              | always `1` (the snapshot holds only Active products)         |
| `ShortCode`   | `nvarchar(50)`     | **added** — the key for the image endpoint; nullable         |
| `Purity`      | `int`              | **added** — karat, e.g. `22`                                 |
| `CategoryName`| `nvarchar`         | **added** — frozen at scan-open, survives a category rename  |
| `StoreName`   | `nvarchar`         | **added** — frozen at scan-open                              |

Every value is read off the snapshot row, so it reflects the product **as it was when the scan opened** — a later edit or rename cannot change what the operator is counting.

**Column names are the contract; order is not.** The device maps by name, so columns may be added or reordered freely — but renaming one breaks the device silently, because the field simply arrives empty rather than erroring.

`ShortCode` is nullable: treat `null` as "no image — show a placeholder". (It is populated for 100% of rows in both the test and production databases today, so this path should not occur in practice — but code for it anyway.)

### 2.2 New endpoint

```
GET https://app.kuyumsmart.com.tr/api/Products/image/{shortCode}?size=medium
```

No user session: no `Authorization` header, no cookie. It does require the `X-Device-Key` header (§3) — the one
fleet-wide secret in `DeviceAuthOptions` (`DeviceAuth__Key` on the server) — and answers 401 without it.

**Not built: per-tenant device keys.** The key is one secret for the whole fleet, so it authenticates "an RFID
handheld", not "a handheld of tenant X"; with a decoded ShortCode it reaches any tenant's product photo. The fix is a
key per tenant, with the server checking that the code's tenant is the key's — which needs the separate RFID app to
carry its tenant's key, so it is not built here.

---

## 3. Endpoint contract

### Request

| Part        | Value                                                                        |
| ----------- | ---------------------------------------------------------------------------- |
| Method      | `GET`                                                                        |
| Path        | `/api/Products/image/{shortCode}` — `shortCode` from the snapshot, max 50 chars |
| `size`      | `small` \| `medium` \| `large`. **Optional**, defaults to `medium`. **Case-insensitive**, surrounding whitespace is trimmed. |
| `X-Device-Key` | **Required.** The shared device secret — get the value from the backend team. Without it the request is rejected with 401. |
| `Accept-Language` | Optional. Send `tr-TR` to get error messages in Turkish. |

Sizes are longest-side caps, aspect ratio preserved:

| `size`   | Longest side | Median | p90 | Use for                     |
| -------- | ------------ | -----: | --: | --------------------------- |
| `small`  | 160 px       |   1 KB |  3 KB | list rows                 |
| `medium` | 640 px       |  13 KB | 31 KB | small previews            |
| `large`  | 1600 px      |  35 KB |  95 KB | **use this** — full-screen product photo |

**Use `large` on the handheld, not `medium`.** The cap applies to the longest side, so a portrait photo at `medium` is only ~360–480 px wide — on a 1080-wide panel that is a 2–3× upscale and visibly soft. `large` gives ~900–1200 px, near 1:1.

Sizes measured across all 2 040 production images. Photo content drives the spread more than the pixel cap, so plan for p90 rather than the median. Note the bucket is mixed: images uploaded before `large` moved from 1280 px to 1600 px are still 1280 (median 40 KB, p90 109 KB) — nothing was re-encoded.

### Responses

| Status | Meaning | What you should do |
| ------ | ------- | ------------------ |
| **302** | Success. `Location` header holds a signed CloudFront URL for the image (WebP). | Follow the redirect — every standard HTTP client does this automatically. |
| **401** | `code: Device.Auth.InvalidKey`. The `X-Device-Key` header is missing or wrong. | Fix the header. This is a build/config problem, not a per-product one. |
| **404** | `code: Product.Image.NotFound`. Either the short code is not valid, or the product has no photo. | Show the placeholder. Do not retry. |
| **400** | `code: Product.Image.SizeInvalid`. You sent a `size` that is not small/medium/large. | Bug in your code — fix the caller. Do not retry. |
| **429** | Rate limit exceeded. | Back off; see §6. |

Error bodies are RFC 9457 problem+json:

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Not Found",
  "status": 404,
  "detail": "Verilen kısa kod için görsel bulunamadı.",
  "code": "Product.Image.NotFound",
  "traceId": "00-6440f37f...-01"
}
```

Branch on the **`code`** field, never on `detail` — `detail` is localized and will change with `Accept-Language`.

### A real, verified example

```
GET https://app.kuyumsmart.com.tr/api/Products/image/pnynd?size=medium

HTTP/1.1 302 Found
Location: https://d3imt6smofqsnj.cloudfront.net/product-images/1/1/
          d190adbd238b421294527b6a1a2d6329_medium.webp
          ?Expires=1785110400&Signature=jmO4FT...&Key-Pair-Id=K2SNV56JWEM848

→ following it downloads 11,374 bytes of WebP (RIFF….WEBP)
```

---

## 4. Android integration

Image loaders follow redirects out of the box. This is the whole feature.

Keep the image host as its own constant — it is a different service from the RFID API:

```kotlin
object ApiDefaults {
    const val RFID_BASE  = "https://rfid.kuyumsmart.com.tr"   // stored-procedure service (existing)
    const val IMAGE_BASE = "https://app.kuyumsmart.com.tr"    // main KuyumSmart API — images
}
```

```kotlin
// Glide
Glide.with(context)
    .load("${ApiDefaults.IMAGE_BASE}/api/Products/image/$shortCode?size=medium")
    .placeholder(R.drawable.ic_product_placeholder)
    .error(R.drawable.ic_product_placeholder)   // covers 404 / no photo
    .into(imageView)
```

```kotlin
// Coil
imageView.load("${ApiDefaults.IMAGE_BASE}/api/Products/image/$shortCode?size=medium") {
    placeholder(R.drawable.ic_product_placeholder)
    error(R.drawable.ic_product_placeholder)
}
```

### Mapping the tag to the short code

Build the map once when the snapshot is downloaded, then it is a hash lookup per tag:

```kotlin
// after RFID_GetProductSnapshot, result set 2
data class SnapshotItem(
    val code: String,
    val productId: Int,
    val epc: String,
    val netWeight: BigDecimal,
    val isInStock: Boolean,
    val shortCode: String?,   // NEW — nullable
)

private val byEpc: Map<String, SnapshotItem> = snapshot.associateBy { it.epc }

fun imageUrlFor(epc: String, size: String = "medium"): String? =
    byEpc[epc]?.shortCode?.let { "${ApiDefaults.IMAGE_BASE}/api/Products/image/$it?size=$size" }
// null → the tag isn't in this store's baseline, or the product has no short code → placeholder
```

**Do not derive the ShortCode from the EPC yourself.** It is not computable from the EPC — it comes from the snapshot, and only from the snapshot.

---

## 5. Caching

The signed URL is deliberately **stable for the whole UTC day** (the signature expires at midnight UTC and is identical for every request made that day). That means:

- Glide/Coil's default disk cache works correctly — same product, same URL, no re-download.
- The CDN edge caches it too, so a second device in the same store gets it fast.
- **Do not** add cache-busting query parameters. That defeats both caches and burns your rate-limit budget.

A tag re-read of an item already shown should cost **zero** network requests.

---

## 6. Rate limits

Two limiters apply, both **per IP** — and every terminal in a store shares one NAT'd public IP:

| Limiter | Limit |
| ------- | ----- |
| Endpoint-specific | 240 requests / minute |
| Global baseline   | 300 requests / minute |

240/min was chosen so several terminals counting stock at once stay comfortably inside it. Both budgets refill continuously rather than resetting on the minute: a full budget absorbs a burst, then one more request is admitted every 0.25 s. On a **429**, the response carries a `Retry-After` header in seconds — normally `1` — honour it, and do not hammer.

The single most effective way to stay under the limit is §5: cache, and only request an image you are actually about to display. Do **not** prefetch the whole snapshot's images at session start.

---

## 7. Things not to do

- **Do not put the EPC in the URL.** `/api/Products/image/{epc}` returns 404. Only ShortCode is accepted. This is deliberate — EPCs are sequential and guessable, so an EPC-addressed endpoint would let anyone holding the device key enumerate every store's catalog photos. A ShortCode is not guessed by walking numbers; it is obfuscation, not a secret (see §2.2 for what the key does not cover).
- **Do not construct CloudFront URLs yourself.** They are signed and rotate daily; a hand-built URL will be rejected by the CDN.
- **Do not send `?size=source`.** It is rejected with 400 by design — that variant is the 2048px archival master and is not served to clients.
- **Do not send numeric sizes** (`?size=0`, `?size=2`). Names only; numbers return 400.
- **Do not disable redirect following.** The 302 is the mechanism, not an error.
- **Do not cache a 404 forever.** A product photographed later will start returning 302; a short negative-cache TTL (minutes) is fine, permanent is not.

---

## 8. Test values

These pairs come from the **KuyumSmartTest** database (tenant 1) and were verified end to end against a local API. Production has different products, so use them only against a test instance — for production, take a ShortCode from a live snapshot instead.

| EPC (as read from tag)     | ShortCode | Expected |
| -------------------------- | --------- | -------- |
| `4B5350000100000000000001` | `pnynd`   | 302 → WebP |
| `4B5350000100000000000002` | `wv6nj`   | 302 → WebP |
| `4B5350000100000000000003` | `dqr2g`   | 302 → WebP |
| `4B5350000100000000000004` | `643vb`   | 302 → WebP |

Negative cases worth asserting:

```
/api/Products/image/zzINVALIDzz          → 404  Product.Image.NotFound
/api/Products/image/pnynd?size=source    → 400  Product.Image.SizeInvalid
/api/Products/image/pnynd?size=99        → 400  Product.Image.SizeInvalid
/api/Products/image/pnynd?size=MeDiUm    → 302  (casing is fine)
```

For reference, the EPC layout is `4B535` + tenantId (5 digits) + `0000` + productId (10 digits) = 24 chars. You need this only to recognise your own tags — **not** to build image URLs.

---

## 9. Definition of done

- [ ] Snapshot parser reads the trailing `ShortCode` column and tolerates `null`
- [ ] Tag read → EPC → ShortCode lookup → image request, one request per displayed item
- [ ] Placeholder shown for: unknown EPC, null ShortCode, and 404
- [ ] Redirects followed; images render (they are WebP)
- [ ] Re-reading an already-shown tag makes no network call (cache verified)
- [ ] 429 honours `Retry-After`
- [ ] No hand-built CDN URLs anywhere in the code

---

Server-side detail, rationale, and the ShortCode-vs-EPC security reasoning: [INVENTORY-SCAN.md](INVENTORY-SCAN.md) § "Product photo on the device".
