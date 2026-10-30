# Sipariş Takip Round 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ünal Bey's second round on the Sipariş Takip panel — one row per piece, parcel state beside the piece's stage, batch stage changes, date / call-back / payment filters, WhatsApp customers with a return warning, resend and repair as new orders, and a per-piece "Güncellendi" mark.

**Architecture:** Everything lives in the existing OrderTracking slice: `Domain/OrderTracking` (entities), `Application/OrderTracking` (commands/queries, the shared list filter `TrackedOrderFilterExtensions`, the read model `TrackedOrderReadModel`), `Api/Endpoints/OrderTracking.cs`, and `src/angular/src/app/features/order-tracking`. Each task is a vertical slice — domain → migration → handler → endpoint → regenerated client → screen — and leaves the app building and green.

**Tech Stack:** .NET 10 / C# 14, EF Core (SQL Server), FluentValidation, xUnit (SQL tests need Docker); Angular 22 zoneless, Signal Forms, PrimeNG 22.1.3, Tailwind v4, Vitest, Orval.

**Spec:** [docs/superpowers/specs/2026-10-22-order-tracking-round-2-design.md](../specs/2026-10-22-order-tracking-round-2-design.md) — read it and [docs/order-tracking/ORDER-TRACKING.md](../../order-tracking/ORDER-TRACKING.md) before any task. Goal numbers (G1…G11) below are the spec's.

## Global Constraints

- **Never commit.** The user's standing rule: "ben demeden commitleme". Each task ends with its files listed and left uncommitted; never `git add`, `git switch`, or stash.
- **Every order typed in the panel is a WhatsApp order**; a web order's ikas-owned fields are never editable and nothing is written to ikas.
- **Ports:** 5122 and 4201 are the user's — never stop or reuse them. Test backends run on 5123 (`ASPNETCORE_ENVIRONMENT=Development`, from `src/backend/Api` as cwd, dll from `--artifacts-path src/backend/Tests/bin/alt`), closed by PID afterwards. Check `Hosting environment: Development` in its log before sending any request.
- **Build while something holds `bin/`:** `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt`; tests with `--artifacts-path src/backend/Tests/bin/alt2`.
- **Regenerating the client after a contract change** (never hand-edit `core/api`): build to `alt`, run the dll on 5123, copy `src/angular/src/app/core/api` to the scratchpad, run `npx orval --config orval.alt.config.ts` from `src/angular` (a throwaway config spreading `orval.config` with `input.target` = `http://localhost:5123/openapi/v1.json`, deleted after), then restore line endings with the scratchpad's `restore-eol.mjs <copy> src/app/core/api`. `git status --short src/angular/src/app/core/api` must list only the real changes.
- **Migrations:** `dotnet ef migrations add <Name> --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations`. Additive only; no backfill of old rows (no legacy compat — test rows stay as they are).
- **Translations:** every new string in all six files — `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json` and `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`.
- **UI rules:** mobile-first, verified at 375×667; states are never hidden at a narrow width (stack them); no dialog opened over the order drawer except a confirm; help text is `<app-explain>`, two short sentences; PrimeNG first — check the component in the PrimeNG MCP (`get_component` / `get_example`) before using it. Installed PrimeNG is 22.1.3, and the MCP docs can be ahead of it (InputTags' `inputId` is in the docs, not in 22.1.3). Check `node_modules/primeng/types/*.d.ts` when an input is missing.
- **Done per task:** `dotnet build` 0 errors; the task's tests green; `cd src/angular; npx eslint src/app/features/order-tracking` clean; `npm run build` clean.

## Review Focus

1. **A cancelled order inside a batch** (G6): ticking pieces of a cancelled order with others must move the others and say how many were skipped — never fail the whole batch. Test in Task 5.
2. **An order whose pieces span two list pages** cannot happen: paging stays by order, and every piece of a paged order is shown (G3). Test in Task 3: a 3-piece order on a page of size 1 yields 3 piece rows and `totalCount` counts orders.
3. **The same customer typed with a different case or Turkish marks** ("Gönül polat" / "GÖNÜL POLAT") is one customer; the same phone with another name is not (G10). Test in Task 8.
4. **A second resend of the same returned order** (double tap, two tabs) yields 409, never two orders (G9). Test in Task 11, including a race through the unique index.
5. **Editing a marked piece with the switch off** keeps the mark (G11: "hiç kalkmasın"). Test in Task 12.

---

### Task 1: The WhatsApp phone is read, and the page is never machine-translated (G1, G2)

**Files:**
- Modify: `src/backend/Application/OrderTracking/Places/AddressParser.cs` (`Parse`, first lines)
- Modify: `src/angular/src/index.html`
- Test: `src/backend/Tests/OrderTracking/AddressParserTests.cs`

**Interfaces:** none new.

- [ ] **Step 1: Write the failing test** in `AddressParserTests`:

```csharp
[Fact]
public void APhoneCopiedFromWhatsApp_IsRead()
{
    // WhatsApp writes a number with no-break spaces and direction marks around it.
    var parsed = AddressParser.Parse(
        "Kemal Aksoy\n\nÇınarlı mahallesi göksu sokak no 58 derince kocaeli\n\n‪+90 537 656 58 40‬"
    );

    Assert.Equal("+905376565840", parsed.Phone);
    Assert.Equal("Kocaeli", parsed.City);
    Assert.Equal("Derince", parsed.District);
    Assert.Equal("Çınarlı mahallesi göksu sokak no 58", parsed.AddressLine);
    Assert.DoesNotContain(AddressWarning.PhoneMissing, parsed.Warnings);
}
```

- [ ] **Step 2: Run it and see it fail:** `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt2 --filter "FullyQualifiedName~AddressParserTests"`. Expected: FAIL, `parsed.Phone` is null.
- [ ] **Step 3: Implement.** At the top of `Parse`, before the `\r`/`\t` replace, fold every Unicode space separator (`\p{Zs}`: U+00A0, U+202F, U+2007 …) to `' '` and remove the format marks U+200E, U+200F, U+202A–U+202E, U+2066–U+2069 and U+FEFF. Use one `[GeneratedRegex]` per job, beside the existing ones.
- [ ] **Step 4: Run the whole `AddressParserTests` class.** Expected: all PASS, the old shapes included.
- [ ] **Step 5:** In `src/angular/src/index.html` set `<html lang="tr" translate="no">` (keep the existing `lang`) and add `<meta name="google" content="notranslate" />` in `<head>`. `npm run build` clean.

---

### Task 2: The day a piece entered its stage, and a WhatsApp parcel that came back (G4 data)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrderLine.cs`, `TrackedOrder.cs` (`OrderShipment`, `RecordShipment`, `StatusOf`, `SetShipment`, `SetLineStage`)
- Modify: `src/backend/Application/OrderTracking/Orders/RecordShipment/RecordTrackedOrderShipmentCommand.cs` + its validator
- Modify: `src/backend/Application/OrderTracking/Common/OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`, `Orders/GetTrackedOrder/*` (detail)
- Create: migration `OrderReturnsAndStageDays`
- Modify: `src/angular/src/app/features/order-tracking/order-detail/order-dialogs.ts` (shipment dialog), `order-detail.html` (parcel section)
- Test: `src/backend/Tests/OrderTracking/TrackedOrderTests.cs`

**Interfaces:**
- Produces: `TrackedOrderLine.StageSetAt : DateTimeOffset?`; `TrackedOrder.ReturnedAt : DateTimeOffset?`; `OrderShipment(..., DateTimeOffset? DeliveredAt, DateTimeOffset? ReturnedAt = null)` (new last positional member, default null so the ikas translator's calls stay valid); `RecordTrackedOrderShipmentCommand(int OrderId, string? Carrier, string? TrackingNumber, DateOnly? ShippedOn, DateOnly? DeliveredOn, DateOnly? ReturnedOn)`; `TrackedOrderLineDto.StageSetAt : DateTimeOffset?` (appended); `TrackedOrderDetailDto.ReturnedAt : DateTimeOffset?` (after `DeliveredAt`).

- [ ] **Step 1: Write the failing tests** in `TrackedOrderTests`:
  - `SettingAStage_StampsTheDay_AndClearingItClearsIt`: `Typed()` order, `SetLineStage(1, 7, "P18", Now)` → `line.StageSetAt == Now`; `SetLineStage(1, null, null, Now.AddDays(1))` → `line.StageSetAt` is null.
  - `ATypedParcelThatCameBack_IsReturned`: `RecordShipment(new OrderShipment("DHL", "123", null, Now, null, Now.AddDays(3)), Now)` → `Status == TrackedOrderStatus.Returned`, `ReturnedAt == Now.AddDays(3)`, and the last event is `ShipmentUpdated` with detail `"Returned"`.
- [ ] **Step 2: Run them and see them fail** (`--filter "FullyQualifiedName~TrackedOrderTests"`). Expected: compile error / FAIL.
- [ ] **Step 3: Implement.**
  - `TrackedOrderLine.SetStage(int? stageId, DateTimeOffset now)` sets `StageSetAt = stageId is null ? null : now`. `TrackedOrder.SetLineStage` passes `now`.
  - `StatusOf`: `ReturnedAt` → `Returned` (checked first), then `Delivered`, then `Shipped`, then `Open`.
  - `SetShipment` copies `ReturnedAt`. `TrackedOrder.ReturnedAt` is a property with a private setter.
- [ ] **Step 4:** Command and validator. Map `ReturnedOn?.AtTenantMidnight()`. Validator: `ReturnedOn >= ShippedOn` when both are set; `DeliveredOn` and `ReturnedOn` are never both set — a 400 on `ReturnedOn` with the new key `Validation.OrderTracking.Shipment.DeliveredAndReturned` ("Bir paket hem teslim edilip hem iade gelemez."). Add `PropertyName.ReturnedOn` ("İade geldiği gün").
- [ ] **Step 5:** DTOs. `TrackedOrderReadModel.Line` passes `line.StageSetAt`; the detail passes `order.ReturnedAt`.
- [ ] **Step 6:** Migration `OrderReturnsAndStageDays`: two nullable `datetimeoffset` columns. Run the tests: PASS.
- [ ] **Step 7:** Regenerate the client. Shipment dialog: a third date, "İade geldiği gün" (`returnedOn`, `minDate` = shipped day, the same `app-date-presets [days]="[0, -1, -2]"`); `deliveredOn` and `returnedOn` disable each other while either is set. Drawer parcel section: show "İade geldi · dd.MM.yyyy" when `returnedAt` is set. Drawer pieces: the stage reads "P18 · 18.10" (`stageSetAt | date: 'dd.MM'`).
- [ ] **Step 8:** `npx ng test --include "src/app/features/order-tracking/**/*.spec.ts"` green (fix `order-dialogs.spec.ts` for the new field), eslint and build clean.

---

### Task 3: One row per piece, the order merged across them, parcel state beside the stage (G3, G4 screen)

**Files:**
- Modify: `src/backend/Application/OrderTracking/Common/OrderTrackingDtos.cs` (`TrackedOrderLineDto`), `TrackedOrderReadModel.cs` (`ListItem`, `Line`)
- Create: `src/angular/src/app/features/order-tracking/order-list/piece-rows.ts` (+ `piece-rows.spec.ts`)
- Modify: `order-list/order-list.ts`, `order-list/order-list.html`
- Test: `src/backend/Tests/OrderTracking/TrackedOrderListFilterTests.cs`

**Interfaces:**
- Produces: `TrackedOrderLineDto.IsMatch : bool` (appended; true for a piece the filters or the letters chose, false everywhere else, the detail and the Excel included). `ListItem` keeps today's order of pieces (matched first).
- Produces (frontend): `interface PieceRow { order: TrackedOrderListItemDto; line: TrackedOrderLineDto; lineIndex: number; pieceCount: number }` and `pieceRows(orders: readonly TrackedOrderListItemDto[]): PieceRow[]` in `piece-rows.ts` — one row per line, in the order's line order (an order always has a line; one with none yields no row).

- [ ] **Step 1: Write the failing backend test** `AMatchedPiece_IsMarked_AndTheOthersAreStillListed`: with Bileklik as the kind filter, Emel's order lists both pieces, the bracelet with `IsMatch == true` and the necklace with `false`; with no filter, every `IsMatch` is false.
- [ ] **Step 2:** See it fail, then implement (`Line(line, bool isMatch = false)`; `ListItem` passes `matching?.ContainsKey(l.Id) == true`). PASS.
- [ ] **Step 3: Write the failing frontend test** `piece-rows.spec.ts`: two orders (2 lines, 1 line) → 3 rows; the first order's rows have `lineIndex` 0 and 1 and `pieceCount` 2; order and line order are kept. Add the backend test `APage_HoldsWholeOrders`: with `PageSize = 1`, the page's one order carries all its pieces and `TotalCount` counts orders, not pieces.
- [ ] **Step 4:** Implement `pieceRows` and make the test pass.
- [ ] **Step 5: Desk table.** `p-table [value]="rows()"` with `rows = computed(() => pieceRows(this.orders.items()))`, `rowGroupMode="rowspan"`, `groupRowsBy="order.id"`. Paging stays the orders' own: `[totalRecords]`, `[(first)]` and `[(rows)]` stay bound to `orders`. Columns:
  - Per order, spanned with `[attr.rowspan]="rowspan"` when `rowgroup`: No, Sipariş tarihi, Müşteri, **Kargo durumu** (the status tag plus the "Sevk gecikme" days when Open), Toplam.
  - Per piece: Ürün (picture, name, letters, values) and Üretim aşaması (the tag plus "· dd.MM" from `stageSetAt`).
  - A matched piece gets a left accent (`border-s-2 border-primary`) and keeps its place.
  - The row click still opens the order.
  - Before wiring, check `get_example table rowspangrouping` in the PrimeNG MCP and `validate_usage`.
- [ ] **Step 6: Phone list.** One block per order: the header line (number, customer, urgent, delay) plus a **parcel-state tag that is always shown**, then one line per piece with its picture, name, letters, and its stage tag with the day. Drop the old "stage OR status" branch and `lineSummary`'s "+N".
- [ ] **Step 7: Check** at 375×667 and at 1440 against KuyumSmartTest on 5123 (a multi-piece order, a piece filter). Assert there is no sideways scroll, including `.p-datatable-table-container` scrollWidth == clientWidth, and look at the screenshots. Lint, build and ng tests green.

---

### Task 4: Date filter on the list (G5)

**Files:**
- Modify: `src/backend/Application/OrderTracking/Common/TrackedOrderFilter.cs`, `Orders/GetTrackedOrders/GetTrackedOrdersQuery.cs` + `GetTrackedOrdersQueryValidator.cs`, `Orders/ExportTrackedOrders/ExportTrackedOrdersQuery.cs` (+ its validator if it has one; else add `ExportTrackedOrdersQueryValidator.cs`)
- Modify: `order-list/order-list.ts`, `order-list/order-list.html`
- Test: `TrackedOrderListFilterTests.cs`

**Interfaces:**
- Produces: `ITrackedOrderFilter.From : DateOnly?`, `ITrackedOrderFilter.To : DateOnly?` — tenant days, matched as `OrderedAt >= From.AtTenantMidnight() && OrderedAt < To.AddDays(1).AtTenantMidnight()`; validators call `this.ApplyDateRangeRules(x => x.From, x => x.To, localizer)`.

- [ ] **Step 1: Write the failing test** `TheOrderDay_IsTheTenantsDay`: an order at 2026-10-20 21:30 UTC (00:30 on the 21st in Istanbul) is found with `From = To = 2026-10-21` and not with `2026-10-20`.
- [ ] **Step 2:** See it fail; implement both filter lines with `WhereIf`; PASS. Add `RangeBackwards_IsRefused` to the validator tests (`To < From` → error on `To`).
- [ ] **Step 3:** Regenerate the client. In the panel, before "Kargo durumu", add the Faturalar picker: `datePresetOptions(['all', 'today', 'week', 'month', 'custom'] as const, this.t)` in a `p-selectbutton` (with `[pt]="{ root: { class: 'flex flex-wrap' } }"`), and a range `p-datepicker` shown for `custom`. Send `...presetWindow(preset, from, to)` mapped to `From`/`To`.
  - **Unlike the invoice list, the preset is part of `Filters`** (`period: ListPreset`, `from`, `to`; default `'all'`). The spec makes it a filter like the others: counted on the badge, reset by "Temizle", in the address as `period`, `from`, `to`. This deliberately departs from frontend.md's "a period picker is the list's tab": the list has no tabs any more.
  - The Excel uses the same `question()`.
- [ ] **Step 4:** 375×667 check: pick "Bu ay" and see the request carry `From`/`To` and the badge count; "Temizle" drops it.

---

### Task 5: Tick pieces, set one stage (G6)

**Files:**
- Create: `src/backend/Application/OrderTracking/Orders/SetLinesStage/SetTrackedOrderLinesStageCommand.cs`, `SetTrackedOrderLinesStageCommandValidator.cs`
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs` (new `SetLinesStage`), `OrderTrackingErrors.cs` if a new error is needed, `Api/Endpoints/OrderTracking.cs` (staff group)
- Modify: `order-list/order-list.ts`, `order-list/order-list.html`
- Test: `src/backend/Tests/OrderTracking/TrackedOrderTests.cs`, new `src/backend/Tests/OrderTracking/SetLinesStageTests.cs` (SQL)

**Interfaces:**
- Produces: `TrackedOrder.SetLinesStage(IReadOnlyCollection<int> lineIds, int? stageId, string? stageName, DateTimeOffset now) : Result<int>`. It returns how many of this order's lines moved, records **one** `StageChanged` event per order with detail `"{name1}, {name2} → {stage or -}"`, and fails `Cancelled` for a cancelled order.
- Produces: `SetTrackedOrderLinesStageCommand(IReadOnlyList<int> LineIds, int? StageId) : ICommand<SetLinesStageResult>, ITenantScoped`; `public sealed record SetLinesStageResult(int Moved, int Skipped)`; endpoint `PUT /api/order-tracking/lines/stage` → 200 with the result, handler named `SetTrackedOrderLinesStage`.
- Validator: `LineIds` not empty, at most **200**, distinct, each > 0. A new key `Validation.OrderTracking.LineIds.TooMany` with `{0}`.

- [ ] **Step 1: Write the failing domain test** `SetLinesStage_MovesOnlyTheNamedPieces_InOneStep`: an order with lines 1 and 2; `SetLinesStage([2], 7, "P18", Now)` → line 2 at 7, line 1 untouched, `Result.Value == 1`, exactly one new `StageChanged` event.
- [ ] **Step 2: Write the failing SQL test** `ABatch_SkipsACancelledOrdersPieces_AndMovesTheRest`: two orders, one cancelled; ticking one piece of each gives `Moved 1, Skipped 1`, and the cancelled order's piece is unchanged.
- [ ] **Step 3:** Implement the domain method, then the handler. Stage check as in `SetTrackedOrderLineStageCommand`: an active stage or `StageNotFound`. Load `TrackedOrders.Include(o => o.Lines).Where(o => o.Lines.Any(l => ids.Contains(l.Id)))`; ids the tenant filter hides count as skipped; return `OrderNotFound` when no order holds any of them. One `SaveChangesAsync`. Both tests PASS.
- [ ] **Step 4:** Regenerate the client. Desk table:
  - `selectionMode="multiple"`, `[(selection)]="selected"`, `dataKey="line.id"`;
  - a `<p-tableCheckbox [value]="row" />` cell per piece row and `<p-tableHeaderCheckbox />` in the header;
  - the selection empties whenever the applied criteria or the page change.
- [ ] **Step 5:** Phone: a "Seç" toggle in the list header (`aria-pressed`) turns each piece line into a row with a `p-checkbox`; tapping the line ticks it instead of opening the order.
- [ ] **Step 6:** Action bar, shown while anything is ticked: a sticky bar at the foot of the viewport with "N parça seçili", a `p-select` of the active stages plus "Aşama verilmemiş", and "Uygula". On success: toast "N parça P18 oldu" (and "M parça iptal edilmiş siparişte, atlandı" when `Skipped > 0`), clear the selection, refresh the list.
- [ ] **Step 7:** 375×667 and desk check against the test DB (tick two pieces of different orders, apply, read the rows). Lint, build and ng tests green.

---

### Task 6: "Aranacaklar" (G7)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs` (`CallBackOn`, `RecordCall`), `TrackedOrderFilter.cs` (`CallBackDue` and a `today` parameter on `Filter`), `GetTrackedOrdersQuery.cs`, `ExportTrackedOrdersQuery.cs` and their handlers, `OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`
- Create: migration `OrderCallBackDue`
- Modify: `order-list/order-list.ts`, `order-list/order-list.html`
- Test: `TrackedOrderTests.cs`, `TrackedOrderListFilterTests.cs`

**Interfaces:**
- Produces: `TrackedOrder.CallBackOn : DateOnly?` — the **latest** call's call-back day; `RecordCall` sets it to the new call's `callBackOn`, null clearing it. `ITrackedOrderFilter.CallBackDue : bool?`. `Filter(this IQueryable<TrackedOrder>, ITrackedOrderFilter, IApplicationDbContext, DateOnly today)`; due means `CallBackOn != null && CallBackOn <= today`. `TrackedOrderListItemDto.CallBackDue : bool` (appended, computed with the read model's `_today`).

- [ ] **Step 1: Write the failing tests:**
  - `TheLatestCall_DecidesTheCallBack` (domain): a call with 31.10, then one without a day → `CallBackOn` is null.
  - `ADueCallBack_IsFound_AndAFutureOneIsNot` (SQL, `Now` = 2026-10-21): orders with 21.10 and 20.10 are found, one with 25.10 is not.
- [ ] **Step 2:** Implement and run the migration (one nullable `date` column, no backfill); thread `timeProvider.GetTenantToday()` from both handlers into `Filter`. PASS.
- [ ] **Step 3:** Regenerate the client. Panel: a toggle "Aranacaklar" beside "Yalnız acil olanlar" (`callBackDue: true | null`, in the address as `callback=1`). Row: a `pi pi-phone` icon with `sr-only` "Aranacak" at both widths when `callBackDue`.
- [ ] **Step 4:** Check against the test DB: log a call with today's call-back in the drawer, the order appears under the filter with the icon.

---

### Task 7: Payment state on a WhatsApp order, and payment filters (G8)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/OrderEnums.cs` (new `OrderPaymentStatus`), `TrackedOrder.cs` (`PaymentStatus`, `ChangePayment`, `Parts()` includes it), `Common/TrackedOrderForm.cs` (`ITrackedOrderForm.PaymentStatus`), `CreateTrackedOrderCommand.cs`, `UpdateTrackedOrderCommand.cs`, `TrackedOrderFilter.cs`, both list queries, `OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`, `Api/Endpoints/OrderTracking.cs`
- Create: `Application/OrderTracking/Orders/UpdatePayment/UpdateTrackedOrderPaymentCommand.cs` + validator; migration `OrderPaymentStatus`
- Create: `src/angular/src/app/features/order-tracking/order-detail/order-payment-panel.ts` (+ spec)
- Modify: `order-entry/*`, `order-detail/order-detail.*`, `order-list/*`, `order-labels.ts`
- Test: `TrackedOrderTests.cs`, `TrackedOrderListFilterTests.cs`, `order-payment-panel.spec.ts`

**Interfaces:**
- Produces: `enum OrderPaymentStatus { Awaiting = 1, Received = 2 }`; `TrackedOrder.PaymentStatus : OrderPaymentStatus?`; `TrackedOrder.ChangePayment(OrderPaymentMethod? method, OrderPaymentStatus? status, DateTimeOffset now) : Result` — `ChannelOwned` for a web order, `Cancelled` for a cancelled one, one `Edited` step naming the part `"Payment"` only when something changed.
- Produces: `UpdateTrackedOrderPaymentCommand(int Id, OrderPaymentMethod? PaymentMethod, OrderPaymentStatus? PaymentStatus) : ICommand, ITenantScoped`; endpoint `PUT /api/order-tracking/orders/{id}/payment` (staff), handler `UpdateTrackedOrderPayment`.
- Produces: `ITrackedOrderFilter.PaymentMethod : OrderPaymentMethod?`, `ITrackedOrderFilter.PaymentStatus : OrderPaymentStatus?`. `TrackedOrderListItemDto.PaymentStatus` (appended). `ORDER_PAYMENT_STATUSES` in `order-labels.ts`.

- [ ] **Step 1: Write the failing tests:**
  - `APaymentChange_IsOneStep_AndAWebOrderRefusesIt` (domain): setting `BankTransfer` + `Awaiting` on `Typed()` writes one event; the same values again write none; an imported web order returns `ChannelOwned`.
  - `PaymentFilters_FindAwaitedTransfers` (SQL).
- [ ] **Step 2:** Implement the domain, the command and the form field (create and edit carry `PaymentStatus`; `EditManual`/`Enter` take it), the migration (nullable `int`), and the filters. PASS.
- [ ] **Step 3:** Regenerate the client.
  - Entry form: "Ödeme durumu" `p-select` beside "Ödeme yöntemi".
  - Drawer: `OrderPaymentPanel`. For a WhatsApp order it shows two selects that save as they change, are locked while the order is re-read, and revert on refusal (the `order-terms-panel` pattern). For a web order it shows the method read-only and no state.
  - List panel: "Ödeme yöntemi" and "Ödeme durumu" filters.
  - Row: a "Havale bekleniyor" tag when the method is BankTransfer and the state is Awaiting, else "Ödeme bekleniyor" when Awaiting; shown at both widths.
- [ ] **Step 4:** Panel spec: a refused save puts the old value back. 375×667 check.

---

### Task 8: The same WhatsApp customer, "N. sipariş", and the return warning (G10, part 1)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs` (`CustomerKey`, set in `SetCustomer`), `OrderSearchText.cs` (or a new `CustomerKeys.cs` in the same folder)
- Create: `src/backend/Application/OrderTracking/Common/CustomerHistory.cs`; migration `OrderCustomerKey` (column + index `(TenantId, CustomerKey)`)
- Modify: `CreateTrackedOrderCommand.cs`, `UpdateTrackedOrderCommand.cs`, `TrackedOrderFilter.cs` (`CustomerKey` filter), `OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`, `GetTrackedOrder` handler
- Modify: `order-detail/order-detail.html`, `order-list/*`
- Test: `TrackedOrderTests.cs`, new `src/backend/Tests/OrderTracking/CustomerHistoryTests.cs` (SQL)

**Interfaces:**
- Produces: `TrackedOrder.CustomerKey : string` = `$"{phone}|{OrderSearchText.Compact(name)}"` (E.164 phone as stored; max 120; set for both channels). Static `TrackedOrder.KeyOf(string name, string phone)`.
- Produces: `static class CustomerHistory` with `Task<int> NewSalesBeforeAsync(IApplicationDbContext, string key, int? exceptOrderId, CancellationToken)` (WhatsApp, `Kind == NewSale`, not cancelled) and `Task<int> ReturnsAsync(IApplicationDbContext, string key, int? exceptOrderId, CancellationToken)` (any channel, `Status == Returned`).
- Rule: a WhatsApp order's `CustomerOrderCount = NewSalesBefore + 1`, set on create and recomputed on an edit that changes the key. A web order keeps ikas's count.
- Produces: `TrackedOrderDetailDto.CustomerReturnCount : int` (appended); `ITrackedOrderFilter.CustomerKey : string?`; `TrackedOrderListItemDto.CustomerKey : string` (appended).

- [ ] **Step 1: Write the failing tests:**
  - `TheCustomerKey_IgnoresCaseMarksAndSpaces` (domain): "Gönül polat" and "GÖNÜL  POLAT" with the same phone → equal keys; "asdasd" with that phone → a different key.
  - `ASecondOrder_OfTheSameNameAndPhone_IsTheSecond_AndAnotherNameIsTheFirst` (SQL, through the create handler) — today's #903/#917 case.
  - `AReturn_OfTheSameCustomer_IsCounted_InEitherChannel` (SQL).
- [ ] **Step 2:** Implement; the migration adds the column (`nvarchar(120)`, default `''`) and the index. No backfill: old test rows keep `''` until edited (spec: no legacy shims). PASS.
- [ ] **Step 3:** Regenerate the client.
  - Drawer: a warning `p-message severity="warn"`, "Bu müşterinin daha önce N iadesi var", when `customerReturnCount > 0`, with a link to the list filtered by the key.
  - Row and drawer: "N. sipariş" when the count is above 1, as a link to `/order-tracking?customer=<key>`.
  - The list reads `customer` from the address into `Filters.customerKey`; it is shown as a removable chip "Müşteri: <name>" and cleared by "Temizle".
- [ ] **Step 4:** Check #917 on the test DB after editing it once (its key is rebuilt) — it no longer reads "2. sipariş".

---

### Task 9: Earlier customers in the entry form (G10, part 2)

**Files:**
- Create: `src/backend/Application/OrderTracking/Customers/GetOrderCustomers/GetOrderCustomersQuery.cs` + validator
- Modify: `Api/Endpoints/OrderTracking.cs` (staff `GET customers`)
- Modify: `order-entry/order-entry.ts`, `order-entry.html`
- Test: new `src/backend/Tests/OrderTracking/OrderCustomersTests.cs` (SQL)

**Interfaces:**
- Produces: `GetOrderCustomersQuery : QueryParamsBase, IQuery<PaginatedList<OrderCustomerDto>>, ITenantScoped` with `SearchTerm` (folded, matched against the latest order's `CustomerSearchKey` or `PhoneSearchKey`, substring) and `Key` (exact). Sorts: `lastOrderedAt` (default desc), `name`, `orderCount`.
- Produces: `public sealed record OrderCustomerDto(string Key, string Name, string Phone, string City, string District, string AddressLine, int OrderCount, int ReturnCount, DateTimeOffset LastOrderedAt)`. One row per key over **WhatsApp** orders. Name, address and places come from the key's latest WhatsApp order; `OrderCount` counts new sales, not cancelled; `ReturnCount` counts any channel.

- [ ] **Step 1: Write the failing test** `Customers_AreOnePerKey_WithTheLatestAddress`: two WhatsApp orders of one key with different addresses, one order of another key, and one web order → 2 rows, the first carrying the newer address and `OrderCount` 2.
- [ ] **Step 2:** Implement: group by `CustomerKey`, take the max `Id` per key, join back to read the latest row, page with `PageByAsync`. PASS.
- [ ] **Step 3:** Regenerate the client. Entry form (new order only), customer name box:
  - It becomes a `p-autocomplete` (check the MCP example `objects` / `custom-option`) asking `getOrderCustomers({ SearchTerm, PageSize: 8 })` from 2 characters, debounced.
  - Each option reads "name · phone · city".
  - Picking one fills name, phone, city, district and address. All stay editable; the parser paste still works.
- [ ] **Step 4:** Once name and phone are both set, ask `getOrderCustomers({ Key })`. When `returnCount > 0`, show the same warning as the drawer above the save button. When `orderCount > 0`, show "Bu müşterinin N. siparişi olacak".
- [ ] **Step 5:** 375×667 check: type "gönül", pick, see the fill and the counts.

---

### Task 10: "WhatsApp müşterileri" page (G10, part 3)

**Files:**
- Create: `src/angular/src/app/features/order-tracking/customer-list/customer-list.ts` (+ html)
- Modify: `order-tracking.routes.ts` (path `customers`), the menu entry (`core/layout` menu config, under Sipariş Takip, module `OrderTracking`)
- Test: browser check

**Interfaces:**
- Consumes: Task 9's `getOrderCustomers` and `OrderCustomerDto`; Task 8's `customer` address filter on the order list.

- [ ] **Step 1:** The page is an `app-filter-panel` list with the search box (`SearchTerm`) and `TableState`.
  - **Desk:** `p-table` with columns Müşteri, Telefon (`PhonePipe`), İl, Sipariş, İade (red when above 0), Son sipariş.
  - **Phone:** two lines per customer.
  - A row opens `/order-tracking?customer=<key>`.
- [ ] **Step 2:** Menu row "WhatsApp müşterileri" between "Yeni Sipariş" and "Katalog ve Ayarlar", every tenant role.
- [ ] **Step 3:** 375×667 and desk check: the list loads, search narrows it, a tap opens the filtered orders. Lint, build and ng tests green.

---

### Task 11: Resend after a return and repair as new orders; the kind is no longer hand-picked (G9)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/OrderEnums.cs` (`OrderKind.Repair = 3`), `TrackedOrder.cs` (`SourceOrderId`, `ResendOf`, `Enter` gains the kind and the source), `TrackedOrderLine.cs` (`CopyOf`), `OrderTrackingErrors.cs`
- Create: `Application/OrderTracking/Orders/ResendTrackedOrder/ResendTrackedOrderCommand.cs`; migration `OrderCopies` (`SourceOrderId` + FK + filtered unique index `(SourceOrderId)` where `[Kind] = 2`)
- Modify: `Common/TrackedOrderForm.cs` (`Kind` out of `ITrackedOrderForm`), `CreateTrackedOrderCommand.cs` (+ `RepairOf int?`), `UpdateTrackedOrderCommand.cs`, `UpdateTrackedOrderTerms/*` (`Kind` out), `OrderTrackingDtos.cs` (detail links), `GetTrackedOrder` handler, `Api/Endpoints/OrderTracking.cs`
- Modify: `order-detail/order-terms-panel.ts` (kind control out), `order-terms-body.ts`, `order-detail.*` (buttons, links), `order-entry/*` (kind control out, `?repairOf=` prefill), `order-labels.ts` (`ORDER_KINDS` gains `Repair`), `order-list/*` (tags)
- Test: `TrackedOrderTests.cs`, new `src/backend/Tests/OrderTracking/OrderCopiesTests.cs` (SQL), the terms panel and body specs

**Interfaces:**
- Produces: `TrackedOrder.SourceOrderId : int?`.
- Produces: `static Result<TrackedOrder> TrackedOrder.ResendOf(TrackedOrder source, int number, int customerOrderCount, DateTimeOffset now)`. It refuses a source that is not `Returned` with `OrderTrackingErrors.NotReturned` (409, `OrderTracking.Order.NotReturned`). The new order is WhatsApp, kind `ResendAfterReturn`, with the source's customer, address, pieces (`TrackedOrderLine.CopyOf`: every column but the stage, `StageSetAt` and `MarkedUpdatedAt`), shipping fee and total; payment `BankTransfer` + `Awaiting`; notes empty; status Open.
- Produces: `ResendTrackedOrderCommand(int SourceId) : ICommand<int>`; endpoint `POST /api/order-tracking/orders/{id}/resend` → 201 with the new id, handler `ResendTrackedOrder`. A second resend of the same source returns `OrderTrackingErrors.AlreadyResent` (409, `OrderTracking.Order.AlreadyResent`): checked first, and the unique index's violation is caught and mapped to the same error.
- Produces: `CreateTrackedOrderCommand.RepairOf : int?`. When set, the source must be `Delivered` (`OrderTrackingErrors.NotDelivered`, 409), and the order is created with kind `Repair` and `SourceOrderId` = the source. Its lines go through the normal typed-line check; **this replaces the spec's "copied verbatim" for repairs, because the repair form is the entry form** — update the spec's G9 line.
- Produces: `TrackedOrderDetailDto.Source : OrderLinkDto?` and `TrackedOrderDetailDto.Copies : IReadOnlyList<OrderLinkDto>` (appended), with `public sealed record OrderLinkDto(int Id, int Number, OrderKind Kind)`.
- The kind leaves `ITrackedOrderForm` and `UpdateTrackedOrderTermsCommand`; `TrackedOrderFormRules.TermsOf` takes the order's existing kind (`NewSale` on create).

- [ ] **Step 1: Write the failing tests:**
  - `AResend_CopiesTheReturnedOrder_IntoANewWhatsAppOrder` (domain): checks the payment, the pieces, the absent stages and `SourceOrderId`.
  - `OnlyAReturnedOrder_IsResent` (domain).
  - `ASecondResend_IsRefused_EvenInARace` (SQL): two contexts each pass the check and save, and the second save maps to `AlreadyResent`.
  - `ARepair_NeedsADeliveredSource` (SQL, the create handler).
  - `TheKind_IsNotTakenFromTheForm` (validator tests compile without `Kind`).
- [ ] **Step 2:** Implement the domain, the commands and the migration, then PASS the backend suite for OrderTracking.
- [ ] **Step 3:** Regenerate the client.
  - Remove the kind `p-selectbutton` from the entry form and the terms panel; `termsBody` loses `kind`, and the specs are updated to match.
  - Drawer header: "İadeden yeniden sevk et" (status Returned and no resend among `copies`) and "Tamir / bakım gönder" (status Delivered).
    - Each asks `ConfirmDialogHelper` first: "Yeni bir sipariş açılacak, onaylıyor musunuz?"
    - Resend calls the API and opens the new order in the drawer.
    - Repair navigates to `/order-tracking/new?repairOf={id}`; the entry form loads that order's detail, prefills customer, address and pieces with unit price 0, and shows a "Tamir / bakım: #N" banner and a required "Ne yapılacak" note (`note`).
  - Drawer links: "Bu siparişin iadesinden açıldı: #N" / "Tamirden açıldı: #N", and the copies.
  - List: tags for `ResendAfterReturn` and `Repair`; the "Sipariş türü" filter has all three kinds.
- [ ] **Step 4:** Browser check on the test DB: mark a WhatsApp order returned (Task 2's dialog), resend it, see the two linked orders. Then mark another delivered, send it for repair, save. Cancel both test orders afterwards. Lint, build and ng tests green.

---

### Task 12: "Güncellendi" on a piece (G11)

**Files:**
- Modify: `src/backend/Domain/OrderTracking/TrackedOrderLine.cs` (`MarkedUpdatedAt`, `MarkUpdated`), `TrackedOrder.cs` (`EditManual` takes the marks), `OrderEnums.cs` (`TrackedOrderEventKind.PieceMarkedUpdated = 8`), `Common/TrackedOrderForm.cs` (`TrackedOrderLineRequest.MarkUpdated`), `TrackedOrderLineDrafts.cs` (carry it), `UpdateTrackedOrderCommand.cs`, `TrackedOrderFilter.cs` (`UpdatedOnly` piece filter), list queries, `OrderTrackingDtos.cs`, `TrackedOrderReadModel.cs`
- Create: migration `OrderPieceUpdatedMark`
- Modify: `order-entry/*` (per-piece switch, edit mode only), `order-list/*` (tag, filter), `order-detail/*` (tag on the piece; the event label `orderTracking.event.PieceMarkedUpdated`)
- Test: `TrackedOrderTests.cs`, `TrackedOrderListFilterTests.cs`

**Interfaces:**
- Produces: `TrackedOrderLine.MarkedUpdatedAt : DateTimeOffset?`; `TrackedOrderLine.MarkUpdated(DateTimeOffset now) : bool` (true only the first time; a marked line stays marked — nothing clears it).
- Produces: `TrackedOrderLineRequest(..., bool FontByImage, bool MarkUpdated = false)` (appended). On edit, each line whose request has `MarkUpdated` and is not yet marked is marked, writing one `PieceMarkedUpdated` event per piece with the product name. Ignored on create.
- Produces: `ITrackedOrderFilter.UpdatedOnly : bool?`, part of `Piece()` and `NarrowsThePiece()` (`l.MarkedUpdatedAt != null`); `TrackedOrderLineDto.MarkedUpdatedAt` (appended).

- [ ] **Step 1: Write the failing tests:**
  - `APieceMarkedUpdated_StaysMarked_WhenEditedWithTheSwitchOff` (domain): edit with `MarkUpdated: true` on line 1 → marked plus one event. A later edit with `false` keeps `MarkedUpdatedAt` and writes no event.
  - `UpdatedOnly_IsAPieceFilter` (SQL): with Bileklik + UpdatedOnly, an order whose marked piece is the Kolye is not found.
- [ ] **Step 2:** Implement and add the migration (nullable `datetimeoffset`). PASS.
- [ ] **Step 3:** Regenerate the client.
  - Entry form, edit mode: each piece card gets a `p-toggleswitch` "Güncellendi". It is on and disabled once the piece is marked, and shows "· dd.MM".
  - List and drawer: a "Güncellendi · dd.MM" tag on the piece at both widths.
  - Panel: a "Güncellenenler" toggle (`updated=1`).
- [ ] **Step 4:** Browser check: edit a WhatsApp order, switch on one piece, save, see the tag and the filter. Edit again with nothing switched on; the mark stays.

---

### Task 13: Docs, reference, whole-branch verification

**Files:**
- Modify: `docs/order-tracking/ORDER-TRACKING.md` (Rules and Traps for every goal: piece rows, stage day, returned parcel, batch stage, call-backs, payment state, customer key, copies, the updated mark, date filter, parser characters), `docs/superpowers/specs/2026-10-22-order-tracking-round-2-design.md` (repair lines go through the normal check)
- Run: the `update-reference` skill

- [ ] **Step 1:** Write the docs. Run `update-reference`.
- [ ] **Step 2: Full verification:**
  - `dotnet build src/backend/Api --artifacts-path src/backend/Tests/bin/alt` → 0 errors.
  - `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt2` with Docker running → 0 skipped. The opt-in `PayFlexTestEnvironmentTests` may time out when PayFlex's test service does not answer; report them separately, never as this branch's failures.
  - `cd src/angular; npm run lint; npm run build; npx ng test` → all green.
- [ ] **Step 3:** One 375×667 browser pass over the whole flow on 5123 against KuyumSmartTest. Cancel every test order made; close 5123 by PID.
- [ ] **Step 4:** Report every changed file, uncommitted.
