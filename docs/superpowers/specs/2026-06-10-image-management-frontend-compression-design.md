# Image Management & Frontend Pre-Processing — Design Spec

**Date:** 2026-06-10  
**Status:** Approved  
**Author:** AI + omerkocadere

---

## Context

Product images are currently uploaded at full size (up to 5 MB JPEG/PNG) to the backend, which then runs a full ImageSharp pipeline (validate → EXIF orient → metadata strip → 4 variants → S3). There is no dedicated reference document for this pipeline; it is only briefly mentioned in PROJECT-PLAN-REFERENCE.md. A separate CLOUDFRONT-SIGNED-URLS.md exists for the CDN layer.

Two goals:

1. **Consolidate documentation** — create a single IMAGE-MANAGEMENT.md (pipeline + CloudFront), delete the separate CloudFront doc.
2. **Move pre-processing to the frontend** — compress images in the browser before upload to reduce upload bandwidth (~75–80% smaller files) and reduce backend ImageSharp workload on large originals.

---

## Design

### 1. Frontend Pre-Processing

**Library:** `browser-image-compression` (npm, ~30 KB gzip, minimal transitive deps — currently pulls in `uzip`)

**Compression settings:**

```typescript
{
  maxWidthOrHeight: 2000,   // caps source resolution consistently
  fileType: 'image/webp',   // convert JPEG/PNG to WebP
  initialQuality: 0.90,     // Q90 everywhere (matches backend source quality)
  useWebWorker: true,       // non-blocking — UI stays responsive
}
```

**Integration point:** `product-image-upload.ts` — `onFileSelect()` method becomes async. After passing existing validation (size ≤5 MB, format, count ≤5), each `File` is compressed before being stored in the `images()` signal. Compressed `File` objects (WebP) replace originals everywhere they were used. Preview URLs are created from compressed files.

**UX:** Silent processing — existing upload spinner covers any compression delay. No size-before/after display.

**Remove:** `src/angular/src/app/services/image.utils.ts` — the existing base64-based `compressImage()` function is unused and replaced by this approach.

---

### 2. Backend Source Variant Change (`S3ImageService.cs`)

**Current `EncodeSourceAsync`:** Saves the decoded image at full original resolution, Q95 WebP.

**New `EncodeSourceAsync`:** Caps source at 2000 px (longest side), Q90 WebP — consistent with frontend output quality.

```csharp
private async Task<MemoryStream> EncodeSourceAsync(Image image)
{
    using var clone = image.Clone(_ => { });
    if (Math.Max(clone.Width, clone.Height) > 2000)
    {
        clone.Mutate(x => x.Resize(new ResizeOptions
        {
            Size = new(2000, 2000),
            Mode = ResizeMode.Max,
        }));
    }
    var ms = new MemoryStream();
    await clone.SaveAsWebpAsync(ms, new WebpEncoder
    {
        Quality = 90,
        FileFormat = WebpFileFormatType.Lossy,
    });
    ms.Position = 0;
    return ms;
}
```

**Why this is safe:**

- All upstream security steps are unchanged: magic byte check, dimension validation (min 200 / max 8000 px), full `Image.LoadAsync`, `AutoOrient`, metadata strip — all run for every input.
- Only the quality and max-resolution of the source storage changes.
- Direct API callers (no frontend) still work correctly — large images get downscaled to 2000 px at Q90 instead of being stored at full resolution Q95.

**No `isFrontendProcessed` flag needed** — the behavior is now identical for all inputs. Frontend-processed WebP images re-encode at Q90 → Q90 (minimal generation loss). Raw JPEG uploads decode → resize to 2000 px → Q90.

---

### 3. Quality Consistency

|            | Frontend          | Backend source    | Backend variants                |
| ---------- | ----------------- | ----------------- | ------------------------------- |
| **Before** | (no processing)   | Full res, Q95     | 100/400/800 px, Q80             |
| **After**  | 2000 px, Q90 WebP | 2000 px, Q90 WebP | 100/400/800 px, Q80 (unchanged) |

Q90 at 2000 px is sufficient for:

- Screen display (large variant is 800 px)
- AI image APIs (GPT-4o / Claude Vision high-detail uses max 2048 px)
- 2× AI upscaling (2000 → 4000 px)
- Background removal and style analysis

---

### 4. Upload Size Impact

| Scenario             | Before         | After                    |
| -------------------- | -------------- | ------------------------ |
| 5 MP JPEG from phone | ~3–5 MB        | ~400–600 KB WebP Q90     |
| 12 MP JPEG from DSLR | ~5 MB (capped) | ~500–700 KB WebP Q90     |
| Already-small WebP   | ~300 KB        | ~300 KB (minimal change) |

Bandwidth reduction: **~75–85%** for typical phone/DSLR product photos.

---

### 5. Documentation Consolidation

**New:** `docs/IMAGE-MANAGEMENT.md`  
Content sections:

1. Upload Pipeline (backend: validation → EXIF → metadata strip → 4 variants → S3)
2. Frontend Pre-Processing (browser-image-compression settings, flow)
3. 4 Size Variants table (100/400/800/2000 px, quality, S3 key suffix, use cases)
4. CloudFront Signed URLs (full content from current CLOUDFRONT-SIGNED-URLS.md)
5. S3 Key Pattern
6. Deletion & Orphan Tracking
7. Configuration reference

**Delete:** `docs/CLOUDFRONT-SIGNED-URLS.md`

**Update:** `docs/PROJECT-PLAN-REFERENCE.md` — "Image Management (S3)" summary section now links to IMAGE-MANAGEMENT.md instead of CLOUDFRONT-SIGNED-URLS.md.

---

## Files to Create / Modify

| File                                                                                                     | Change                                                                                        |
| -------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------- |
| `src/angular/package.json`                                                                               | Add `browser-image-compression`                                                               |
| `src/angular/src/app/features/products/product-form-dialog/product-image-upload/product-image-upload.ts` | Async `onFileSelect`, compress files before storing                                           |
| `src/angular/src/app/services/image.utils.ts`                                                            | Delete (replaced; only reference is a comment in camera-manager.ts — update that comment too) |
| `src/backend/Infrastructure/Services/S3/S3ImageService.cs`                                               | Modify `EncodeSourceAsync`: 2000 px cap + Q90                                                 |
| `docs/IMAGE-MANAGEMENT.md`                                                                               | Create (new)                                                                                  |
| `docs/CLOUDFRONT-SIGNED-URLS.md`                                                                         | Delete                                                                                        |
| `docs/PROJECT-PLAN-REFERENCE.md`                                                                         | Update image management section reference                                                     |

---

## What Does NOT Change

- Backend validation steps (magic bytes, dimension min/max, decode, AutoOrient, metadata strip)
- Small / medium / large variant sizes (100 / 400 / 800 px) and quality (Q80)
- S3 key pattern
- CloudFront signing logic
- Parallel S3 upload + rollback on failure
- OrphanedS3Image retry tracking
- Frontend file validation (5 MB cap, format, count ≤5) — still runs BEFORE compression

---

## Verification

1. **Frontend:** Select a 5 MB JPEG → inspect network tab → confirm upload is ~400–600 KB WebP
2. **Frontend:** Select a PNG → confirm upload is WebP (check content-type)
3. **Frontend:** Upload from mobile-captured photo → confirm preview orientation is correct (EXIF handled by browser-image-compression canvas)
4. **Backend:** Confirm `_source.webp` stored at ≤2000 px
5. **Backend:** Direct API upload with 6000 px JPEG → confirm `_source.webp` is 2000 px, Q90
6. **Backend:** All 4 variants created and accessible via signed URLs
7. **Backend:** Invalid format (e.g., PDF disguised as JPEG) still rejected at magic byte check
