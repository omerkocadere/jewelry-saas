# Sipariş Takip — web order editing, the order-level "Güncellendi" mark, and duplicates — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Web orders become editable and cancellable in the panel, "Güncellendi" moves from the piece to the order (and
is the only lock against ikas), and possible duplicate orders are flagged, filtered and dismissable.

**Architecture:** The rules live in `TrackedOrder` (mark, edit, payment, parcel, cancel, what a sync turn takes) and
in one new Application helper `OrderDuplicates` (the duplicate rule as one EF expression, used by the list, the filter,
the Excel and the customers page). One migration. The Angular screens follow the new DTO fields; no new screen.

**Tech Stack:** .NET 10 / EF Core / FluentValidation / xUnit (`RequiresDockerFact` on `SqlServerFixture`); Angular 22
zoneless, Signal Forms, PrimeNG 22, Transloco, Orval, Vitest.

**Spec:** `docs/superpowers/specs/2026-10-26-order-tracking-web-edit-duplicates-design.md`

## Global Constraints

- Branch `feat/order-tracking`, shared working tree: never switch branch, never leave anything staged. **No commits**
  unless the user says so — each task ends with a checkpoint, not a commit.
- 5122/4201 are the user's; your API runs on 5123 (`--artifacts-path src/backend/Tests/bin/alt` while 5122 runs).
  Check the log for `Hosting environment: Development` before any request. Close what you start by PID.
- Never hand-edit `src/angular/src/app/core/api/`; regenerate it from the working tree (memory: regen recipe, LF/CRLF
  restore).
- Nothing is written to ikas. PROD untouched; the migration reaches PROD only through `Manage-KuyumSmart.ps1`.
- UI text: facts, no advice, no "·" separators; all 6 localization files.
- Duplicate icon: an icon with a tooltip, never a sentence per order. Its explanation lives once, in `app-explain`.
- "Güncellendi" is order-level on both channels. A **hand change to a web order marks it** (form save that changes
  something, drawer payment change, "Kargo bilgisi" save that changes something); a WhatsApp order is marked only by
  the switch. Terms, calls and stages mark nothing.
- Warning before a save that will mark a web order: "Kaydedince sipariş 'Güncellendi' olur: ikas bu siparişin
  bilgilerini artık değiştirmez."
- Cancel-in-panel warning on a web order: "Bu sipariş ikas'ta da iptal edilmeli".
- Duplicate window: `DuplicateWindowDays`, default 10, bounds 1–60.
- Verify at 375×667 and 1440 before calling a screen done; mute audio in browser tests.

## Review Focus

1. **A web order's pieces after an edit keep their ikas line id.** `TrackedOrderLineDrafts` drops `ExternalLineId`
   today; a web order edited and later unmarked would lose every piece's stage on the next sync (pieces re-added).
   Test in Task 3.
2. **A web order cancelled in the panel and NOT marked** must stay cancelled while ikas keeps sending "Open". Test in
   Task 2.
3. **A marked web order that ikas reports returned** must become Returned even though no `ReturnedAt` is ever sent for
   web orders (`IkasOrderTranslator` reports return as a status). Test in Task 2.
4. **The duplicate rule against itself and its copies:** an order is never its own duplicate; a resend/repair of an
   order is never flagged against it; a dismissed order neither shows nor causes a flag. Test in Task 5.
5. **The piece-mark migration on real data:** an order with two marked pieces gets the earliest mark; an order with
   none stays null. Test in Task 4 (SQL run against the fixture DB).

---

### Task 1: The order-level "Güncellendi" mark (domain)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs`
- Modify: `src/backend/Domain/OrderTracking/TrackedOrderLine.cs` (drop `MarkedUpdatedAt`, `MarkUpdated(now)`; drop
  `OrderLineDraft.MarkUpdated`)
- Modify: `src/backend/Domain/OrderTracking/OrderEnums.cs` (`TrackedOrderEventKind.OrderMarkedUpdated = 9`,
  `OrderUnmarkedUpdated = 10`; keep `PieceMarkedUpdated = 8` — old history rows read it)
- Test: `src/backend/Tests/OrderTracking/TrackedOrderTests.cs`

**Interfaces:**
- Produces:
  - `public DateTimeOffset? MarkedUpdatedAt { get; private set; }` on `TrackedOrder`
  - `public Result SetMarkedUpdated(bool marked, DateTimeOffset now)` — refuses a cancelled order
    (`OrderTrackingErrors.Cancelled`); on → stamps `now` if not set + step `OrderMarkedUpdated`; off → clears if set +
    step `OrderUnmarkedUpdated`; no change → no step.
  - `public bool IsMarkedUpdated => MarkedUpdatedAt is not null;`
  - `private void MarkByHand(DateTimeOffset now)` — web order only (`!IsManual`), only when not marked: stamps and
    records `OrderMarkedUpdated`. Used by Task 2.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void TheMark_IsTheOrders_SetAndClearedByTheSwitch()
{
    var order = Typed();
    Assert.True(order.SetMarkedUpdated(true, Now).IsSuccess);
    Assert.Equal(Now, order.MarkedUpdatedAt);
    Assert.True(order.SetMarkedUpdated(true, Now.AddHours(1)).IsSuccess);
    Assert.Equal(Now, order.MarkedUpdatedAt); // set once: the first moment stays
    Assert.True(order.SetMarkedUpdated(false, Now.AddHours(2)).IsSuccess);
    Assert.Null(order.MarkedUpdatedAt);
    Assert.Equal(
        [TrackedOrderEventKind.OrderMarkedUpdated, TrackedOrderEventKind.OrderUnmarkedUpdated],
        order.Events.Select(e => e.Kind).Where(k => k is TrackedOrderEventKind.OrderMarkedUpdated or TrackedOrderEventKind.OrderUnmarkedUpdated));
}

[Fact]
public void ACancelledOrder_IsNotMarked()
{
    var order = Typed();
    order.Cancel(Now);
    Assert.Equal(OrderTrackingErrors.Cancelled.Code, order.SetMarkedUpdated(true, Now).Error.Code);
}
```

Delete the existing per-piece mark test (`TrackedOrderTests.cs` ~line 575) and every `MarkUpdated = true` draft in
`TrackedOrderListFilterTests.cs` (rewritten in Task 3).

- [ ] **Step 2: Run, expect FAIL** — `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~TrackedOrderTests"` → compile error (`SetMarkedUpdated` not defined).
- [ ] **Step 3: Implement** the members above; remove the per-line mark loop from `EditManual` (Task 2 replaces it).
  Update the class remark "Two owners, never crossing" to: the web shop owns a web order until the order is marked
  "Güncellendi"; then the panel owns it (Task 2's rule).
- [ ] **Step 4: Run, expect PASS** (same command).
- [ ] **Step 5: Checkpoint** — `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt` compiles
  except Application/Tests call sites fixed in Task 3 (list them in the ledger).

---

### Task 2: Web orders editable, cancellable; what a sync turn takes (domain)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs`
- Test: `src/backend/Tests/OrderTracking/TrackedOrderTests.cs`

**Interfaces:**
- Consumes: Task 1's `MarkByHand`, `IsMarkedUpdated`.
- Produces:
  - `EditManual` renamed **`Edit`**, `IsManual` guard removed, new parameters `decimal? total` and `bool markUpdated`:
    `Edit(OrderCustomer, OrderTerms, OrderPaymentMethod?, decimal shippingFee, string? giftNote,
    IReadOnlyList<OrderLineDraft>, IReadOnlyList<int?> lineIds, DateTimeOffset now, OrderPaymentStatus? paymentStatus,
    DateTimeOffset? orderedAt, decimal? total, bool markUpdated)`.
    - WhatsApp: `Total` = pieces + shipping (as today), `total` ignored.
    - Web: `Total = total ?? Total` (stored as given).
    - Mark: WhatsApp → `SetMarkedUpdated(markUpdated)`. Web → if the edit changed anything (`ChangedSince(before)`
      non-empty) `MarkByHand(now)`; else `SetMarkedUpdated(markUpdated)` (a save with no change may hand the order
      back to ikas).
  - `ChangePayment` and `RecordShipment`: `IsManual` guard removed; on a web order a change (`ChangedSince` non-empty)
    calls `MarkByHand(now)`.
  - `Cancel`: `IsManual` guard removed. `CanDelete`, `CorrectCustomer` keep theirs.
  - `public TrackedOrderStatus? ChannelStatus { get; private set; }` — ikas's own status (`source.Status`), written by
    every `ApplyChannel`, marked or not, and by `Import`.
  - `ApplyChannel(ChannelOrder source, DateTimeOffset now)` keeps its signature and step recording; what it takes:
    - not marked → `TakeChannel(source)` as today, **except** an order already `Cancelled` stays cancelled (status and
      `CancelledAt` restored after `TakeChannel`).
    - marked → only: each parcel field (`Carrier`, `TrackingNumber`, `TrackingLink`, `ShippedAt`, `DeliveredAt`,
      `ReturnedAt`) filled from the source where the order's is null; `ChannelChangedAt`; then the status: ikas's
      `Cancelled` cancels it (`CancelledAt = source.CancelledAt ?? now`); an order already cancelled stays; otherwise
      the further of `StatusOf(merged parcel)` and `source.Status` by rank Open < Shipped < Delivered < Returned
      (a web order's return arrives as a status, never as `ReturnedAt`).
  - `EditTerms`: the gift-note guard (`ChannelOwned` for a web order) stays — the gift note of a web order is edited in
    the form, which marks it.

- [ ] **Step 1: Write the failing tests** (use the file's `Imported()` and `Channel(...)` helpers; extend `Channel` with
  optional `TrackedOrderStatus status`, `OrderShipment? shipment`, `string address`):

```csharp
[Fact] public void AWebOrderEditedInTheForm_IsMarked_AndTakesTheTotalAsGiven()
// Imported(); Edit(...new address..., total: 1376.55m, markUpdated: false) → IsSuccess, Total == 1376.55m,
// MarkedUpdatedAt == Now, AddressLine == the new one.

[Fact] public void AWebOrderSavedWithNoChange_AndTheSwitchOff_IsHandedBackToIkas()
// marked web order; Edit with its own values, markUpdated: false → MarkedUpdatedAt == null.

[Fact] public void AWhatsAppOrdersEdit_MarksOnlyByTheSwitch()
// Typed(); Edit(change address, markUpdated: false) → MarkedUpdatedAt null; Edit(markUpdated: true) → Now.

[Fact] public void APaymentOrParcelChangedByHand_MarksAWebOrder_NotAWhatsAppOne()
// Imported().ChangePayment(BankTransfer, Received) → marked; Typed().ChangePayment(...) → not marked;
// Imported().RecordShipment(new("Aras", "123", null, Now, null), Now) → marked.

[Fact] public void AMarkedWebOrder_KeepsThePanelsData_AndTakesOnlyAnEmptyParcelField()
// Imported(); Edit(address "Yeni adres", markUpdated irrelevant); ApplyChannel(Channel(address: "Eski adres",
// shipment: new("Yurtiçi", "999", "link", Now, null))) → AddressLine == "Yeni adres", TrackingNumber == "999";
// RecordShipment(new("Aras","123",...)) then ApplyChannel(shipment "Yurtiçi","999") → Carrier "Aras", TrackingNumber "123".

[Fact] public void AMarkedWebOrder_FollowsIkasForwardToReturned_AndIkasCancelCancelsIt()
// marked; ApplyChannel(status: Returned, shipment without ReturnedAt) → Status Returned;
// another marked; ApplyChannel(status: Cancelled) → Status Cancelled, CancelledAt set.

[Fact] public void AWebOrderCancelledInThePanel_StaysCancelled_UnmarkedOrNot()
// Imported(); Cancel(Now) → success, MarkedUpdatedAt null; ApplyChannel(status: Open, newer ChangedAt) →
// Status Cancelled, ChannelStatus Open.

[Fact] public void AnUnmarkedWebOrder_FollowsIkasEntirely()
// Imported(); Edit(...) then SetMarkedUpdated(false); ApplyChannel(newer, address "ikas adres") → AddressLine == "ikas adres".

[Fact] public void EverySyncTurn_WritesIkasOwnStatus()
// marked and unmarked: ApplyChannel(status: Shipped) → ChannelStatus == Shipped.
```

Replace `APaymentChange_IsOneStep_AndAWebOrderRefusesIt` (line ~313) — a web order no longer refuses it.

- [ ] **Step 2: Run, expect FAIL** — same filter as Task 1.
- [ ] **Step 3: Implement** the members above in `TrackedOrder.cs`. `StatusOf` stays the one derivation of a parcel's
  status; add `private static int Rank(TrackedOrderStatus)` for "the further of".
- [ ] **Step 4: Run, expect PASS.**
- [ ] **Step 5: Checkpoint.**

---

### Task 3: Commands, filter and DTOs follow the order-level mark and web editing

**Files:**
- Modify: `src/backend/Application/OrderTracking/Common/TrackedOrderForm.cs` (drop `TrackedOrderLineRequest.MarkUpdated`)
- Modify: `src/backend/Application/OrderTracking/Common/TrackedOrderLineDrafts.cs` (drop `MarkUpdated`; keep
  `ExternalLineId: before?.ExternalLineId` on both draft paths)
- Modify: `src/backend/Application/OrderTracking/Orders/UpdateTrackedOrder/UpdateTrackedOrderCommand.cs` (+ validator)
- Modify: `.../UpdatePayment/UpdateTrackedOrderPaymentCommand.cs`, `.../RecordShipment/RecordTrackedOrderShipmentCommand.cs`,
  `.../CancelTrackedOrder/CancelTrackedOrderCommand.cs` (doc comments only — the guards were the domain's)
- Create: `src/backend/Application/OrderTracking/Orders/MarkUpdated/MarkTrackedOrderUpdatedCommand.cs`
- Modify: `src/backend/Application/OrderTracking/Common/TrackedOrderFilter.cs` (`UpdatedOnly` → `o.MarkedUpdatedAt != null`,
  no longer a piece filter; remove it from `NarrowsThePiece` and `Piece`)
- Modify: `src/backend/Application/OrderTracking/Common/OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`,
  `Orders/GetTrackedOrder/GetTrackedOrderQuery.cs`
- Modify: `src/backend/Api/Endpoints/OrderTracking.cs` (one endpoint for the new command)
- Test: `src/backend/Tests/OrderTracking/TrackedOrderListFilterTests.cs`, new `src/backend/Tests/OrderTracking/WebOrderEditTests.cs`

**Interfaces:**
- Consumes: Task 2's `Edit(...)`, `SetMarkedUpdated`, `ChannelStatus`.
- Produces:
  - `UpdateTrackedOrderCommand`: + `decimal? Total` (web only; validator `InclusiveBetween(0, MaxMoney)` when set),
    + `bool MarkUpdated`. Handler: no `IsManual` refusal; customer-record work (`CustomerChangeUnstated`,
    `LinkCustomerAsync`, `Recount`) only when `order.IsManual`.
  - `public sealed record MarkTrackedOrderUpdatedCommand(int Id, bool Marked) : ICommand, ITenantScoped;` —
    endpoint `PUT /api/OrderTracking/orders/{id}/marked-updated`, method name `MarkTrackedOrderUpdated`, same policy
    as the payment endpoint.
  - `TrackedOrderLineDto`: `MarkedUpdatedAt` removed.
  - `TrackedOrderListItemDto`: + `DateTimeOffset? MarkedUpdatedAt`, + `IReadOnlyList<OrderLinkDto> Duplicates`
    (filled in Task 5; `[]` until then).
  - `TrackedOrderDetailDto`: + `TrackedOrderStatus? ChannelStatus`, + `DateTimeOffset? DuplicateDismissedAt`
    (null until Task 5).

- [ ] **Step 1: Write the failing tests**

```csharp
// TrackedOrderListFilterTests.cs — replaces UpdatedOnly_IsAPieceFilter
[RequiresDockerFact]
public async Task UpdatedOnly_FindsMarkedOrders()
// two orders, one SetMarkedUpdated(true) → GetTrackedOrdersQuery { UpdatedOnly = true } returns only it,
// and its item's MarkedUpdatedAt == Now.

// WebOrderEditTests.cs (SqlServerFixture, a web order imported with one catalogue piece carrying ExternalLineId "L1")
[RequiresDockerFact]
public async Task AWebOrderEdited_KeepsItsIkasLineId_AndTotal()
// UpdateTrackedOrderCommand on it (same piece Id, new letters, Total 1376.55m) → success; line.ExternalLineId == "L1";
// order.Total == 1376.55m; order.MarkedUpdatedAt not null; order.CustomerId stays null.

[RequiresDockerFact]
public async Task MarkTrackedOrderUpdated_SetsAndClears()
```

- [ ] **Step 2: Run, expect FAIL** — `--filter "FullyQualifiedName~TrackedOrderListFilterTests|FullyQualifiedName~WebOrderEditTests"`.
- [ ] **Step 3: Implement** the interfaces above; fix every other call site the Task 1–2 renames broke
  (`CreateTrackedOrderCommand`, `ResendTrackedOrderCommand`, `ExportTrackedOrdersQuery`, tests).
- [ ] **Step 4: Run, expect PASS**, then the whole `OrderTracking` test folder:
  `--filter "FullyQualifiedName~KuyumSmart.Tests.OrderTracking"` → all green.
- [ ] **Step 5: Checkpoint.**

---

### Task 4: Settings field, the migration

**Files:**
- Modify: `src/backend/Domain/OrderTracking/OrderTrackingSettings.cs` (+ `DuplicateWindowDays`, consts
  `DefaultDuplicateWindowDays = 10`, `DuplicateWindowMin = 1`, `DuplicateWindowMax = 60`; `SetChoices` gains
  `int duplicateWindowDays`)
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs` (+ `DuplicateDismissedAt` property only; behaviour in Task 5)
- Modify: `src/backend/Infrastructure/Data/Configurations/TrackedOrderConfiguration.cs`,
  `OrderTrackingSettingsConfiguration.cs` (`DuplicateWindowDays` `HasDefaultValue(10)`)
- Modify: `Setup/SetOrderChoices/SetOrderChoicesCommand.cs` (+ `int DuplicateWindowDays`) and its validator
  (`InclusiveBetween(1, 60)`), `OrderChoicesDto` (+ `int DuplicateWindowDays`), `GetOrderTrackingSetupQuery.cs`
- Create: migration `OrderMarkAndDuplicates` (command in CLAUDE.md)
- Test: `src/backend/Tests/OrderTracking/OrderTrackingSettingsTests.cs`, new `src/backend/Tests/OrderTracking/OrderMarkMigrationTests.cs`

**Interfaces:**
- Produces: columns `TrackedOrders.MarkedUpdatedAt`, `TrackedOrders.ChannelStatus` (int null),
  `TrackedOrders.DuplicateDismissedAt`, `OrderTrackingSettings.DuplicateWindowDays` (int not null default 10);
  `TrackedOrderLines.MarkedUpdatedAt` dropped.

- [ ] **Step 1: Write the failing tests**

```csharp
// OrderTrackingSettingsTests.cs
[Theory, InlineData(0), InlineData(61)]
public void TheDuplicateWindow_IsBetween1And60(int days)
// SetOrderChoicesCommandValidator → error on DuplicateWindowDays.

// OrderMarkMigrationTests.cs — the fixture DB is already past the migration, so the migration's data step is run on
// two temp tables of the old shape. The migration exposes it as
// `internal static string CarryPieceMarksSql(string orders, string lines)`.
[RequiresDockerFact]
public async Task PieceMarks_CarryToTheOrder_AsTheEarliest()
// CREATE #o(Id int, MarkedUpdatedAt datetimeoffset null), #l(TrackedOrderId int, MarkedUpdatedAt datetimeoffset null);
// order 1 with piece marks 10:00 and 09:00, order 2 with none; run CarryPieceMarksSql("#o", "#l")
// → order 1 = 09:00, order 2 = null.
```

- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement**, then `dotnet ef migrations add OrderMarkAndDuplicates ...`. Edit the generated `Up` so it
  is: add the three `TrackedOrders` columns and the settings column → `migrationBuilder.Sql(CarryPieceMarksSql)` →
  drop `TrackedOrderLines.MarkedUpdatedAt`. `CarryPieceMarksSql(orders, lines)` returns
  `UPDATE o SET MarkedUpdatedAt = (SELECT MIN(l.MarkedUpdatedAt) FROM {lines} l WHERE l.TrackedOrderId = o.Id) FROM {orders} o`;
  `Up` calls it with `[TrackedOrders]`, `[TrackedOrderLines]`. `Down` re-adds the line column (marks not carried back).
- [ ] **Step 4: Run, expect PASS**; build Api.
- [ ] **Step 5: Checkpoint.** Do not run `database update` against KuyumSmartTest; the 5123 run uses a throwaway Docker
  DB (memory: build-while-backend-runs).

---

### Task 5: Duplicates — rule, list, filter, Excel, dismiss, customers page

**Files:**
- Create: `src/backend/Application/OrderTracking/Common/OrderDuplicates.cs`
- Modify: `TrackedOrder.cs` (`Result DismissDuplicate(bool dismissed, DateTimeOffset now)`), `OrderEnums.cs`
  (`DuplicateDismissed = 11`, `DuplicateRestored = 12`)
- Create: `src/backend/Application/OrderTracking/Orders/DismissDuplicate/DismissTrackedOrderDuplicateCommand.cs`
- Modify: `TrackedOrderFilter.cs` (+ `bool? DuplicatesOnly`; `Filter(..., int duplicateWindowDays)`),
  `GetTrackedOrdersQuery.cs`, `ExportTrackedOrdersQuery.cs`, `TrackedOrderReadModel.cs`, `GetTrackedOrderQuery.cs`,
  `Customers/GetOrderCustomers/GetOrderCustomersQuery.cs` (+ `bool HasDuplicates` on `OrderCustomerDto`)
- Modify: `src/backend/Api/Endpoints/OrderTracking.cs`
- Test: new `src/backend/Tests/OrderTracking/OrderDuplicatesTests.cs`

**Interfaces:**
- Consumes: Task 4's `DuplicateDismissedAt`, `DuplicateWindowDays`.
- Produces:

```csharp
internal static class OrderDuplicates
{
    /// The owner's window, the default when the tenant has no settings row yet.
    public static Task<int> WindowAsync(IApplicationDbContext context, CancellationToken cancellationToken);

    /// An order that takes part: a new sale, neither cancelled nor returned, not dismissed.
    public static Expression<Func<TrackedOrder, bool>> Counts { get; }

    /// `o` has another counting order of the same CustomerKey, placed within `windowDays` either side, with a piece of
    /// the same ProductName (DB collation). `orders` is context.TrackedOrders.
    public static Expression<Func<TrackedOrder, bool>> HasDuplicate(IQueryable<TrackedOrder> orders, int windowDays);

    /// For each of `orders`, the other orders it is a possible duplicate of (Id, Number, Kind, Status), newest first.
    public static Task<IReadOnlyDictionary<int, IReadOnlyList<OrderLinkDto>>> OfAsync(
        IApplicationDbContext context, IReadOnlyCollection<TrackedOrder> orders, int windowDays, CancellationToken ct);
}
```
  The pair rule (both sides `Counts`, `x.Id != o.Id`, same `CustomerKey`,
  `x.OrderedAt >= o.OrderedAt.AddDays(-windowDays) && x.OrderedAt <= o.OrderedAt.AddDays(windowDays)`,
  `x.Lines.Any(xl => o.Lines.Any(ol => ol.ProductName == xl.ProductName))`) is written once and used by both
  `HasDuplicate` and `OfAsync`.
  - `public sealed record DismissTrackedOrderDuplicateCommand(int Id, bool Dismissed) : ICommand, ITenantScoped;` —
    `PUT /api/OrderTracking/orders/{id}/duplicate-dismissed`, method `DismissTrackedOrderDuplicate`.
  - `TrackedOrderListItemDto.Duplicates` filled by `TrackedOrderReadModel` (`ForAsync` takes the window and calls
    `OfAsync` once per page); `TrackedOrderDetailDto.DuplicateDismissedAt` filled.
  - Excel: the same filter (`DuplicatesOnly`) applies; no new column.

- [ ] **Step 1: Write the failing tests** (`OrderDuplicatesTests`, SqlServerFixture, window 10):

```csharp
[RequiresDockerFact] public async Task TwoOrdersOfOneCustomerAndProduct_WithinTheWindow_AreDuplicates()
// WhatsApp #1 day 0 "Kazımalı Kolye", web #2 day 3 same name+phone+product → each lists the other; DuplicatesOnly returns both.
[RequiresDockerFact] public async Task ShippedOrders_StillCount()
[RequiresDockerFact] public async Task OutsideTheWindow_OrAnotherProduct_OrAnotherPhone_IsNot()
// day 11 → none; same day other product → none; same name other phone → none.
[RequiresDockerFact] public async Task CancelledReturnedResentRepairedOrDismissed_NeverCount()
// each of: Cancel(); returned parcel; ResendOf(returned); Enter(repairOf delivered); DismissDuplicate(true) →
// the remaining order shows no duplicate.
[RequiresDockerFact] public async Task ADismissal_IsUndone()
// DismissDuplicate(false) → flagged again; history has DuplicateDismissed then DuplicateRestored.
[RequiresDockerFact] public async Task TheCustomersPage_FlagsACustomerWithDuplicates()
// OrderCustomerDto.HasDuplicates true for the record whose WhatsApp order or same-key web order is flagged.
[RequiresDockerFact] public async Task TheOwnersWindow_IsUsed()
// settings window 2 → orders 3 days apart are not duplicates.
```

- [ ] **Step 2: Run, expect FAIL** — `--filter "FullyQualifiedName~OrderDuplicatesTests"`.
- [ ] **Step 3: Implement.** `HasDuplicates` on the customers page: `context.TrackedOrders.Any(o => (o.CustomerId == c.Id
  || (o.Channel == OrderChannel.Web && o.CustomerKey == c.Key)) && hasDuplicate(o))` with the expression from
  `HasDuplicate` (use `.AsQueryable().Where(...)`, LINQKit is not in the project — compose with `Any(expr)` on the
  `IQueryable`).
- [ ] **Step 4: Run, expect PASS**; then the whole `OrderTracking` folder green.
- [ ] **Step 5: Checkpoint.**

---

### Task 6: Localization, API client

**Files:**
- Modify: `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` (validator names:
  `PropertyName.DuplicateWindowDays`, `PropertyName.Total`)
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json` — keys (tr shown; en/de translated):
  - `orderTracking.event.OrderMarkedUpdated`: "Güncellendi olarak işaretlendi"
  - `orderTracking.event.OrderUnmarkedUpdated`: "Güncellendi işareti kaldırıldı"
  - `orderTracking.event.DuplicateDismissed`: "Mükerrer uyarısı kapatıldı"
  - `orderTracking.event.DuplicateRestored`: "Mükerrer uyarısı geri getirildi"
  - `orderTracking.web.marksOnSave`: "Kaydedince sipariş 'Güncellendi' olur: ikas bu siparişin bilgilerini artık değiştirmez."
  - `orderTracking.web.markedExplain`: "ikas bu siparişin bilgilerini değiştirmez. Boş kargo bilgisini doldurur, ikas'taki iptal siparişi iptal eder."
  - `orderTracking.web.cancelOnIkas`: "Bu sipariş ikas'ta da iptal edilmeli"
  - `orderTracking.field.total`: "Tutar"
  - `orderTracking.duplicate.icon`: "Mükerrer olabilir: {{numbers}}"
  - `orderTracking.duplicate.filter`: "Mükerrerler"
  - `orderTracking.duplicate.dismiss`: "Bu mükerrer değil"
  - `orderTracking.duplicate.restore`: "Mükerrer uyarısını geri getir"
  - `orderTracking.duplicate.explain`: "Aynı ad, telefon ve ürünle, en fazla {{days}} gün arayla verilmiş siparişler; kargolanmış olanlar da. İptal, iade, yeniden sevk, tamir ve 'Bu mükerrer değil' denenler sayılmaz."
  - `orderTracking.settings.duplicateWindow`: "Mükerrer aralığı (gün)"
  - `orderTracking.list.updatedOnly` stays "Güncellenenler"; `orderTracking.field.markUpdated` stays "Güncellendi".
- Regenerate: `src/angular/src/app/core/api/` from a 5123 build of the working tree (memory: regen recipe, restore
  unchanged files' line endings).

- [ ] **Step 1:** add the keys; `node -e` JSON parse of the 6 files → no error.
- [ ] **Step 2:** regen; `git diff --stat src/angular/src/app/core/api` shows only the models/services these tasks changed.
- [ ] **Step 3:** `cd src/angular; npx tsc -p tsconfig.app.json --noEmit` → the errors listed are only Task 7–9 call
  sites (record them in the ledger).
- [ ] **Step 4: Checkpoint.**

---

### Task 7: Entry form — one order switch, web mode, the warning

**Files:**
- Modify: `src/angular/src/app/features/order-tracking/order-entry/order-entry.ts`, `order-entry.html`
- Create: `src/angular/src/app/features/order-tracking/order-entry/web-edit.ts` (+ `web-edit.spec.ts`)

**Interfaces:**
- Consumes: `UpdateTrackedOrderCommand.total`, `.markUpdated`; `TrackedOrderDetailDto.isManual`,
  `order.markedUpdatedAt`.
- Produces (`web-edit.ts`, pure functions):
  - `export function markSwitchState(isWeb: boolean, dirty: boolean, held: boolean): { on: boolean; locked: boolean }`
    — web + dirty → `{ on: true, locked: true }`; otherwise `{ on: held, locked: false }`.
  - `export function marksOnSave(isWeb: boolean, dirty: boolean, markedBefore: boolean): boolean` — the warning line
    shows: web, dirty, not marked before.

- [ ] **Step 1: Write the failing spec** `web-edit.spec.ts`:

```ts
it('a changed web order is marked and the switch cannot be turned off', () =>
  expect(markSwitchState(true, true, false)).toEqual({ on: true, locked: true }));
it('a WhatsApp order keeps what the tenant set', () =>
  expect(markSwitchState(false, true, false)).toEqual({ on: false, locked: false }));
it('a web order with no change may be handed back to ikas', () =>
  expect(markSwitchState(true, false, true)).toEqual({ on: true, locked: false }));
it('warns only on a changed web order not yet marked', () => {
  expect(marksOnSave(true, true, false)).toBe(true);
  expect(marksOnSave(true, true, true)).toBe(false);
  expect(marksOnSave(false, true, false)).toBe(false);
});
```

- [ ] **Step 2: Run, expect FAIL** — `cd src/angular; npx ng test --include src/app/features/order-tracking/order-entry/web-edit.spec.ts --watch=false`.
- [ ] **Step 3: Implement.**
  - Remove the `!detail.isManual` redirect; a web order loads into the form.
  - Draft: per-line `markUpdated` / `markedUpdatedAt` removed; draft gains `markUpdated: boolean` and `total: number | null`.
  - The order switch sits beside "Acil" (edit only); its state from `markSwitchState(isWeb, form dirty, draft.markUpdated)`.
  - Web order: a "Tutar" `p-inputnumber` (currency TRY) replaces the computed total; piece price boxes hidden; the
    customer's own web note shown read-only; the customer-record clash dialog and "N. sipariş" lookup skipped
    (no record for a web customer).
  - The warning line `orderTracking.web.marksOnSave` under the save button when `marksOnSave(...)`.
  - Save sends `total` (web only) and `markUpdated`.
- [ ] **Step 4: Run, expect PASS**; `npx ng test --include src/app/features/order-tracking --watch=false` all green.
- [ ] **Step 5: Checkpoint.**

---

### Task 8: Order drawer — web buttons, payment confirm, mark switch, cancel warning, duplicates

**Files:**
- Modify: `order-detail/order-detail.html`, `order-detail.ts`, `order-payment-panel.ts` (+ `order-payment-panel.spec.ts`),
  `order-dialogs.ts` (shipment dialog: the warning line on a web order)
- Create: `src/angular/src/app/features/order-tracking/duplicate-icon.ts` (+ spec)

**Interfaces:**
- Consumes: `markTrackedOrderUpdated`, `dismissTrackedOrderDuplicate` (generated), `detail.channelStatus`,
  `detail.duplicateDismissedAt`, `order.duplicates`, `order.markedUpdatedAt`.
- Produces:
  - `<app-duplicate-icon [duplicates]="o.duplicates" />` — standalone component: renders nothing for `[]`; else a
    `pi pi-clone` icon in the warning colour with `pTooltip` `orderTracking.duplicate.icon` (numbers joined "#1006, #1010")
    and an `aria-label` with the same text.
  - `OrderPaymentPanel`: input `confirmFirst = input(false)`; when true, a change asks `ConfirmDialogHelper` with
    `orderTracking.web.marksOnSave` before saving; cancelled → the control returns to what the order holds.

- [ ] **Step 1: Write the failing specs**:

```ts
// duplicate-icon.spec.ts
it('shows nothing without duplicates'); // [] → no element with role img / no .pi-clone
it('names the other orders in its label'); // [{number:1006},{number:1010}] → aria-label contains '#1006, #1010'
// order-payment-panel.spec.ts
it('asks before the first change of an unmarked web order, and keeps the value when declined');
it('saves without asking on a WhatsApp order'); // existing behaviour kept
```

- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement.**
  - Edit ("Güncelle") and "Kargo bilgisi" buttons for both channels while the order is open (drop `@if (d.isManual)`).
  - Payment panel `[editable]="true"`, `[confirmFirst]="!d.isManual && !o.markedUpdatedAt"`.
  - Shipment dialog: the `orderTracking.web.marksOnSave` line on an unmarked web order.
  - "Güncellendi" `p-toggleswitch` beside "Acil", saved on the tap via `markTrackedOrderUpdated`; on a marked web order
    an `app-explain` with `orderTracking.web.markedExplain`.
  - "Siparişi iptal et" for both channels; on a web order the confirm text adds `orderTracking.web.cancelOnIkas`.
    A web order cancelled while `channelStatus !== 'Cancelled'` shows a `p-message severity="warn"` with
    `orderTracking.web.cancelOnIkas` (fact only).
  - The "Güncellendi" mark shown once by the status tags (`p-tag` info, `pi pi-pencil`, date `dd.MM`).
  - Duplicates: `app-duplicate-icon` by the order number; the other orders as links that open them in the drawer;
    "Bu mükerrer değil" / "Mükerrer uyarısını geri getir" (`dismissTrackedOrderDuplicate`). The history renders the four
    new event kinds.
- [ ] **Step 4: Run, expect PASS** (`order-tracking` folder).
- [ ] **Step 5: Checkpoint.**

---

### Task 9: List, customers page, customer drawer, settings

**Files:**
- Modify: `order-list/order-list.html`, `order-list.ts`
- Modify: `customer-list/customer-list.html`, `customer-drawer/customer-drawer.html`
- Modify: `order-settings/choices-tab/choices-tab.ts` (+ spec)

- [ ] **Step 1: Write the failing spec** (`choices-tab.spec.ts`): `it('saves the duplicate window with the lists')` —
  the save call carries `duplicateWindowDays` from the number box; a value outside 1–60 disables save.
- [ ] **Step 2: Run, expect FAIL.**
- [ ] **Step 3: Implement.**
  - List: the per-piece "Güncellendi" tag moves to the order (desk row and phone head, same tag + date);
    `app-duplicate-icon` beside the order number (desk and phone); a "Mükerrerler" switch beside "Aranacaklar" with
    `app-explain` (`orderTracking.duplicate.explain`, `days` from setup choices), query param `duplicates=1`,
    `DuplicatesOnly` sent to the list and the Excel.
  - Customers page: `app-duplicate-icon`-style icon when `hasDuplicates` (tooltip `orderTracking.duplicate.filter`),
    its tap opens the order list with `customer` + `duplicates=1`.
  - Customer drawer: `app-duplicate-icon` on each order row.
  - Settings "Hazır seçenekler": one `p-inputnumber` (1–60, default from setup) with `app-explain`, saved with the tab.
- [ ] **Step 4: Run, expect PASS**; then `npm run lint`, `npm run build`, `TZ=UTC npx ng test --watch=false`.
- [ ] **Step 5: Checkpoint.**

---

### Task 10: Docs, full verification, browser check

**Files:**
- Modify: `docs/order-tracking/ORDER-TRACKING.md` — field ownership (the mark is the lock; what ikas still writes on a
  marked order), the duplicate rule (counts / does not count, the window setting), the panel cancel of a web order.
  Run the `update-reference` skill.

- [ ] **Step 1:** backend `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt` with Docker running
  → all pass, none skipped for Docker.
- [ ] **Step 2:** frontend `cd src/angular; npm run lint; npm run build; TZ=UTC npx ng test --watch=false` → all pass.
- [ ] **Step 3:** browser check on 5123 + 4300 against a throwaway DB copy or KuyumSmartTest after the user applies
  the migration (ask which), at 375×667 and 1440, muted: edit a web order (Tutar, address) → warning shown, saved,
  "Güncellendi" on; payment change on an unmarked web order asks first; Kargo bilgisi on a web order; cancel a web
  order → ikas warning; two orders of one customer and product → icon on list, drawer, customers page, customer
  drawer; "Bu mükerrer değil" removes it; window setting changes the result.
- [ ] **Step 4:** list every changed file in the closing summary.
