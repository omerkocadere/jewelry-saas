# Consolidate DisplayName/IsDeleted pairs into a shared UserDisplay record

**Date:** 2026-08-11
**Status:** Approved

## Context

Several InventoryStocks and Transfers DTOs report a resolved user name alongside a
soft-delete flag: `ParticipantSummaryDto.DisplayName`/`IsDeleted`,
`InventoryStockReportDto.DisplayName`/`CreatedByIsDeleted`,
`InventoryProductDto`/`QrScanItemDto.ScannedByUserName`/`ScannedByUserIsDeleted`, and
`TransferRequestSummaryDto`/`TransferRequestDetailDto.RequestedByFullName`/`RequestedByIsDeleted`
+ `ReviewedByFullName`/`ReviewedByIsDeleted`. The backend logic behind all of them is already
centralized in `UserNameLookup` (`Application/Common/UserNames/UserNameExtensions.cs`), but each
DTO re-declares the same two-field shape as flat scalar properties, with inconsistent names
(`IsDeleted` vs `CreatedByIsDeleted` vs `ScannedByUserIsDeleted`).

`IAuditUserNames` (`CreatedBy`/`LastModifiedBy` on product DTOs) has the same shape and the same
duplication, but a much larger set of consumers (many more DTOs, many more Angular templates). It
is out of scope here — `Enrich<T>` already gives it one central fill point, and folding it into
this pass would multiply the blast radius for no added benefit. It's a candidate for the same
treatment as a separate follow-up.

## Goal

Replace each `DisplayName`/`*IsDeleted` pair in the InventoryStocks and Transfers DTOs with a
single nested `UserDisplay` value, cutting the duplicated shape down to one type while preserving
the exact nullability each field has today (a field that can be `null`/absent stays nullable as
`UserDisplay?`; a field that always resolves to `""` when unknown stays non-null `UserDisplay`
with an empty `DisplayName`). No behavior changes — this is a shape change only.

## New type

`Application/Common/UserNames/UserDisplay.cs`:

```csharp
public sealed record UserDisplay(string DisplayName, bool IsDeleted);
```

Public, since it crosses into DTOs the API serializes.

## Backend changes

**`UserNameExtensions.cs`** — `UserNameLookup.Get(int? id)` changes its return type from
`(string? Name, bool IsDeleted)` to `UserDisplay` directly (`DisplayName` defaults to `""` when
the id resolves to nothing), since that tuple only exists to be turned into this record anyway.
Add `UserNameLookup.GetOrNull(int? id)`, returning `UserDisplay?` — `null` when `id` is `null`,
otherwise the same as `Get`. Callers that need the nullable variant (`ScannedBy`, `ReviewedBy`)
use it directly instead of null-coalescing after the fact.

**`ParticipantSummaryDto.cs`** — `DisplayName`/`IsDeleted` become `User: UserDisplay` (non-null,
defaults to `new(string.Empty, false)`). `ParticipantEnrichment.WithNames` fills it with
`names.Get(p.UserId)` in one assignment instead of two.

**`InventoryStockReportDto.cs`** — `DisplayName`/`CreatedByIsDeleted` become `Creator: UserDisplay?`
(non-null today only when `creatorJoined`; the existing `""`/`false` "not joined" case becomes
`null`, which is the more direct way to say "no creator to show" than an empty name string).
`GetInventoryScanReportQuery.cs` fills it with `creatorJoined ? names.Get(dto.CreatedBy) : null`.

**`InventoryProductDto.cs` / `QrScanItemDto.cs`** — `ScannedByUserName`/`ScannedByUserIsDeleted`
become `ScannedBy: UserDisplay?` (null for Missing rows, matching today's null name).
`GetInventoryScanProductsQuery.cs` fills it with `names.GetOrNull(item.ScannedByUserId)`.
`GetQrScanLiveQuery.cs`'s recent-items projection and `RegisterQrScanItemCommand.cs`'s SSE
constructor both build a `UserDisplay` (or `null`) directly instead of two positional args.
`JoinQrScanCommand.cs`'s `ParticipantSummaryDto` construction passes
`new UserDisplay(displayName, false)` for `User`.

**`TransferRequestSummaryDto.cs` / `TransferRequestDetailDto.cs`** — `RequestedByFullName`/
`RequestedByIsDeleted` become `RequestedBy: UserDisplay` (non-null, matching today's `?? string.Empty`
convention). `ReviewedByFullName`/`ReviewedByIsDeleted` become `ReviewedBy: UserDisplay?` (matching
today's nullable name — null means "not yet reviewed"). `GetTransferRequestsQuery.cs` and
`GetTransferRequestDetailQuery.cs` fill both via `names.Get`/`names.GetOrNull`.

## Frontend changes

Regenerate the Orval client after the backend change (`npm run api`, backend listening) — the
five generated models pick up the new nested shape automatically; nothing there is hand-edited.

Update the binding in each of the 5 template/component files that reads one of these flat fields
today, switching to the nested path (e.g. `report.displayName` → `report.creator?.displayName ?? ''`):

- `features/inventory/inventory-scan-list/inventory-scan-list.html`
- `features/inventory/inventory-scan-report/inventory-scan-report.html`
- `features/inventory/qr-scan/qr-scan.html` and `qr-scan.ts`
- `features/transfers/transfer-list/transfer-list.html`
- `features/transfers/transfer-detail-dialog/transfer-detail-dialog.html`

`app-user-name`'s own `[name]`/`[deleted]` inputs are unaffected — only what callers pass into them
changes.

## Testing

- `dotnet build src/backend/Api` — zero errors across the full project graph.
- `dotnet test src/backend/Tests` — existing suite green, no new tests required (shape change, no
  new behavior).
- `cd src/angular && npm run lint && npm run build` — no new warnings, prod build succeeds.
- Grep for any remaining reference to the old flat property names after the rename, to catch a
  missed call site the compiler wouldn't flag (e.g. a `[FromForm]`/JSON-only reference).
