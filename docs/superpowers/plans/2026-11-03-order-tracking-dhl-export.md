# Order Tracking — DHL Export Import Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The tenant uploads DHL's "Gönderi Takip Raporu" `.xls`; each parcel ties itself to its order (ikas by number,
WhatsApp by name + city + amount), writes DHL's state onto the order, and every parcel that cannot tie waits on a
"Kargolar" page where a person ties it with suggestions.

**Architecture:** A tenant row per DHL parcel (`DhlParcel`, keyed by tracking number) and per upload (`DhlUpload`);
`TrackedOrder` gains a reference to its parcel (`DhlParcelId`), DHL's step and sentence, and `RemainingCollection`.
Parsing is a pure function from the sheet to `DhlParcelData`; matching is a pure function over in-memory candidates;
one `ITenantScoped` command does the import inline (1,800 rows). The parcel reference is itself the lock that keeps
ikas and the "Kargo bilgisi" dialog off DHL's data.

**Tech Stack:** .NET 10 / C# 14, EF Core (SQL Server), MediatR via the repo's `ICommand`/`IQuery`, FluentValidation,
ExcelDataReader 3.9.0 (new), xUnit v2 + Testcontainers; Angular 22 (zoneless, Signal Forms, PrimeNG 22, Transloco,
Vitest), Orval.

**Spec:** `docs/superpowers/specs/2026-11-03-order-tracking-dhl-export-design.md` (read it; this plan argues from it).
DHL facts: `docs/order-tracking/DHL-API.md`. Repo rules: `.claude/CLAUDE.md`, `.claude/rules/backend.md`,
`.claude/rules/frontend.md`.

## Global Constraints

- Cutoff: rows with `GONDERI TARIHI` **on or before 2026-11-03** are never processed (Production); **2026-10-15** in
  `appsettings.Development.json` and `appsettings.Staging.json`. Server config only, never from the client.
- Never touch the PROD database. Local runs write `KuyumSmartTest`; check the log for `Hosting environment: Development`
  before any request. Migrations reach PROD only through `Manage-KuyumSmart.ps1`.
- Tenant from claims only (`ITenantScoped`); new tables are `ITenantEntity` with `(TenantId, …)` key pairs.
- Module `TenantModules.OrderTracking`; staff endpoints `AnyTenantRolePolicy`, the switch `TenantAdminPolicy`.
- Feature works only while `OrderTrackingSettings.DhlExportOn` is true; endpoints answer `OrderTracking.Dhl.Off`
  otherwise.
- Automatic WhatsApp match only when **exactly one** Open WhatsApp order, ordered on/before the ship day and at most
  **60** days before it, with no parcel and no tracking number, agrees on name, city and amount.
- Carrier text written on orders: `"DHL eCommerce"` (the existing `CARRIERS[0]`).
- A rule the matcher applies is also written in the Kargolar guide (same commit).
- Money `HasPrecision(18, 2)`; every new error has keys in `AppTranslations.{tr,en,de}.json`; every new UI text in
  `public/assets/i18n/{tr-TR,en-US,de-DE}.json`.
- Mobile-first: every new screen verified at 375×667.
- Never hand-edit `src/angular/src/app/core/api/`; regenerate with `npm run api` (backend on 5122 — leave 5122/4201 as
  found, see CLAUDE.md).
- Commits through a private index (CLAUDE.md "Every Claude session shares one working tree"), only when the owner has
  said to commit.

## Review Focus

1. **The same parcels uploaded again** (overlapping exports, 3–4 a day) → no second parcel row, no second tie, the
   summary counts them as "updated". Test: Task 6 `TheSameFileTwice_TiesNothingTwice_AndCountsUpdated`.
2. **An older export uploaded after a newer one** → an order already Teslim edildi / İade never moves back to
   Kargoda. Test: Task 2 `AnOlderRow_NeverMovesADeliveredParcelBack`.
3. **A file that is not DHL's report** (wrong Excel, empty sheet, a `.csv` renamed `.xls`) → plain refusal, nothing
   written. Tests: Task 3 `AWorkbookWithoutDhlHeaders_IsRefused`, `BytesThatAreNoWorkbook_AreRefused`.
4. **Another tenant's orders** with the same customer name → never tied. Test: Task 6
   `AnotherTenantsOrder_IsNeverTied`.
5. **Turkish letters in names** ("İLKNUR ŞAHİN" vs "ilknur sahin", "ISIK" vs "Işık") → the same name. Test: Task 4
   `NameKey_FoldsTurkishLetters_AndWordOrder`.

---

## File Structure

Backend (`src/backend/`):

| File | Responsibility |
| --- | --- |
| `Domain/OrderTracking/OrderEnums.cs` (modify) | `CarrierStep`, `DhlWaitReason`, event kinds 17–18 |
| `Domain/OrderTracking/DhlParcel.cs` (create) | `DhlParcelData`, `DhlParcel` entity, step rules, no-regression update |
| `Domain/OrderTracking/DhlUpload.cs` (create) | one upload's summary row |
| `Domain/OrderTracking/TrackedOrder.cs` (modify) | DHL fields, take/drop parcel, lock, conflict, `RemainingCollection`, `ExpectedDoorAmount` |
| `Domain/OrderTracking/OrderTrackingSettings.cs` (modify) | `DhlExportOn` |
| `Domain/OrderTracking/OrderTrackingErrors.cs` (modify) | `OrderTracking.Dhl.*` errors |
| `Infrastructure/Data/Configurations/{DhlParcel,DhlUpload}Configuration.cs` (create), `TrackedOrderConfiguration.cs`, `OrderTrackingSettingsConfiguration.cs` (modify) | columns, keys, CHECKs |
| `Application/Common/Options/DhlExportOptions.cs` (create) | cutoff + window |
| `Application/OrderTracking/Dhl/DhlExportFile.cs` (create) | `.xls`/`.xlsx` → `DhlParcelData` rows |
| `Application/OrderTracking/Dhl/DhlMatching.cs` (create) | name key, ikas number, candidates, auto match, suggestions |
| `Application/OrderTracking/Dhl/DhlDtos.cs` (create) | DTOs of this feature |
| `Application/OrderTracking/Dhl/{ImportDhlExport,GetDhlParcels,GetDhlParcelSuggestions,GetLastDhlUpload,TieDhlParcel,UntieDhlParcel}/` (create) | commands/queries |
| `Application/OrderTracking/Setup/SetDhlExport/` (create) | the switch |
| `Api/Endpoints/OrderTracking.cs` (modify) | endpoints |

Frontend (`src/angular/src/app/features/order-tracking/`):

| File | Responsibility |
| --- | --- |
| `dhl-labels.ts` (+spec) (create) | step labels, severities, status-filter options |
| `dhl-parcels/dhl-parcels.{ts,html}` (+spec) (create) | Kargolar page: upload, summary, waiting list |
| `dhl-parcels/dhl-match-sheet.{ts,html}` (+spec) (create) | "Başka sipariş" sheet |
| `dhl-parcels/dhl-guide.{ts,html}` (create) | the guide drawer content |
| `order-tracking.routes.ts`, `order-list/*`, `order-labels.ts`, `order-detail/*`, `order-entry/*`, `order-settings/sync-tab/*` (modify) | wiring |

---

### Task 1: Kalan tahsilat (backend)

**Files:**
- Modify: `Domain/OrderTracking/TrackedOrder.cs` (property, `Enter`/`Edit`/`ChangePayment`, new methods)
- Modify: `Application/OrderTracking/Common/TrackedOrderForm.cs` (`ITrackedOrderForm`, `TrackedOrderFormRules.Apply`)
- Modify: `Application/OrderTracking/Orders/{CreateTrackedOrder,UpdateTrackedOrder,UpdatePayment}/*`
- Modify: `Application/OrderTracking/Common/OrderTrackingDtos.cs` (detail DTO), `TrackedOrderReadModel.cs`
- Modify: `Infrastructure/Data/Configurations/TrackedOrderConfiguration.cs`
- Create: migration `RemainingCollection`
- Test: `Tests/OrderTracking/RemainingCollectionTests.cs` (domain), `Tests/OrderTracking/RemainingCollectionSqlTests.cs`

**Interfaces:**
- Produces: `TrackedOrder.RemainingCollection : decimal?`; `public decimal? ExpectedDoorAmount()`;
  `public Result SetRemainingCollection(decimal amount, DateTimeOffset now)`; `ITrackedOrderForm.RemainingCollection : decimal?`;
  `UpdateTrackedOrderPaymentCommand(int Id, OrderPaymentMethod? PaymentMethod, OrderPaymentStatus? PaymentStatus, decimal? RemainingCollection = null)`;
  `TrackedOrderDetailDto.RemainingCollection : decimal?`.

Rules: present **exactly** when `Channel == WhatsApp && PaymentMethod == BankTransfer`; switching to bank transfer
without a value stores `0`; switching away clears it; `0 ≤ value ≤ Total`. Web orders never hold it (ikas's
`MONEY_ORDER` too).

- [ ] **Step 1: Write the failing domain tests** in `RemainingCollectionTests` (build WhatsApp orders with `TrackedOrder.Enter(...)` as in `ReopenTrackedOrderTests.cs:77-91`, web with `TrackedOrder.Import`):
  - `ABankTransferOrder_StartsWithNothingLeftToCollect` → `RemainingCollection == 0m`, `ExpectedDoorAmount() == 0m`.
  - `APartTransfer_LeavesTheRemainderToCollect` → after `SetRemainingCollection(750m, Now)` on a 1.500 order: `ExpectedDoorAmount() == 750m`, one `Edited` event.
  - `CashOrCardAtTheDoor_ExpectsTheWholeTotal` (theory: `CashOnDelivery`, `CardOnDelivery`) → `ExpectedDoorAmount() == Total`, `RemainingCollection is null`.
  - `ACardPaidAhead_ExpectsNothing` → `CreditCard` gives `0m`; `Other` and `null` give `null`.
  - `LeavingBankTransfer_ClearsTheRemainder` → `ChangePayment(CashOnDelivery, …)` → `RemainingCollection is null`.
  - `ARemainderAboveTheTotal_IsRefused` → `SetRemainingCollection(Total + 1, Now).Error == OrderTrackingErrors.RemainingAboveTotal`.
  - `AWebOrder_NeverHoldsARemainder` → imported with `BankTransfer`: `RemainingCollection is null`; `SetRemainingCollection` fails with `OrderTrackingErrors.RemainingOnlyForTransfer`.
- [ ] **Step 2: Run** `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/<session> --filter "FullyQualifiedName~RemainingCollectionTests"` → FAIL (members missing).
- [ ] **Step 3: Implement** the property, the two methods, the errors
  `RemainingAboveTotal = Error.Validation("OrderTracking.Order.RemainingAboveTotal", "What is left to collect cannot exceed the order's total.")`,
  `RemainingOnlyForTransfer = Error.Conflict("OrderTracking.Order.RemainingOnlyForTransfer", "Only a WhatsApp order paid by bank transfer has an amount left to collect.")`;
  thread an optional `decimal? remainingCollection` through `Enter`, `Edit` and `ChangePayment` (null keeps / defaults per the rules above). `ExpectedDoorAmount()`: CashOnDelivery/CardOnDelivery → `Total`; BankTransfer → `RemainingCollection`; CreditCard → `0`; else `null`.
- [ ] **Step 4: Run** the filter again → PASS.
- [ ] **Step 5: Wire the commands**: `RemainingCollection` on `ITrackedOrderForm` and the payment command; validator: `>= 0`, `<= MaxMoney`, and only when `PaymentMethod == BankTransfer` (`Validation.OrderTracking.RemainingCollection.OnlyForTransfer`); detail DTO field filled in `TrackedOrderReadModel`.
- [ ] **Step 6: EF + CHECK** in `TrackedOrderConfiguration`: `Property(o => o.RemainingCollection).HasPrecision(18, 2)`, and
  ```csharp
  table.HasCheckConstraint("CK_TrackedOrders_RemainingCollection",
      $"([{nameof(TrackedOrder.Channel)}] = {(int)OrderChannel.WhatsApp} AND [{nameof(TrackedOrder.PaymentMethod)}] = {(int)OrderPaymentMethod.BankTransfer} AND [{nameof(TrackedOrder.RemainingCollection)}] IS NOT NULL AND [{nameof(TrackedOrder.RemainingCollection)}] >= 0) "
      + $"OR (NOT ([{nameof(TrackedOrder.Channel)}] = {(int)OrderChannel.WhatsApp} AND [{nameof(TrackedOrder.PaymentMethod)}] = {(int)OrderPaymentMethod.BankTransfer}) AND [{nameof(TrackedOrder.RemainingCollection)}] IS NULL)");
  ```
  (`PaymentMethod` is nullable: `NOT (… = 4)` is UNKNOWN for NULL — write the second branch as `(ISNULL([PaymentMethod], 0) <> 4 OR [Channel] <> 1)` so a null method passes.)
- [ ] **Step 7: Migration** `dotnet ef migrations add RemainingCollection …` (CLAUDE.md command); before the CHECK, `migrationBuilder.Sql("UPDATE TrackedOrders SET RemainingCollection = 0 WHERE Channel = 1 AND PaymentMethod = 4")`.
- [ ] **Step 8: SQL test** `RemainingCollectionSqlTests` (`[Collection(SqlServerCollection.Name)]`, `[RequiresDockerFact]`): `TheTable_RefusesARemainderOnACashOrder` (raw `UPDATE … SET RemainingCollection = 5` on a cash order throws `DbUpdateException`/`SqlException` naming `CK_TrackedOrders_RemainingCollection`); `UpdatePayment_ToBankTransfer_StoresZero` through `UpdateTrackedOrderPaymentCommandHandler`.
- [ ] **Step 9: Run** both classes → PASS; `dotnet build src/backend/Api` clean.
- [ ] **Step 10: Translations** for the 2 errors + 1 validation key in `AppTranslations.{tr,en,de}.json` (tr: "Kalan tahsilat sipariş tutarını geçemez.", "Kalan tahsilat sadece havale ile ödenen WhatsApp siparişinde olur.").
- [ ] **Step 11: Commit** `feat(order-tracking): a bank-transfer order holds what is left to collect at the door`.

---

### Task 2: DHL parcel on the order (domain + schema)

**Files:**
- Modify: `Domain/OrderTracking/OrderEnums.cs`
- Create: `Domain/OrderTracking/DhlParcel.cs`, `Domain/OrderTracking/DhlUpload.cs`
- Modify: `Domain/OrderTracking/TrackedOrder.cs`, `OrderTrackingErrors.cs`
- Create: `Infrastructure/Data/Configurations/DhlParcelConfiguration.cs`, `DhlUploadConfiguration.cs`
- Modify: `Infrastructure/Data/Configurations/TrackedOrderConfiguration.cs`, `Application/Common/Interfaces/IApplicationDbContext.cs`, `Infrastructure/Data/ApplicationDbContext.cs`
- Create: migration `DhlParcels`
- Test: `Tests/OrderTracking/DhlParcelTests.cs`, `Tests/OrderTracking/TrackedOrderDhlTests.cs`, `Tests/Tenancy/FailClosedFilterTests.cs` (seed)

**Interfaces:**
- Produces:
  - `public enum CarrierStep { InTransit = 1, AtBranch = 2, OutForDelivery = 3, Undelivered = 4, ComingBack = 5, Delivered = 6, Returned = 7 }`
  - `public enum DhlWaitReason { NoOrder = 1, OrderHasOtherNumber = 2, OrderHasParcel = 3 }`
  - `TrackedOrderEventKind.DhlParcelTaken = 17` (detail: `CarrierStep` name), `DhlParcelDropped = 18`
  - `public sealed record DhlParcelData(string TrackingNumber, DateOnly ShippedOn, string? Reference, string RecipientName, string City, decimal DoorAmount, string StatusText, string ShortStatus, DateOnly? DeliveredOn, DateOnly? ReturnStartedOn, DateOnly? ReturnedOn, string? Source)`
  - `DhlParcel : BaseAuditableEntity<int>, ITenantEntity` — the data's fields + `CarrierStep Step`, `DateTimeOffset SeenAt`, `DhlWaitReason? WaitReason`, `int? WaitOrderId`; `static DhlParcel From(DhlParcelData data, DateTimeOffset seenAt)`; `bool Update(DhlParcelData data, DateTimeOffset seenAt)` (true when anything but `SeenAt` changed); `void Wait(DhlWaitReason reason, int? orderId)`; `void Tied()` (clears the wait); `static CarrierStep StepOf(DhlParcelData data)`.
  - `DhlUpload : BaseAuditableEntity<int>, ITenantEntity` — `FileName` (260), `int Rows, Tied, Updated, Waiting, Skipped`, `DateOnly LastRefusedShipDay`; `static DhlUpload Record(...)` with those values.
  - `public sealed record DhlParcelState(string TrackingNumber, DateTimeOffset ShippedAt, DateTimeOffset? DeliveredAt, DateTimeOffset? ReturnedAt, CarrierStep Step, string StatusText)`
  - On `TrackedOrder`: `int? DhlParcelId`, `CarrierStep? CarrierStep`, `string? CarrierStatusText` (`CarrierStatusTextMaxLength = 100`), `DateTimeOffset? CarrierStatusAt`, `bool HoldsDhlParcel => DhlParcelId is not null`; `public Result TakeDhlParcel(int parcelId, DhlParcelState state, DateTimeOffset now)`; `public Result DropDhlParcel(DateTimeOffset now)`; `DbSet<DhlParcel> DhlParcels`, `DbSet<DhlUpload> DhlUploads`.
  - Errors: `DhlOrderHasParcel` (`OrderTracking.Dhl.OrderHasParcel`, Conflict), `DhlParcelLocked` (`OrderTracking.Dhl.ParcelLocked`, Conflict, "This parcel came from DHL's export; undo the match instead."), `DhlNoParcel` (`OrderTracking.Dhl.NoParcel`, Conflict).

`StepOf` (from `GONDERI DURUM ACIKLAMA`, folded; falls back to `GONDERI KISA ACIKLAMA`; unknown → `InTransit`, sentence kept as DHL wrote it):

| Sentence / short word | Step |
| --- | --- |
| Teslim Edildi / Teslim | Delivered |
| Geri Geliyor / İade, with `ReturnedOn` | Returned |
| Geri Geliyor / İade, without | ComingBack |
| Teslim Edilemedi / Devir | Undelivered |
| Alıcı Adresine Yönlendirildi / Kuryede | OutForDelivery |
| Varış Birimine Ulaştı / Şubede | AtBranch |
| Transfer Aşamasında / Yolda | InTransit |

`TakeDhlParcel`: fails `DhlOrderHasParcel` when `DhlParcelId` is another parcel; sets `DhlParcelId`, `Carrier = "DHL eCommerce"`, number, the three days, `TrackingLink = null`, step, sentence; `CarrierStatusAt = now` only when step or sentence changed; status — Cancelled stays Cancelled, otherwise `StatusOf(Parcel())`; records `DhlParcelTaken` when the step changed (first take included); `RefreshSearchKey()`; never `MarkByHand`. `DropDhlParcel`: fails `DhlNoParcel` without one; clears the reference, parcel fields and DHL fields; status — Cancelled stays, WhatsApp → `Open`, web → `ChannelStatus ?? Open`; records `DhlParcelDropped`.

Locks: `RecordShipment` returns `DhlParcelLocked` while `HoldsDhlParcel`. In `TakeChannel` and `TakeOverMark`, while `HoldsDhlParcel`: skip `SetShipment`, keep `Status` unless ikas says Cancelled (then the existing cancel path: Cancelled, `CancelledAt`, `CancelReason = ChannelCancelReason`); `ChannelStatus`/`ChannelChangedAt` still update. `StatusWhenReopened` → `StatusOf(Parcel())` while `HoldsDhlParcel`. `InChannelConflict` gains `|| (o.Status == TrackedOrderStatus.Cancelled && o.DhlParcelId != null)`.

- [ ] **Step 1: Write the failing tests.**
  `DhlParcelTests`:
  - `StepOf_ReadsDhlsSentences` (theory over the table above, incl. "Geri Geliyor" with/without `ReturnedOn`).
  - `AnUnknownSentence_IsInTransit_AndKeptAsWritten`.
  - `AnOlderRow_NeverMovesADeliveredParcelBack` → parcel Delivered, `Update(row with Undelivered)` keeps `Step == Delivered`, `DeliveredOn` kept, returns false; a later `Returned` row is taken (Delivered → Returned is forward).
  - `TheSameRowAgain_ChangesOnlySeenAt` → `Update` returns false, `SeenAt` moved.

  `TrackedOrderDhlTests`:
  - `TakingADeliveredParcel_DeliversTheOrder` → `Status == Delivered`, `DeliveredAt` set, `Carrier == "DHL eCommerce"`, one `DhlParcelTaken` event with detail `"Delivered"`.
  - `AnUndeliveredParcel_KeepsTheOrderShipped_WithDhlsSentence` → `Status == Shipped`, `CarrierStep == Undelivered`, `CarrierStatusText == "Teslim Edilemedi"`.
  - `AParcelOnACancelledOrder_KeepsItCancelled_AndRaisesTheConflict` → `Status == Cancelled`, `HasChannelConflict` true (a WhatsApp order).
  - `AnOrderWithAParcel_RefusesASecond` → `DhlOrderHasParcel`.
  - `TheDialog_CannotRewriteDhlsParcel` → `RecordShipment(...)` returns `DhlParcelLocked`, nothing changed.
  - `Ikas_DoesNotOverwriteDhlsParcel` (theory: unmarked and marked "Güncellendi") → after `ApplyChannel(Channel(status: Shipped, tracking: "999"))` the number, days and `Status == Delivered` stay DHL's.
  - `IkasCancel_StillCancelsAnOrderWithADhlParcel` → `Status == Cancelled`, DHL fields kept, `HasChannelConflict` true.
  - `DroppingTheParcel_LeavesAWhatsAppOrderOpen` / `…AWebOrderAtIkasStatus` → status `Open` / `ChannelStatus`; `DhlParcelDropped` event; afterwards `ApplyChannel` writes ikas's parcel again.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DhlParcelTests|FullyQualifiedName~TrackedOrderDhlTests"` → FAIL.
- [ ] **Step 3: Implement** the enums, `DhlParcel`, `DhlUpload`, the `TrackedOrder` members and changes above.
- [ ] **Step 4: Run** → PASS, then the whole `KuyumSmart.Tests.OrderTracking` namespace → PASS (no ikas regression).
- [ ] **Step 5: EF.** `DhlParcelConfiguration`: `HasIndex(TenantId, TrackingNumber).IsUnique()`, `HasIndex(TenantId, WaitReason, ShippedOn)`, `HasAlternateKey(TenantId, Id)`, string lengths (TrackingNumber 20, Reference 100, RecipientName 200, City 100, StatusText 100, ShortStatus 50, Source 50), `DoorAmount` (18,2). `DhlUploadConfiguration`: lengths. `TrackedOrderConfiguration`: `HasOne<DhlParcel>().WithMany().HasForeignKey(o => new { o.TenantId, o.DhlParcelId }).HasPrincipalKey(p => new { p.TenantId, p.Id }).OnDelete(DeleteBehavior.Restrict)` (as `Customer`, :48-53), `CarrierStatusText` 100, `HasIndex(TenantId, CarrierStep)`; CHECK `CK_TrackedOrders_DhlParcel`: `[DhlParcelId] IS NULL OR ([CarrierStep] IS NOT NULL AND [TrackingNumber] IS NOT NULL)`.
- [ ] **Step 6: Migration** `DhlParcels`; add a `DhlParcels` row to `FailClosedFilterTests.SeededTypes` + its seed SQL, and `DhlUploads` likewise.
- [ ] **Step 7: Run** `--filter "FullyQualifiedName~KuyumSmart.Tests.Tenancy|FullyQualifiedName~KuyumSmart.Tests.Architecture"` with Docker running → PASS.
- [ ] **Step 8: Translations** for the three errors (tr: "Bu siparişin zaten bir DHL kargosu var.", "Bu kargo DHL Excel'inden geldi; değiştirmek için eşleşmeyi kaldırın.", "Bu siparişte DHL kargosu yok.").
- [ ] **Step 9: Commit** `feat(order-tracking): an order holds its DHL parcel, and neither ikas nor the dialog rewrites it`.

---

### Task 3: Reading DHL's file

**Files:**
- Modify: `src/backend/Directory.Packages.props` (`<PackageVersion Include="ExcelDataReader" Version="3.9.0" />`), `Application/Application.csproj`
- Create: `Application/OrderTracking/Dhl/DhlExportFile.cs`
- Modify: `OrderTrackingErrors.cs`
- Test: `Tests/OrderTracking/DhlExportFileTests.cs`

**Interfaces:**
- Consumes: `DhlParcelData` (Task 2).
- Produces: `public static class DhlExportFile { public static Result<IReadOnlyList<DhlParcelData>> Read(Stream content); }`; error `DhlUnreadable` (`OrderTracking.Dhl.Unreadable`, Validation, "The file is not DHL's shipment report.").

Reading: `ExcelReaderFactory.CreateReader(stream)` (detects `.xls`/`.xlsx`; register `CodePagesEncodingProvider.Instance` once in a static constructor — BIFF needs code page 1254). Find the header row in the first 10 rows by the cells `GONDERI TARIHI` and `GONDERI NO`; map columns **by header name** (the 13 of the spec's table), never by letter. Data rows: those whose `GONDERI NO` is all digits. Days: a `DateTime` cell or `dd.MM.yyyy` text; `-` and empty → null. Amounts: a number cell or Turkish text (`1.500`, `19,75`); empty → 0. Trim every text; a row without a ship day or name is skipped (counted by the caller as rows read − parcels). Any exception from the reader → `DhlUnreadable`.

- [ ] **Step 1: Write failing tests** (build `.xlsx` in memory with ClosedXML: title row "1.10.2026 ile 2.11.2026 Arası Gönderi Takip Raporu", header row, data rows with made-up names):
  - `ARealShapedReport_ReadsEveryParcel` → 3 rows; the first equals `new DhlParcelData("425054325212", new(2026,10,31), "RF100725938", "MEDİNE AYDINOĞLU", "BURSA", 0m, "Teslim Edildi", "Teslim", new(2026,11,2), null, null, "SUBE.NET")`.
  - `ColumnsAreFoundByName_NotByPlace` → headers shuffled, same result.
  - `DashesAndBlanks_AreNoDay_AndNoAmount` → `-` days null, empty amount `0m`.
  - `TurkishAmountText_IsReadAsMoney` (theory `"1.500"`→1500m, `"19,75"`→19.75m, number cell 3000 → 3000m).
  - `DaysAsTextOrAsDates_ReadTheSame`.
  - `AWorkbookWithoutDhlHeaders_IsRefused` → `Error == DhlUnreadable`.
  - `BytesThatAreNoWorkbook_AreRefused` → random bytes → `DhlUnreadable`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DhlExportFileTests"` → FAIL.
- [ ] **Step 3: Implement** `DhlExportFile.Read`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Check the real `.xls`** (not committed — they hold customers' names): a throwaway test-console call or `dotnet test` with an env var path over `c:\Users\zorka\Desktop\GonderiTakip - 2026-11-02T172828.419.xls` → 1,800 parcels; 172634 → 1,591; 164917 → 264. Delete the throwaway afterwards.
- [ ] **Step 6: Translation** for `DhlUnreadable` (tr: "Bu dosya DHL'in Gönderi Takip Raporu değil.").
- [ ] **Step 7: Commit** `feat(order-tracking): read DHL's shipment report, .xls or .xlsx, by its column names`.

---

### Task 4: Matching rules (pure)

**Files:**
- Create: `Application/OrderTracking/Dhl/DhlMatching.cs`
- Test: `Tests/OrderTracking/DhlMatchingTests.cs`

**Interfaces:**
- Consumes: `DhlParcelData`; `TrackedOrder.ExpectedDoorAmount()` (Task 1); `TurkeyPlaces.FindCity`; `TextFolding.FoldDiacritics`.
- Produces:
  - `public sealed record MatchCandidate(int OrderId, int Number, OrderChannel Channel, TrackedOrderStatus Status, DateOnly OrderedOn, string CustomerName, string City, OrderPaymentMethod? PaymentMethod, decimal? ExpectedDoorAmount, decimal Total, string? TrackingNumber, bool HoldsParcel)` + `static MatchCandidate Of(TrackedOrder order, DateOnly orderedOn)`
  - `public enum NameAgreement { Same = 1, Partial = 2, Near = 3, Different = 4 }`
  - `public sealed record DhlSuggestion(IReadOnlyList<MatchCandidate> Orders, NameAgreement Name, bool CityAgrees, bool AmountAgrees, decimal OrdersAmount)`
  - `public static class DhlMatching` with `string NameKey(string name)`, `int? IkasOrderNumberOf(string? reference)`, `string? ProvinceOf(string city)`, `bool MayTieAutomatically(MatchCandidate c, DateOnly shippedOn, int windowDays)`, `int? AutoMatch(DhlParcelData parcel, IReadOnlyList<MatchCandidate> candidates, int windowDays)`, `IReadOnlyList<DhlSuggestion> Suggest(DhlParcelData parcel, IReadOnlyList<MatchCandidate> candidates, int take)`.

Rules: `NameKey` = `FoldDiacritics`, split on anything not a letter, drop empties, sort ordinal, join with one space. `IkasOrderNumberOf`: `^IK-\d+-(\d+)-\d+$`. `ProvinceOf`: `TurkeyPlaces.FindCity(city)?.City`. `MayTieAutomatically`: WhatsApp, `Open`, no parcel, no tracking number, `OrderedOn <= shippedOn`, `OrderedOn >= shippedOn.AddDays(-windowDays)`. `AutoMatch`: the one candidate passing that, `NameKey` equal, same province, `ExpectedDoorAmount == DoorAmount` (null never equals); two or more → null. `Suggest`: candidates not holding a parcel, not Cancelled, ordered on/before the ship day (no window), scored — name Same 6 / Partial (one key's words ⊂ the other's, ≥ 2 shared) 4 / Near (each word within edit distance 1, same word count) 3; city 2; amount 2 (`ExpectedDoorAmount ?? Total`) — dropping candidates with neither a name nor (city and amount) agreeing; plus pairs of one customer's (same `NameKey`) candidates whose expected amounts sum to `DoorAmount` (Name of the pair, amount true). Highest score first, then newest order; `take` results.

- [ ] **Step 1: Write failing tests:**
  - `NameKey_FoldsTurkishLetters_AndWordOrder` → `NameKey("İLKNUR ŞAHİN") == NameKey("şahin ilknur")`; `NameKey("IŞIK")== NameKey("Isik")`.
  - `IkasOrderNumberOf_ReadsTheMiddleNumber` → `"IK-680901-2822-1"` → 2822; `"RF100725938"`, `"72…"`, null → null.
  - `ProvinceOf_KnowsDhlsShortNames` → `"AFYON"` → `"Afyonkarahisar"`; `"K.MARAŞ"` → `"Kahramanmaraş"`; `"DHL"` → null.
  - `ExactlyOneFit_TiesAutomatically`; `TwoFits_TieNothing`; `AnOrderOlderThanTheWindow_IsNotTied` (61 days); `AnOrderAfterTheShipDay_IsNotTied`; `ACancelledOrShippedOrder_IsNotTied`; `ABankTransferRemainder_IsTheAmountCompared` (1.500 total, remainder 750, DHL 750 → tied; DHL 1.500 → not); `NoPaymentMethod_NeverTiesAutomatically`.
  - `Suggest_PutsTheCustomersTwoOrdersFirst_WhenTheirSumFits` (1.500 + 1.500 vs 3.000).
  - `Suggest_OffersAPartialName_WithItsAgreement` ("ZEYNEP ARSLAN DEMİR" vs "Zeynep Arslan" → `Partial`, city/amount true).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DhlMatchingTests"` → FAIL.
- [ ] **Step 3: Implement** `DhlMatching`.
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** `feat(order-tracking): the rules that tie a DHL parcel to its order, and suggest one when they cannot`.

---

### Task 5: The switch and the cutoff

**Files:**
- Modify: `Domain/OrderTracking/OrderTrackingSettings.cs`, `Infrastructure/Data/Configurations/OrderTrackingSettingsConfiguration.cs`
- Create: `Application/Common/Options/DhlExportOptions.cs`; modify `Infrastructure/Configuration/OptionsServiceExtensions.cs`, `Api/appsettings.Development.json`, `Api/appsettings.Staging.json`
- Create: `Application/OrderTracking/Setup/SetDhlExport/SetDhlExportCommand.cs`
- Modify: `Application/OrderTracking/Common/OrderTrackingDtos.cs`, the setup query handler, `Api/Endpoints/OrderTracking.cs`, `OrderTrackingErrors.cs`
- Create: migration `DhlExportSwitch`
- Test: `Tests/OrderTracking/DhlExportSwitchTests.cs`

**Interfaces:**
- Produces: `OrderTrackingSettings.DhlExportOn : bool` (default false) + `void SetDhlExport(bool on)`; `public sealed class DhlExportOptions { public const string SectionName = "DhlExport"; public DateOnly LastRefusedShipDay { get; init; } = new(2026, 11, 3); [Range(1, 365)] public int MatchWindowDays { get; init; } = 60; }`; `public sealed record SetDhlExportCommand(bool On) : ICommand, ITenantScoped;` → `PUT /api/order-tracking/dhl-export` (owner) handler `SetDhlExport`; `public sealed record DhlExportSetupDto(bool On, DateOnly LastRefusedShipDay, int MatchWindowDays);` as `OrderTrackingSetupDto.Dhl`; error `DhlOff` (`OrderTracking.Dhl.Off`, Conflict, "DHL's export is turned off for this business.").
- Config: `"DhlExport": { "LastRefusedShipDay": "2026-10-15" }` in the Development and Staging files only.

- [ ] **Step 1: Failing SQL tests:** `TheSwitch_StartsOff`; `TheOwnerTurnsItOn_AndTheSetupSaysSo` (handler, then `GetOrderTrackingSetupQuery` → `Dhl.On == true`, `Dhl.LastRefusedShipDay` from a `StaticOptionsMonitor`/`Options.Create` value).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement** (+ migration `DhlExportSwitch`, `HasDefaultValue(false)`). **Step 4: Run** → PASS.
- [ ] **Step 5: Run the API** on a free port (5123+, Development, read the log) → `GET /api/order-tracking/setup` carries `dhl.lastRefusedShipDay = "2026-10-15"`. Stop it by PID.
- [ ] **Step 6: Translations** for `DhlOff` (tr: "DHL Excel'i bu işletmede kapalı.").
- [ ] **Step 7: Commit** `feat(order-tracking): a switch for DHL's export, and the day before which its rows are refused`.

---

### Task 6: The import

**Files:**
- Create: `Application/OrderTracking/Dhl/ImportDhlExport/ImportDhlExportCommand.cs`, `ImportDhlExportCommandValidator.cs`, `Application/OrderTracking/Dhl/DhlDtos.cs`, `Application/OrderTracking/Dhl/DhlParcelStates.cs`
- Modify: `Api/Endpoints/OrderTracking.cs`
- Test: `Tests/OrderTracking/ImportDhlExportTests.cs`

**Interfaces:**
- Consumes: Tasks 2–5.
- Produces:
  - `public sealed record ImportDhlExportCommand(Stream Content, string FileName) : ICommand<DhlUploadDto>, ITenantScoped;`
  - `public sealed record DhlUploadDto(int Id, DateTimeOffset UploadedAt, string? UploadedBy, string FileName, int Rows, int Tied, int Updated, int Waiting, int Skipped, DateOnly LastRefusedShipDay);`
  - `internal static class DhlParcelStates { public static DhlParcelState Of(DhlParcel parcel); }` (days via `AtTenantMidnight()`).
  - Endpoint `POST /api/order-tracking/dhl/uploads`, staff, handler `ImportDhlExport(IFormFile file, ISender sender, CancellationToken ct)` passing `file.OpenReadStream()` and `file.FileName`, `.DisableAntiforgery()`, `Produces<DhlUploadDto>`, as `Settings.UploadTenantLogo` (Settings.cs:45-76).

Handler order: switch off → `DhlOff`. Read → `DhlUnreadable`. Rows with `ShippedOn <= LastRefusedShipDay` → `Skipped`, untouched. Load in bulk: parcels by the file's tracking numbers; orders by those tracking numbers; web orders by the ikas numbers (`ExternalOrderNumber`); WhatsApp Open orders with no parcel and no tracking number ordered within `[minShip − window, maxShip]`. Per parcel (new → `DhlParcel.From`, known → `Update`): already tied → re-apply `TakeDhlParcel` to its orders (`Updated`); else the order holding the same tracking number; else ikas number (its order holds another number → `Wait(OrderHasOtherNumber, id)`; holds a parcel → `Wait(OrderHasParcel, id)`); else `AutoMatch`; else `Wait(NoOrder, null)`. A tied candidate leaves the candidate list. One `SaveChangesAsync`; then `DhlUpload.Record(...)`.
`DhlUploadDto.UploadedBy` is the `CreatedBy` user's name, resolved the way the drawer names an event's author
(`TrackedOrderReadModel`). Validator: `Content` not null, `FileName` ends `.xls`/`.xlsx` (case-insensitive).

- [ ] **Step 1: Failing SQL tests** (ClosedXML-built files, made-up names; orders seeded with `TrackedOrder.Enter`/`Import`):
  - `ExactlyOneOpenOrder_IsTied_AndShipped`.
  - `AnIkasParcel_TiesItsWebOrder_ByNumber` (`IK-680901-2822-1` → `ExternalOrderNumber == "2822"`).
  - `ATrackingNumberAlreadyOnAnOrder_WinsOverEveryRule`.
  - `AnIkasOrderHoldingAnotherNumber_LeavesTheParcelWaiting` (`WaitReason == OrderHasOtherNumber`).
  - `RowsOnOrBeforeTheCutoff_TouchNothing_AndAreCounted` (cutoff 2026-10-15: a 15.10 row skipped, a 16.10 row processed; `Skipped == 1`).
  - `TheSameFileTwice_TiesNothingTwice_AndCountsUpdated` (second run `Tied == 0`, `Updated == n`, one `DhlParcels` row per number).
  - `AnotherTenantsOrder_IsNeverTied` (tenant B same name/city/amount; A's upload → parcel waits, B's order untouched).
  - `TheSwitchOff_RefusesTheUpload` → `DhlOff`.
  - `AFileThatIsNoReport_WritesNothing` → `DhlUnreadable`, no rows.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~ImportDhlExportTests"` → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Real files on the test DB** (own API on 5123+, Development; Eli Star's switch on via the owner endpoint; log in with the TenantAdmin env credentials): upload `GonderiTakip - 2026-11-02T172828.419.xls` → summary `Rows 1800`, `Skipped` = rows shipped ≤ 15.10; then the same file again → `Tied 0`. Read back with SELECT-only `sqlcmd`: counts of `DhlParcels` by `WaitReason`, orders with `DhlParcelId` by channel. Record the numbers in the closing report.
- [ ] **Step 6: Commit** `feat(order-tracking): import DHL's export — each parcel ties itself to its order or waits`.

---

### Task 7: Waiting parcels, suggestions, tie and untie

**Files:**
- Create: `Application/OrderTracking/Dhl/{GetDhlParcels,GetDhlParcelSuggestions,GetLastDhlUpload,TieDhlParcel,UntieDhlParcel}/…` (+ validators for the two commands)
- Modify: `Application/OrderTracking/Dhl/DhlDtos.cs`, `Api/Endpoints/OrderTracking.cs`, `OrderTrackingErrors.cs`
- Test: `Tests/OrderTracking/DhlParcelListTests.cs`, `Tests/OrderTracking/TieDhlParcelTests.cs`

**Interfaces:**
- Produces:
  - `GetDhlParcelsQuery : QueryParamsBase, IQuery<PaginatedList<DhlParcelListItemDto>>, ITenantScoped` with `bool? Waiting` (default true), `CarrierStep[]? Steps`, `DateOnly? From`, `DateOnly? To`; sorts `shippedOn` (default `shippedOn desc`) → `GET dhl/parcels`.
  - `DhlParcelListItemDto(int Id, string TrackingNumber, DateOnly ShippedOn, string RecipientName, string City, decimal DoorAmount, CarrierStep Step, string StatusText, IReadOnlyList<int> OrderIds, DhlWaitReason? WaitReason, int? WaitOrderNumber, DhlSuggestionDto? Best)`.
  - `GetDhlParcelSuggestionsQuery(int ParcelId) : IQuery<IReadOnlyList<DhlSuggestionDto>>, ITenantScoped` (top 10) → `GET dhl/parcels/{id:int}/suggestions`.
  - `DhlSuggestionDto(IReadOnlyList<DhlSuggestedOrderDto> Orders, NameAgreement Name, bool CityAgrees, bool AmountAgrees, decimal OrdersAmount)`; `DhlSuggestedOrderDto(int Id, int Number, string CustomerName, string City, DateOnly OrderedOn, OrderChannel Channel, OrderPaymentMethod? PaymentMethod, decimal? ExpectedDoorAmount, decimal Total)`.
  - `GetLastDhlUploadQuery : IQuery<DhlUploadDto?>, ITenantScoped` → `GET dhl/uploads/last`.
  - `TieDhlParcelCommand(int ParcelId, IReadOnlyList<int> OrderIds, bool TakeDhlAmount) : ICommand, ITenantScoped` → `PUT dhl/parcels/{id:int}/orders`.
  - `UntieDhlParcelCommand(int ParcelId) : ICommand, ITenantScoped` → `DELETE dhl/parcels/{id:int}/orders`.
  - Errors: `DhlParcelNotFound` (NotFound), `DhlTakeAmountNeedsOneTransfer` (Validation: `TakeDhlAmount` needs exactly one WhatsApp bank-transfer order).
- All five refuse with `DhlOff` while the switch is off.

Tie: parcel exists; 1–10 distinct orders, all the tenant's, none holding another parcel; parcel already tied → first drop it from its current orders; `TakeDhlParcel` each; `TakeDhlAmount` → `SetRemainingCollection(parcel.DoorAmount)`; `parcel.Tied()`. Untie: `DropDhlParcel` on each order holding it; `parcel.Wait(DhlWaitReason.NoOrder, null)`. Best suggestion per waiting item: one candidate load for the page (≤ 50 parcels), `DhlMatching.Suggest(..., take: 1)`.

- [ ] **Step 1: Failing SQL tests:**
  - `TheWaitingList_HoldsOnlyUntiedParcels_NewestFirst`.
  - `AWaitingParcel_CarriesItsBestSuggestion`.
  - `TyingTwoOrders_ShipsBoth` (one parcel, two orders, both `DhlParcelId == parcel.Id`).
  - `TyingWithDhlsAmount_SetsTheRemainder` (bank transfer, remainder becomes `DoorAmount`).
  - `AnOrderHoldingAnotherParcel_CannotBeTied` → `DhlOrderHasParcel`.
  - `Untying_PutsTheParcelBackInTheList_AndReopensTheOrder`.
  - `AnotherTenantsParcel_IsNotFound`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Translations** for the two errors.
- [ ] **Step 6: Commit** `feat(order-tracking): the waiting DHL parcels, their suggestions, and tying them by hand`.

---

### Task 8: DHL's step in the order list

**Files:**
- Modify: `Application/OrderTracking/Common/TrackedOrderFilter.cs`, `GetTrackedOrdersQuery.cs`, `ExportTrackedOrdersQuery.cs`, `OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`
- Test: `Tests/OrderTracking/CarrierStepFilterTests.cs`

**Interfaces:**
- Produces: `ITrackedOrderFilter.CarrierSteps : CarrierStep[]?` (on both queries), applied `.WhereIf(filter.CarrierSteps, o => o.CarrierStep != null && filter.CarrierSteps!.Contains(o.CarrierStep.Value))`; on `TrackedOrderListItemDto` and `TrackedOrderDetailDto`: `CarrierStep? CarrierStep`, `string? CarrierStatusText`, `DateTimeOffset? CarrierStatusAt`, `int? DhlParcelId`. The Excel export gains a "DHL durumu" column (`CarrierStatusText`).

- [ ] **Step 1: Failing SQL tests:** `FilteringUndelivered_ListsOnlyThoseOrders` (two orders, steps `Undelivered`/`Delivered`; `CarrierSteps = [Undelivered]` → one); `TheListItem_CarriesDhlsSentence`.
- [ ] **Step 2–4:** run → FAIL, implement, run → PASS.
- [ ] **Step 5: Gate** — `dotnet build src/backend/Api` clean; `dotnet test src/backend/Tests --artifacts-path …` whole suite green with Docker running (state the skipped count: 0).
- [ ] **Step 6: Commit** `feat(order-tracking): filter and show DHL's step on the order list`.

---

### Task 9: Client, switch and Kalan tahsilat (frontend)

**Files:**
- Regenerate: `src/angular/src/app/core/api/` (`npm run api`, backend on 5122 — see Global Constraints)
- Modify: `order-settings/sync-tab/sync-tab.{ts,html,spec.ts}`, `order-entry/order-entry.{ts,html}`, `order-detail/order-payment-panel.ts`, i18n ×3
- Test: `order-settings/sync-tab/sync-tab.spec.ts`, `order-entry` spec (existing or new `remaining-collection` cases)

**Interfaces:**
- Consumes: `OrderTrackingService.setDhlExport`, `OrderTrackingSetupDto.dhl`, `RemainingCollection` on the form/payment commands and detail DTO.

Behaviour: sync tab gets a `p-toggleswitch` "DHL Excel'i" (owner only; optimistic save like `StagesTab.save`). Order entry: when `!isWeb() && draft().paymentMethod === 'BankTransfer' && lookups.setup()?.dhl.on`, show `p-inputnumber` "Kalan tahsilat" (`mode="currency" currency="TRY"`), schema `requiredWhen(…)`, `atLeast(0)`, at most the total; switching the method to bank transfer sets 0. Payment panel: the same field beside the method when it is bank transfer; saves through `updateTrackedOrderPayment(id, { id, paymentMethod, paymentStatus, remainingCollection })`. Keys: `orderTracking.settings.dhlExport`, `.dhlExportHint`, `orderTracking.field.remainingCollection`, `.remainingCollectionHint` ("Kapıda tahsil edilecek tutar — DHL'in Excel'iyle eşleşmesi için").

- [ ] **Step 1: Failing specs:** `sync-tab.spec.ts` → `turning DHL on calls setDhlExport({ on: true })`; order-entry → `shows Kalan tahsilat only for a bank-transfer WhatsApp order while DHL is on` and `sends remainingCollection 0 by default`.
- [ ] **Step 2: Run** `cd src/angular; npx ng test --watch=false --include "**/sync-tab.spec.ts"` (and the order-entry spec) → FAIL.
- [ ] **Step 3: Implement.** **Step 4: Run** → PASS; `npm run lint` clean.
- [ ] **Step 5: Commit** `feat(order-tracking): the DHL switch, and what is left to collect on a bank-transfer order`.

---

### Task 10: DHL on the list, the drawer and the dialog (frontend)

**Files:**
- Create: `dhl-labels.ts`, `dhl-labels.spec.ts`
- Modify: `order-list/order-list.{ts,html}`, `order-labels.ts` (+spec), `order-detail/order-detail.{ts,html}`, `order-detail/order-dialogs.ts`, i18n ×3

**Interfaces:**
- Produces (`dhl-labels.ts`): `CARRIER_STEPS: readonly CarrierStep[]`; `carrierStepSeverity(step): 'warn' | 'danger' | 'info' | 'success' | 'secondary'` (Undelivered, ComingBack → `warn`; Returned → `danger`; Delivered → `success`; the rest → `info`); `DHL_STATUS_PREFIX = 'dhl:'`; `dhlStatusOptions(t): { label: string; value: string }[]` — "Yolda / Şubede" → `dhl:InTransit,AtBranch`, `dhl:OutForDelivery`, `dhl:Undelivered`, `dhl:ComingBack`; `carrierStepsOf(value: string): CarrierStep[] | null`.
- `order-labels.ts`: `conflictIsUrgent(status, channelStatus, carrierStep?)` → also true when `status === 'Cancelled' && carrierStep != null`.

Behaviour: the status `p-select` gets grouped options (`[group]="true"`) — the five statuses, and under Kargoda the DHL options when `setup.dhl.on`; `question()` sends `CarrierSteps` for a `dhl:` value and `Statuses` otherwise; `fromAddress()`/`toAddress()` accept the `dhl:` values. Each row (phone head and desk parcel cell): beside the status tag, when `carrierStatusText`, a `p-tag` "DHL: {text} · {d MMM}" (`carrierStatusAt`, tenant day) with `carrierStepSeverity`. Drawer: the tracking block shows the same line. `OrderShipmentDialog`: when `order().dhlParcelId`, fields read-only, a note `orderTracking.dhl.lockedNote` ("DHL'den geldi · {day} yüklemesi"), and one button "Eşleşmeyi kaldır" → `confirm.confirmRemove(() => api.untieDhlParcel(order().dhlParcelId))`, then `saved.emit()`.

- [ ] **Step 1: Failing specs:** `dhl-labels.spec.ts` (`carrierStepsOf('dhl:InTransit,AtBranch')` → both; `carrierStepsOf('Shipped')` → null; severities); `order-labels.spec.ts` (`a cancelled order with a DHL step is urgent`); `order-list.spec.ts` (`a dhl: status sends CarrierSteps, not Statuses`).
- [ ] **Step 2: Run** those specs → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS; `npm run lint` clean.
- [ ] **Step 5: Commit** `feat(order-tracking): DHL's sentence on each order, its steps in the status filter, its parcel locked in the dialog`.

---

### Task 11: The Kargolar page (frontend)

**Files:**
- Create: `dhl-parcels/dhl-parcels.{ts,html,spec.ts}`, `dhl-parcels/dhl-match-sheet.{ts,html,spec.ts}`, `dhl-parcels/dhl-guide.{ts,html}`
- Modify: `order-tracking.routes.ts` (`{ path: 'parcels', loadComponent: … DhlParcels, title: 'orderTrackingParcels' }`), `order-list/order-list.html` (header button "Kargolar" → `/order-tracking/parcels` while `setup.dhl.on`), i18n ×3 (`routes.orderTrackingParcels`, `orderTracking.dhl.*`, `orderTracking.dhl.guide.*`)

**Interfaces:**
- Consumes: `importDhlExport({ file })`, `getLastDhlUpload`, `getDhlParcels`, `getDhlParcelSuggestions`, `tieDhlParcel`, `getTrackedOrders` (search with `SearchTerm`), `OrderTrackingLookups.setup` (`dhl`).

Behaviour (mockups the owner saw, outside the repo: `C:\Users\zorka\AppData\Local\Temp\claude\c--Users-zorka-Desktop-Store-Codes-Noktacode-KuyumSmart-KuyumSmart-Saas\8875636a-8893-47da-a882-63fc7ce073bd\scratchpad\companion\.superpowers\brainstorm\982-1793692049\content\unmatched-parcels-v2.html` and `dhl-status-in-list.html` beside it):
- Header: title, the guide trigger (`app-guide-drawer key="orderTracking.dhl.guide" [label]="t('orderTracking.dhl.guide.label')"` = "Eşleştirme nasıl çalışır?"), "DHL Excel yükle" (hidden `input type="file" accept=".xls,.xlsx"`, as `price-screen-settings.html:56-62`).
- Summary box: last upload's time, who, rows · tied · waiting, and the amber note "{n} satır {day} ve öncesi gönderilmiş — işlenmedi" when `skipped > 0`.
- Two tabs: Bekleyen (count) / Eşleşti; DHL step filter (`p-select`); cards: name, amount, city · ship day · last 4 digits, step tag; the wait note for `OrderHasOtherNumber`/`OrderHasParcel` ("#{n}'in zaten bir kargosu var"); best suggestion with agreement chips (İsim ✓/~/✗, İl ✓/✗, Tutar ✓ or "biz {a}, DHL {b}") and **Eşleştir** / **Başka sipariş**; with no suggestion: **Sipariş ara**. No "Bizim değil".
- Sheet (`dhl-match-sheet`, a bottom drawer on phones): parcel box, search box (`getTrackedOrders({ SearchTerm, PageSize: 10 })`), ranked suggestions with checkboxes (multi-select), "Seçilen: n sipariş — {sum} ≠/= DHL {amount}", the checkbox "Kalan tahsilatı DHL'e göre {amount} yap" when exactly one bank-transfer WhatsApp order is selected and the amounts differ (off by default), **Eşleştir** → `tieDhlParcel(id, { parcelId: id, orderIds, takeDhlAmount })`.
- Guide (`dhl-guide`): sections `cutoff` (projected: the day from `setup.dhl.lastRefusedShipDay`), `ikas`, `whatsapp` (name, city, amount; which amount each payment method means; Kalan tahsilat), `window` (projected: `setup.dhl.matchWindowDays` gün), `onlyOpen`, `onePerOrder`, `sumIsSuggestion`, `trackingNumberWins`, `locked` (Eşleşmeyi kaldır), `trendyol`.
- With the switch off the route shows the existing "not available" state used for missing modules (redirect to `/order-tracking`).

- [ ] **Step 1: Failing specs:** `dhl-parcels.spec.ts` → `uploading a file posts it and reloads the list and the summary`; `shows the cutoff note when rows were skipped`; `dhl-match-sheet.spec.ts` → `selecting two orders shows their sum against DHL's`; `offers DHL's amount only for one bank-transfer order`; `Eşleştir sends the chosen order ids`.
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS; `npm run lint`; `npm run build` clean.
- [ ] **Step 5: Commit** `feat(order-tracking): the Kargolar page — upload DHL's export, tie what waits, read the rules`.

---

### Task 12: End to end, at 375 px, and the docs

**Files:**
- Modify: `docs/order-tracking/ORDER-TRACKING.md` (a "DHL'in Excel'i" section: the parcel, the matching rules, locks, Kalan tahsilat, the switch; the "Last Updated" line), `docs/order-tracking/DHL-API.md` ("Open" → done/remaining)

- [ ] **Step 1: Run the app** on the test DB (5122/4201 if free and restored afterwards, else 5123+/4300+), Eli Star as TenantAdmin, DHL switch on.
- [ ] **Step 2: At 375×667:** upload `GonderiTakip - 2026-11-02T172828.419.xls`; the summary shows the skipped rows note (cutoff 15 Ekim); open a waiting parcel, tie it through "Başka sipariş"; filter the order list by "Teslim Edilemedi"; open an order's "Kargo bilgisi" → read-only, "Eşleşmeyi kaldır" puts it back in Bekleyen; open the guide. Screenshot each.
- [ ] **Step 3: As StoreStaff** — `GET /api/order-tracking/dhl/parcels` answers; `PUT /api/order-tracking/dhl-export` answers 403.
- [ ] **Step 4: Gate** — `dotnet build src/backend/Api`, `dotnet test src/backend/Tests` (Docker on, 0 skipped), `cd src/angular; npm run lint; npm run build` — all clean; paste the output lines.
- [ ] **Step 5: Docs** as listed; run the `update-reference` skill.
- [ ] **Step 6: Commit** `docs(order-tracking): DHL's export — how parcels reach their orders`.
