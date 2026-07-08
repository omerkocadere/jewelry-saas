# AI Studio Asset — JewelryType Snapshot

**Date:** 2026-07-07
**Status:** Approved

## Problem

`RecordAiStudioAssetEvent` (the single writer of the AI Studio like-rate analytics log) needs the jewelry
type of the asset it's recording an event for. That field lives only on `AiStudioJob`, not on
`AiStudioAsset`, so the handler falls back to `asset.Job?.JewelryType ?? <indexed AiStudioJobs lookup>`.

Eight call sites publish `AiStudioAssetEventOccurred`/`AiStudioAssetEventsOccurred`
(`CreateAiStudioJobCommand`, `CreateAiStudioEditJobCommand`, `CreateAiStudioUpscaleJobCommand`,
`DeleteAiStudioAssetCommand`, `SetAiStudioAssetFavoriteCommand`, `DownloadAiStudioAssetQuery`,
`LinkAiStudioAssetToProductCommand`, `AiStudioJobRunner`). Each one faced the same unresolved choice:
`.Include(a => a.Job)` (avoids the fallback query, but pulls ~20 unused `AiStudioJob` columns) vs. a
`.Select()` projection or no Job access at all (leaner query, but the fallback query always fires). Neither
option is clearly better, and going back and forth between them site-by-site produced inconsistent code.

## Root cause

`AiStudioAsset` already denormalizes several per-variation facts from `AiStudioJob`/the render recipe onto
itself — `SceneKeySnapshot`, `Channel`, `Tier`, `Role` — specifically so downstream consumers (audit,
reproduce/iterate, favorites, and now analytics) never need to reach back into `Job`. `JewelryType` is the
one job-level fact analytics needs that was never added to that snapshot set — not because it varies
per-variation (it doesn't; it's constant for every asset in a job, like `Channel`), but because nothing
before this analytics feature needed it off the asset. The Include-vs-Select debate is a symptom of that
gap, not a query-tuning problem.

## Design

Add `JewelryType` to `AiStudioAsset` as a fifth snapshot field, populated the same way and at the same
place as the other four.

**Changes:**

1. **`Domain/AiStudio/Studio/AiStudioAsset.cs`** — add `public JewelryType JewelryType { get; set; }`,
   grouped with `SceneKeySnapshot`/`Channel`/`Tier`/`Role` under the existing "provenance" comment block.
2. **`Infrastructure/Data/Configurations/AiStudioAssetConfiguration.cs`** — no new configuration needed
   beyond what the other enum columns on this entity already get (EF's int-backed enum default is fine;
   `Unknown = 0` is already the sentinel-safe default for this enum elsewhere in the codebase).
3. **New EF migration** — adds the `JewelryType int not null default 0` column to `AiStudioAssets`. The
   table is new in this same feature branch and not yet in any deployed database, so no backfill logic is
   needed.
4. **`Infrastructure/Services/Background/AiStudioJobRunner.cs`**, `PersistVariationsAsync` — add
   `JewelryType = job.JewelryType` to the `new AiStudioAsset { ... }` initializer, alongside the other
   snapshot assignments.
5. **`Application/AiStudio/Studio/Events/RecordAiStudioAssetEvent.cs`** — replace
   `asset.Job?.JewelryType ?? await dbContext.AiStudioJobs...` with `asset.JewelryType`. `BuildEventAsync`
   no longer performs its own DB query, so it becomes a synchronous `BuildEvent` (no `async`/`await`, no
   `cancellationToken` parameter) — the two `Handle` overloads keep `cancellationToken` for their own
   `SaveChangesAsync` calls, which is unaffected by this change.
6. **The 8 publish call sites** — none of them need to load `Job` for analytics purposes anymore.
   `CreateAiStudioEditJobCommand` and `CreateAiStudioUpscaleJobCommand` still load `Job` because their own
   business logic needs `SceneFamilyId` (and `Kind`, for Upscale) — that stays as `.Include(a => a.Job)`,
   unrelated to this change. `DeleteAiStudioAssetCommand`, `SetAiStudioAssetFavoriteCommand`,
   `DownloadAiStudioAssetQuery`, `LinkAiStudioAssetToProductCommand`, and the reproduce-path load inside
   `CreateAiStudioJobCommand` stay exactly as they are today (no `Job` access at all) — this was already
   the leanest shape for them; the fallback query they were "missing" no longer exists to fall back to.

## Data flow

Render/Edit/Upscale job runs → `AiStudioJobRunner` persists each `AiStudioAsset` with `JewelryType` copied
from the owning job at creation time → every later analytics event for that asset reads the snapshot
directly, with zero additional queries, regardless of which of the 8 sites publishes it.

## Error handling

No new failure modes. The column is a plain non-nullable int-backed enum with a zero-value default
(`Unknown`), consistent with `AiStudioJob.JewelryType`'s own default — a row can never end up in an
invalid/undefined state.

## Testing

No backend test project in this repo (project convention: compiles-clean + lints-clean is the bar). Verify
via `dotnet build src/backend/Api`, then a manual smoke pass: produce one render job, confirm the persisted
`AiStudioAsset.JewelryType` matches the job's, and confirm the corresponding `AiStudioAssetEvent` row
carries the same value with no `AiStudioJobs` query showing up for it.

## Out of scope

- Denormalizing anything else from `Job` onto `Asset` beyond `JewelryType` — no other analytics-needed
  field has this gap today.
- Revisiting whether the 8 `NotifyAsync`/`NotifyManyAsync` call sites should move to a marker-interface +
  pipeline-behavior architecture instead of being hand-wired — raised earlier in review, explicitly deferred
  by the user to a separate, later discussion.
- The `CreditSource`/`CreditTransactionType` enum pair reviewed alongside this — confirmed not duplicative
  (`CreditTransactionType` has two ledger-only values, `Consumption` and `Expiry`, with no `CreditSource`
  equivalent) and left unchanged.
