# Order invoice hold and closure Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the owner hold an unresolved ikas order invoice ("Şimdilik kesme"), notice every order ikas cancels or
refunds, warn once about issued invoices of such orders (tab "İptal / İade" + bell + "Hallettim"), and drop fully closed
orders from "Kesilemeyenler".

**Architecture:** A new invoice status `Deferred` and four closure columns on `Invoice`; a per-tenant watermark
`ClosuresCheckedUntil` on `InvoicingSettings`. The existing per-tenant automatic-invoicing turn
(`InvoiceAutoIssueRun.RunAsync`) gains a closure step (`OrderClosureCheck`) that reads "orders changed since" from ikas
with line items, classifies them with pure rules, records closures and sends warnings. The UI adds a button, a tab, a
bell case and filter changes.

**Tech Stack:** .NET 10 / C# 14 (Minimal API, EF Core, MediatR-style CQRS, FluentValidation, xUnit + Testcontainers),
Angular 22 (standalone, signals, PrimeNG 22, Transloco, Vitest), Orval.

**Spec:** `docs/superpowers/specs/2026-10-19-order-invoice-hold-and-closure-design.md` — read it first; this plan argues
from it.

## Global Constraints

- Scope: ikas orders only. Fişler never get `Deferred` or a closure.
- `Deferred = 7`; label tr "Şimdilik kesme", en "Not invoicing for now", de "Vorerst nicht abrechnen".
- Closure kinds: `Cancelled = 1`, `PartiallyCancelled = 2`, `Refunded = 3`, `PartiallyRefunded = 4`.
- A line is closed when its ikas status is `CANCELLED` or `REFUNDED`; requests (`CANCEL_REQUESTED`, `REFUND_REQUESTED`,
  `REFUND_REQUEST_ACCEPTED`, `RETURN_*`) close nothing. Payment status is never used for closure (ikas shows `OVER_PAID`
  after a refund).
- Watermark read starts at `ClosuresCheckedUntil − InvoiceAutoIssueRun.Overlap` (5 min); advances to the read's start
  time only after the whole closure step succeeded; first run starts at the tenant's oldest standing order invoice's
  `Created − Overlap`.
- Closure step failures (ikas down, credentials) log only: never halt automatic invoicing, never notify, never advance.
- Warn only — never issue, cancel or reverse anything. Warn once per (invoice, closure kind).
- "Stands in the tenant's mode" always means `InvoiceQueries.StandingIn(mode)` (current mode + live Pending/Sent/Issued).
- Every new endpoint: `TenantAdminPolicy`; ikas order routes stay in `MarketplaceIkas`, lists in `MarketplaceInvoicing`
  (module `Marketplace`).
- Six translation files for every new key; Orval regenerated (never hand-edit `core/api/`); 375×667 check.
- **Every tab on the ikas orders screen has the same shape** (user, 2026-10-20): `app-filter-panel` on top, a lazy
  `p-table` with `TableState` on a desk, cards with infinite scroll on a phone — exactly the "Siparişler" tab's pattern
  (`ikas-orders.html`). "Kesilemeyenler" (today a plain `<ul>`) is brought to it; "İptal / İade" is built in it.
- Tab filters (my call, user may change): **Kesilemeyenler** — Durum (`Failed` "Fatura hatası" / `Unissuable`
  "Kesilemedi"), period (the orders tab's presets), order-number search. **İptal / İade** — Tür (the four closure
  kinds), period, order-number search. Search is a prefix match on `Invoices.SourceNumber` (backend rule: index-backed,
  never `LIKE '%term%'`).
- No legacy compatibility: one migration, no shims.
- **Git:** do not commit unless the user says so; when they do, use the private-index recipe (memory
  `never-switch-branch-shared-tree`). Each task ends with a green checkpoint instead of a commit.
- Build/test around a running 5122: `--artifacts-path src/backend/Tests/bin/alt`; Docker Desktop must run (0 skipped).

## Review Focus

1. An order cancelled while its invoice is still `Pending`, which PayFlex accepts later → the owner is warned exactly
   once, after it settles (test in Task 6).
2. The server is down for hours, or ikas fails mid-step → nothing is lost: the watermark stays, the next turn catches up,
   automatic invoicing is not halted (tests in Task 6).
3. A partial refund later becomes a full refund → warned again; the same closure seen on every later turn → no second
   notification (tests in Tasks 1 and 6).
4. A held order the owner invoices by hand that PayFlex refuses again → back in "Kesilemeyenler" (test in Task 3).
5. A partially cancelled order whose invoice failed stays in "Kesilemeyenler"; a fully cancelled one leaves it
   (test in Task 4).

---

### Task 1: Domain — `Deferred`, closures, watermark, migration

**Files:**
- Modify: `src/backend/Domain/Invoicing/Invoice.cs` (enum `InvoiceStatus`, `InvoiceStatuses`, `Invoice`)
- Create: `src/backend/Domain/Invoicing/OrderClosure.cs`
- Modify: `src/backend/Domain/Invoicing/InvoicingSettings.cs`
- Modify: `src/backend/Infrastructure/Data/Configurations/InvoiceConfiguration.cs`
- Create: migration `OrderInvoiceHoldAndClosure` (command in CLAUDE.md)
- Test: `src/backend/Tests/Invoicing/InvoiceTests.cs`

**Interfaces:**
- Produces:
  - `InvoiceStatus.Deferred = 7`
  - `InvoiceStatuses.MayBeIssued(this InvoiceStatus status): bool` — `Failed`, `Unissuable`, `Deferred`.
    `IsUnresolved` stays `Failed`, `Unissuable`.
  - `enum OrderClosure { Cancelled = 1, PartiallyCancelled = 2, Refunded = 3, PartiallyRefunded = 4 }` and
    `OrderClosures.IsFull(this OrderClosure c): bool` (Cancelled, Refunded).
  - `Invoice.Defer()` — from `Failed`/`Unissuable` only, else `InvalidOperationException` (via `EnsureStatus`).
  - `Invoice.Retry(attempt)` accepts any `MayBeIssued` status.
  - `Invoice.MarkInvoicedElsewhere()` accepts `Deferred` too; its undo returns to `Deferred`.
  - `Invoice.ChannelClosure: OrderClosure?`, `ChannelClosedAt`, `ClosureNotifiedAt`, `ClosureHandledAt:
    DateTimeOffset?`
  - `Invoice.RecordClosure(OrderClosure closure, DateTimeOffset at): bool` — false when the same closure is already
    recorded; on a new or changed closure sets `ChannelClosure`, `ChannelClosedAt = at`, clears `ClosureNotifiedAt`
    and `ClosureHandledAt`, returns true.
  - `Invoice.NeedsClosureWarning: bool` — `ChannelClosure != null && Status is Sent or Issued && ClosureNotifiedAt
    == null`.
  - `Invoice.InClosureTab: bool` — `ChannelClosure != null && Status is Sent or Issued && ClosureHandledAt == null`.
  - `Invoice.MarkClosureNotified(DateTimeOffset at)`; `Invoice.MarkClosureHandled(DateTimeOffset at)` (throws unless
    `InClosureTab`).
  - `InvoicingSettings.ClosuresCheckedUntil: DateTimeOffset?`; `InvoicingSettings.AdvanceClosureCheck(DateTimeOffset
    checkedUntil)` (never moves backwards).
  - Check constraint `CK_Invoices_ElsewhereKeepsItsStatus` → `[StatusBeforeElsewhere] IN (4, 5, 7)`.
  - Ignore `NeedsClosureWarning` and `InClosureTab` in EF configuration like `IsUnresolved`.

- [ ] **Step 1: Write failing tests in `InvoiceTests.cs`**

```csharp
[Fact] public void AnUnresolvedOrderInvoice_IsHeld_AndMayStillBeIssued()
// Claim → MarkFailed → Defer(): Status == Deferred, IsUnresolved == false, Status.MayBeIssued() == true;
// Retry(Attempt(...)) → Status == Pending, Attempt == 2.
[Fact] public void OnlyAnUnresolvedInvoice_IsHeld()
// Assert.Throws<InvalidOperationException> for Defer() on Pending (Claim()) and on Deferred twice.
[Fact] public void AHeldInvoice_MarkedElsewhere_ComesBackHeld()
// Defer → MarkInvoicedElsewhere → StatusBeforeElsewhere == Deferred → UndoInvoicedElsewhere → Status == Deferred.
[Fact] public void AClosureIsRecordedOnce_AndAChangeWarnsAgain()
// issued invoice: RecordClosure(PartiallyRefunded, t1) == true, NeedsClosureWarning; MarkClosureNotified(t1);
// RecordClosure(PartiallyRefunded, t2) == false, NeedsClosureWarning == false;
// MarkClosureHandled(t2); RecordClosure(Refunded, t3) == true → ClosureNotifiedAt == null, ClosureHandledAt == null,
// InClosureTab == true.
[Fact] public void AClosureOnAnInvoiceThatIsNotIssued_WarnsNobody()
// Failed invoice + RecordClosure(Cancelled) → NeedsClosureWarning == false, InClosureTab == false.
```

- [ ] **Step 2: Run** `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~InvoiceTests"` — Expected: build errors / FAIL (members missing).
- [ ] **Step 3: Implement the Interfaces above** in the files listed; configuration: `ChannelClosure` stored as int,
  nullable; update the constraint SQL and its comment.
- [ ] **Step 4: Add the migration** (`dotnet ef migrations add OrderInvoiceHoldAndClosure …` from an alt build, see
  memory `build-while-backend-runs`); check it only adds 4 nullable `Invoices` columns, 1 nullable `InvoicingSettings`
  column and swaps the constraint.
- [ ] **Step 5: Run** the filter from Step 2 — Expected: PASS.

### Task 2: Issuing accepts a held invoice

**Files:**
- Modify: `src/backend/Application/Invoicing/Common/InvoiceIssuer.cs` (`IssueAsync`, `EnsureNotInvoicedAsync`)
- Test: `src/backend/Tests/Invoicing/OrderInvoiceRequestTests.cs`

**Interfaces:**
- Consumes: `InvoiceStatuses.MayBeIssued` (Task 1).
- Produces: `IssueAsync` / `EnsureNotInvoicedAsync` treat a row as settled only when `!Status.MayBeIssued()`.

- [ ] **Step 1: Failing test** `[RequiresDockerFact] AHeldOrder_IsIssuedByHand_AndARefusalPutsItBackOnTheList` —
  record an unissuable row for a USD order (as `AnOrderInvoicedElsewhere_…` does), `Defer()` it via the db, then change
  the FakeIkas order to TRY and issue by hand (`IssueAsync` helper in the file): status `Sent`/`Issued`. Second case:
  a FakePayFlex that refuses → status `Failed` and `GetUnresolvedOrderInvoicesQuery` lists the order again.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~OrderInvoiceRequestTests"` — Expected: FAIL with
  `Invoicing.Invoice.InProgress`/settled error.
- [ ] **Step 3: Implement** — replace `{ IsUnresolved: false }` with a `MayBeIssued` check in both methods.
- [ ] **Step 4: Run** — Expected: PASS (whole class, no regressions).

### Task 3: Defer endpoint (`Şimdilik kesme`)

**Files:**
- Create: `src/backend/Application/Marketplace/Invoicing/DeferOrderInvoice/DeferOrderInvoiceCommand.cs`,
  `DeferOrderInvoiceCommandValidator.cs` (same shape as `MarkOrderInvoicedElsewhereCommand` + validator)
- Modify: `src/backend/Domain/Invoicing/InvoicingErrors.cs`, `src/backend/Api/Endpoints/MarketplaceIkas.cs`,
  `src/backend/Api/Resources/Localization/AppTranslations.{tr,en,de}.json`
- Test: `src/backend/Tests/Invoicing/OrderInvoiceRequestTests.cs`

**Interfaces:**
- Produces: `record DeferOrderInvoiceCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped`;
  `InvoicingErrors.NotDeferrable` = Conflict `"Invoicing.Order.NotDeferrable"` ("Only an order left without an invoice
  can be held."); endpoint `POST /api/marketplace/ikas/orders/{orderId}/invoice/defer` → handler
  `DeferIkasOrderInvoice`, owner group, `Produces<InvoiceStateDto>` 200, 400, 404, 409.

- [ ] **Step 1: Failing test** `[RequiresDockerFact] AHeldOrder_LeavesTheList_AndTheRunNeverTriesIt` — USD order
  recorded unissuable by a run turn; defer → 200 `Deferred`; `GetUnresolvedOrderInvoicesQuery` empty; change the
  FakeIkas order to TRY and run another turn (`TurnAsync`) → still `Deferred` (no PayFlex send); defer again →
  `NotDeferrable`. Plus `StoreStaff` gets 403 (endpoint test pattern used for the other owner routes, if the suite has
  one; otherwise assert the policy in `MarketplaceIkas` route metadata test).
- [ ] **Step 2: Run** — Expected: FAIL (type missing).
- [ ] **Step 3: Implement** the command (find row via `OrderInvoiceIssuer.FindAsync`, null → `NotInvoiced`,
  `!IsUnresolved` → `NotDeferrable`, `Defer()`, save, `DbUpdateConcurrencyException` → `NotDeferrable`), the error, the
  endpoint with XML doc (`<summary>Hold an ikas order left without an invoice</summary>`), and the error text in the 3
  backend files (tr: "Yalnız faturası kesilemeyen bir sipariş \"Şimdilik kesme\" yapılabilir.").
- [ ] **Step 4: Run** — Expected: PASS.

### Task 4: Lists — "Kesilemeyenler" cleans itself, one "Kesildi" filter

**Files:**
- Modify: `src/backend/Application/Marketplace/Invoicing/GetUnresolved/GetUnresolvedOrderInvoicesQuery.cs`
- Modify: `src/backend/Application/Invoicing/GetInvoices/GetInvoicesQuery.cs`
- Modify: `src/backend/Application/Invoicing/Common/InvoicingDtos.cs` (`InvoiceStateDto`, `InvoiceListItemDto`)
- Test: `src/backend/Tests/Invoicing/GetInvoicesQueryTests.cs`, `OrderInvoiceRequestTests.cs`

**Interfaces:**
- Produces:
  - Unresolved list excludes rows whose `ChannelClosure` is `Cancelled` or `Refunded`; partial ones stay.
  - `GetInvoicesQuery.Status == Issued` matches `Sent` **and** `Issued` (documented on the property:
    "Issued reads both: PayFlex numbered it, whether or not GİB has it yet."). `Sent` as a filter value is refused by the
    validator (`Must(s => s != Sent)`), so the contract has one way to ask.
  - `InvoiceStateDto` gains `OrderClosure? Closure, DateTimeOffset? ClosureHandledAt`; `InvoiceListItemDto` gains
    `OrderClosure? Closure` (appended parameters; update `From`/projection).

- [ ] **Step 1: Failing tests** `AFullyClosedOrder_LeavesKesilemeyenler_APartlyClosedOneStays` (two unissuable rows,
  `RecordClosure(Cancelled)` / `RecordClosure(PartiallyCancelled)` → list holds only the partial one) and
  `IssuedReadsSentAndIssued` (one Sent, one Issued, one Pending → `Status = Issued` returns the first two).
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement** the filters, validator rule and DTO fields.
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Invoicing"` — Expected: PASS.

### Task 5: ikas read and closure rules

**Files:**
- Modify: `src/backend/Application/Common/Interfaces/Marketplace/IIkasClient.cs`
- Modify: `src/backend/Application/Marketplace/Ikas/Common/IkasDtos.cs`
- Modify: `src/backend/Infrastructure/Services/Marketplace/Ikas/{IkasClient,IkasGraphQlDocuments,IkasVariables,IkasOrderMapper,IkasWireModels}.cs`
- Create: `src/backend/Application/Marketplace/Invoicing/Closures/OrderClosureRules.cs`
- Test: create `src/backend/Tests/Invoicing/OrderClosureRulesTests.cs`; extend `src/backend/Tests/Marketplace/IkasClientTests.cs`

**Interfaces:**
- Produces:
  - `record IkasLineState(string Status, decimal Quantity)`;
    `record IkasOrderClosureSnapshot(string Id, string Status, string? PackageStatus, DateTimeOffset? CancelledAt,
    IReadOnlyList<IkasLineState> Lines)`
  - `IIkasClient.ListOrdersChangedSinceAsync(IkasCredentials credentials, DateTimeOffset since, CancellationToken ct):
    Task<Result<IReadOnlyList<IkasOrderClosureSnapshot>>>` — `listOrder(updatedAt: { gte }, pagination, sort:
    "-updatedAt")`, no payment filter, paged like `ListPaidOrdersChangedSinceAsync`, selecting `id status
    orderPackageStatus cancelledAt orderLineItems { status quantity }`. `WireLine` gains `string? Status`.
  - `static class OrderClosureRules { public static OrderClosure? Of(IkasOrderClosureSnapshot order); }`

- [ ] **Step 1: Failing rule tests**, one `[Theory]` row per dev-store observation (spec, evidence table):

```csharp
// lines REFUNDED×1, DELIVERED×2, DELIVERED×1; status PARTIALLY_REFUNDED            → PartiallyRefunded
// lines REFUNDED×1, REFUNDED×2, REFUNDED×1; status REFUNDED                         → Refunded
// lines FULFILLED×1, UNFULFILLED×…, CANCELLED×1; status CREATED                     → PartiallyCancelled
// lines FULFILLED×1, CANCELLED×1, CANCELLED×1, CANCELLED×1, FULFILLED×1, CANCELLED×2 → PartiallyCancelled
// every line CANCELLED; status CREATED                                              → Cancelled
// status CANCELLED, lines empty                                                     → Cancelled
// cancelledAt set, lines UNFULFILLED                                                → Cancelled
// one line REFUNDED, others CANCELLED (all closed)                                  → Refunded
// lines REFUND_REQUESTED / CANCEL_REQUESTED / RETURN_IN_TRANSIT only                → null
// all lines DELIVERED; status CREATED                                               → null
```

- [ ] **Step 2: Run** `--filter "FullyQualifiedName~OrderClosureRulesTests"` — Expected: FAIL.
- [ ] **Step 3: Implement `OrderClosureRules.Of`** — closed quantity vs total quantity of lines; full when every line is
  closed or order status `CANCELLED`/`REFUNDED` or `CancelledAt != null`; partial when some line closed or status /
  package `PARTIALLY_CANCELLED`/`PARTIALLY_REFUNDED`; refunded kind when any closed line or the order says `REFUNDED`.
- [ ] **Step 4: Client test** in `IkasClientTests.cs` (the file's fake-HTTP pattern): the request carries `updatedAt.gte`
  and no `orderPaymentStatus`; a two-page answer is concatenated; line statuses are mapped.
- [ ] **Step 5: Implement the client method, document, variables and mapper**; **Run** both filters — Expected: PASS.

### Task 6: The closure step in the tenant's turn, and the warning

**Files:**
- Create: `src/backend/Application/Marketplace/Invoicing/Closures/OrderClosureCheck.cs`
- Modify: `src/backend/Application/Marketplace/Invoicing/AutoIssue/InvoiceAutoIssueRun.cs` (`TenantsAsync`, `RunAsync`)
- Modify: `src/backend/Application/Marketplace/Invoicing/AutoIssue/InvoicingNotifier.cs`
- Modify: `src/backend/Domain/Notifications/NotificationType.cs` (append), `src/backend/Application/Notifications/Common/NotificationPayload.cs`
- Modify: DI registration next to `InvoiceAutoIssueRun`
- Test: `src/backend/Tests/Invoicing/OrderInvoiceRequestTests.cs` (FakeIkas gains `Changed` list +
  `ListOrdersChangedSinceAsync`, records the `since` asked), `src/backend/Tests/Notifications/NotificationPayloadTests.cs`

**Interfaces:**
- Consumes: Tasks 1, 5.
- Produces:
  - `NotificationType.InvoicedOrderClosed` (appended last).
  - `record InvoicedOrderClosedPayload(string OrderId, string Number, string? InvoiceNumber, OrderClosure Closure) :
    NotificationPayload` with `[JsonDerivedType(typeof(InvoicedOrderClosedPayload), "InvoicedOrderClosed")]`.
  - `InvoicingNotifier.OrderClosedAsync(int tenantId, Invoice invoice, CancellationToken ct)` — source id `invoice.Id`.
  - `sealed class OrderClosureCheck(IApplicationDbContext context, IIkasClient ikas, IkasCredentialsReader credentials,
    InvoicingNotifier notifier, TimeProvider time, ILogger<OrderClosureCheck> logger)` with
    `Task RunAsync(int tenantId, InvoicingSettings settings, CancellationToken ct)`:
    1. rows = order invoices of the tenant standing in `settings.Mode`, status ≠ `InvoicedElsewhere`; none → return.
    2. `since = (settings.ClosuresCheckedUntil ?? oldest rows.Created) − Overlap`; `startedAt = now`.
    3. read changed orders; failure → `LogWarning`, return (no advance, no halt).
    4. for each changed order with a row: `OrderClosureRules.Of` → non-null → `row.RecordClosure(kind, now)`.
    5. save; then for every row of the tenant with `NeedsClosureWarning`: `notifier.OrderClosedAsync`, `MarkClosureNotified`.
    6. `settings.AdvanceClosureCheck(startedAt)`; save.
  - `TenantsAsync` adds tenants with settings + a `MarketplaceConnections` row + a standing order invoice not
    `InvoicedElsewhere`.
  - `RunAsync` order: settings → `SettleAsync` (as today; its early return still ends the turn) → if Marketplace module
    (`subscriptions.GetStatusAsync(...).EffectiveModules()`) → `closures.RunAsync` → the existing automatic part.

- [ ] **Step 1: Failing tests** (`[RequiresDockerFact]`, auto-issue **off** in all but the last):
  - `ARefundOfAnIssuedInvoice_WarnsTheOwnerOnce` — issued row; FakeIkas changed order with all lines REFUNDED; two
    turns → one `InvoicedOrderClosed` notification, `ChannelClosure == Refunded`.
  - `APartialRefundThatBecomesFull_WarnsAgain` — turn 1 partial, turn 2 full → two notifications.
  - `ACancellationWhileThePendingInvoiceSettlesLater_WarnsAfterItSettles` — Pending row, closure recorded, no
    notification; PayFlex answers Delivered on the next turn's settle → one notification.
  - `AnIkasFailure_KeepsTheWatermark_AndDoesNotHaltInvoicing` — `FakeIkas.Failing` for the changed read only →
    `ClosuresCheckedUntil` unchanged, `AutoIssueHalt == null`; next turn's `since` equals the first one's.
  - `AfterHoursDown_TheNextTurnAsksFromWhereItStopped` — set `ClosuresCheckedUntil = Now − 5h`; turn → FakeIkas saw
    `since == Now − 5h − 5min`; afterwards `ClosuresCheckedUntil == turn start`.
  - `InvoicedElsewhere_IsNeverWarned` and `ATenantWithAutomaticInvoicingOff_IsStillChecked` (dispatcher lists it).
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement** `OrderClosureCheck`, the run changes, notifier, enum, payload mapping; extend
  `NotificationPayloadTests` with the new type (it fails until mapped).
- [ ] **Step 4: Run** `--filter "FullyQualifiedName~Invoicing|FullyQualifiedName~Notifications"` — Expected: PASS.

### Task 7: The "İptal / İade" list and "Hallettim"

**Files:**
- Create: `src/backend/Application/Marketplace/Invoicing/GetClosedOrderInvoices/GetClosedOrderInvoicesQuery.cs`
- Create: `src/backend/Application/Marketplace/Invoicing/HandleOrderClosure/HandleOrderClosureCommand.cs`,
  `HandleOrderClosureCommandValidator.cs`
- Modify: `src/backend/Application/Marketplace/Invoicing/Common/OrderInvoiceDtos.cs`,
  `src/backend/Api/Endpoints/MarketplaceInvoicing.cs`, `src/backend/Api/Endpoints/MarketplaceIkas.cs`,
  `InvoicingErrors.cs`, backend translations ×3, `InvoiceConfiguration.cs` (filtered index for the tab)
- Test: `src/backend/Tests/Invoicing/OrderInvoiceRequestTests.cs`

**Interfaces:**
- Produces:
  - `record ClosedOrderInvoiceDto(int Id, string OrderId, string OrderNumber, InvoiceStatus Status, string?
    InvoiceNumber, OrderClosure Closure, DateTimeOffset NoticedAt, decimal Total)`
  - `record GetClosedOrderInvoicesQuery : QueryParamsBase, IQuery<PaginatedList<ClosedOrderInvoiceDto>>,
    ITenantScoped` with `OrderClosure? Closure`, `DateOnly? From`, `DateOnly? To` (tenant day, like `GetInvoicesQuery`),
    `string? Search` (order-number prefix) — rows standing in the mode with `InClosureTab` semantics, newest
    `ChannelClosedAt` first, then `Id`; filters via `.WhereIf`.
    Endpoint `GET /api/marketplace/invoicing/closed` → `GetClosedOrderInvoices`.
  - `record HandleOrderClosureCommand(string OrderId) : ICommand<InvoiceStateDto>, ITenantScoped`; error
    `InvoicingErrors.NoClosureToHandle` Conflict `"Invoicing.Order.NoClosureToHandle"`; endpoint
    `POST /api/marketplace/ikas/orders/{orderId}/invoice/closure/handled` → `HandleIkasOrderClosure`.
  - Index: `HasIndex(i => new { i.TenantId, i.Mode, i.ChannelClosedAt }).HasFilter("[ChannelClosure] IS NOT NULL AND
    [ClosureHandledAt] IS NULL AND [Status] IN (2, 3)")` (add to Task 1's migration if Task 1 is not merged yet, else a
    second migration is acceptable).
- [ ] **Step 1: Failing tests** `TheClosedTab_ListsUnhandledIssuedInvoices_UntilHallettim` — issued+refunded row and a
  failed+cancelled row → list holds only the first; handle → list empty; handle again → `NoClosureToHandle`.
  `TheClosedTab_NarrowsByKindPeriodAndNumber` — `Closure`, `From`/`To` and `Search = "43"` (matches `4346`, not
  `1430`) each narrow the list.
- [ ] **Step 1b: Same filters on "Kesilemeyenler"** — `GetUnresolvedOrderInvoicesQuery` gains `InvoiceStatus? Status`
  (validator: only `Failed`/`Unissuable`), `DateOnly? From`, `DateOnly? To`, `string? Search`; failing test
  `KesilemeyenlerNarrowsByStatusPeriodAndNumber`; index `HasIndex(i => new { i.TenantId, i.SourceNumber })` if the
  plan's read needs it (read the query plan).
- [ ] **Step 2: Run** — Expected: FAIL.
- [ ] **Step 3: Implement** query, command, DTO, endpoints, error texts (tr: "Bu siparişte kapatılacak bir iptal/iade
  uyarısı yok.").
- [ ] **Step 4: Run** — Expected: PASS. Then full backend: `dotnet build src/backend/Api` + `dotnet test
  src/backend/Tests` (alt artifacts) — Expected: 0 failed, 0 skipped.

### Task 8: Frontend — client, labels, drawer actions, Faturalar filter

**Files:**
- Regenerate: `src/angular/src/app/core/api/` (`npm run api` against a backend running the new code; line-ending
  restore per memory `orval-regen-line-endings-trap`)
- Modify: `src/angular/src/app/shared/invoicing/invoice-labels.ts` (+ spec)
- Modify: `src/angular/src/app/features/marketplace/ikas/ikas-order-invoice/{order-invoicing.ts,ikas-order-invoice.ts,ikas-order-invoice.html}` (+ spec)
- Modify: `src/angular/src/app/features/marketplace/ikas/ikas-order-drawer/ikas-order-drawer.ts` (retry label uses
  `mayBeIssued`)
- Modify: `src/angular/src/app/shared/invoicing/invoice-state/{invoice-state.ts,invoice-state.html}`
- Modify: `src/angular/src/app/features/invoicing/invoice-list/invoice-list.ts` (+ spec)
- Modify: `src/angular/public/assets/i18n/{tr-TR,en-US,de-DE}.json`

**Interfaces:**
- Produces (in `invoice-labels.ts`):
  - `mayBeIssued(status): boolean` (`Failed`, `Unissuable`, `Deferred`); `isUnresolved` unchanged.
  - `INVOICE_STATUS.Deferred = 'secondary'`.
  - `closureText(closure: OrderClosure, t): string` → `t('invoicing.closure.' + closure)`.
  - `invoiceTag` takes `closure?: OrderClosure | null`: when the status `mayBeIssued` and the closure is full, label
    `t('invoicing.noInvoiceNeeded.' + (Refunded ? 'Refunded' : 'Cancelled'))`, severity `'secondary'`.
  - `OrderInvoicing.defer(): void` (confirm like `markInvoicedElsewhere`, `api.deferIkasOrderInvoice`,
    `finalize(changed)`); `OrderInvoicing.handleClosure(): void` (no confirm; `runBusy` + `finally changed`).
  - `issuable` / drawer retry use `mayBeIssued`.
- Translations (tr shown; en/de equivalent): `invoicing.status.Deferred` "Şimdilik kesme"; `invoicing.defer.button`
  "Şimdilik kesme"; `invoicing.defer.title` "#{{number}} şimdilik faturalanmasın mı?"; `invoicing.defer.message`
  "Sipariş \"Kesilemeyenler\" listesinden çıkar ve otomatik fatura onu denemez. İstediğin zaman \"Faturayı kes\" ile
  kesebilirsin."; `invoicing.defer.done` "Şimdilik kesilmeyecek"; `invoicing.closure.{Cancelled,PartiallyCancelled,
  Refunded,PartiallyRefunded}` "İptal edildi" / "Kısmen iptal edildi" / "İade edildi" / "Kısmen iade edildi";
  `invoicing.closure.warning` "Bu siparişin faturası kesilmişti; sipariş ikas'ta {{what}}. İptal ya da iade belgesi
  gerekebilir — muhasebecinle kontrol et."; `invoicing.closure.handle` "Hallettim"; `invoicing.noInvoiceNeeded.Cancelled`
  "İptal edildi — fatura gerekmez"; `invoicing.noInvoiceNeeded.Refunded` "İade edildi — fatura gerekmez".
- [ ] **Step 1: Failing specs** — `invoice-labels.spec.ts`: `mayBeIssued` table; `invoiceTag` with a full closure on a
  `Failed` row reads `«invoicing.noInvoiceNeeded.Cancelled»`, on an `Issued` row keeps the status label.
  `ikas-order-invoice.spec.ts`: owner + `Failed` → "Şimdilik kesme" button calls `defer`; `Deferred` → no defer, no
  undo; issued + unhandled closure → warning text and "Hallettim" calls `handleClosure`; staff → none of them.
  `invoice-list.spec.ts`: status options contain one `Issued`, no `Sent`, and `Deferred`.
- [ ] **Step 2: Run** `npx ng test --watch=false --include "src/app/shared/invoicing/**" --include "src/app/features/marketplace/**" --include "src/app/features/invoicing/**"` — Expected: FAIL.
- [ ] **Step 3: Implement** the Interfaces; the defer button sits in the `extraActions` slot after "Başka yerde kestim";
  the closure warning is a `p-message severity="warn"` in `invoice-state` above the actions; "Hallettim" is projected by
  the caller like the other order actions.
- [ ] **Step 4: Run** — Expected: PASS.

### Task 9: Frontend — "Kesilemeyenler" and "İptal / İade" as filter panel + table, and the bell

**Files:**
- Modify: `src/angular/src/app/features/marketplace/ikas/unresolved-invoices/{unresolved-invoices.ts,unresolved-invoices.html}`
  (+ create its spec) — replace the `<ul>` with the orders tab's layout: `app-filter-panel` (Durum select, period
  select-button, search box in `[filterBar]`), lazy `p-table` on a desk (columns: Sipariş, Tarih, Durum tag, Sebep,
  Tutar), cards with infinite scroll on a phone; `TableState.connectSource` with `GetUnresolvedOrderInvoicesParams`.
- Create: `src/angular/src/app/features/marketplace/ikas/closed-invoices/{closed-invoices.ts,closed-invoices.html,closed-invoices.spec.ts}`
  — the same layout: filters Tür / period / search; columns Sipariş, Fatura no, Tür (partial ones "Kısmen …"),
  Fark edildi, Tutar, and a "Hallettim" button per row; `opened = output<string>()`.
- Modify: `src/angular/src/app/features/marketplace/ikas/{ikas-orders.ts,ikas-orders.html}` (`view` gains `'closed'`,
  a third tab with a count resource mirroring `unresolvedCountResource`, reload after a drawer change)
- Modify: `src/angular/src/app/core/layout/notification-bell/notification-bell.ts` (+ spec) — case
  `'InvoicedOrderClosed'`: icon `pi pi-replay text-accent-warn`, detail `#{{number}} · closureText`, target
  `['/marketplace/ikas', { queryParams: { order: payload.orderId } }]`
- Modify: i18n ×3 — `marketplace.tabs.closed` "İptal / İade", `notification.invoicedOrderClosed` title "Faturası kesilmiş
  sipariş iptal/iade edildi", list empty text "İptal ya da iade edilmiş faturalı sipariş yok."

**Interfaces:**
- Consumes: `GetClosedOrderInvoices` (Task 7) via the generated `MarketplaceInvoicingService.getClosedOrderInvoices`;
  `handleIkasOrderClosure` for the row's "Hallettim".
- [ ] **Step 1: Failing specs** — both tabs: picking a filter sends its param (`Status` / `Closure`, `From`/`To`,
  `Search`) and clearing drops it; desk renders a `p-table`, phone renders cards; a row tap emits `opened` with the order
  id. Closed tab: closure labels ("Kısmen iade edildi" for a partial), "Hallettim" calls the API and reloads. Bell:
  `InvoicedOrderClosed` maps to the order drawer link.
- [ ] **Step 2: Run** the Task 8 test command — Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — Expected: PASS; then `npm run lint`, `npm run build` (scratch `--output-path`), full
  `npx ng test --watch=false` — Expected: all green.

### Task 11: Faturalar opens an order's drawer in place

The user (2026-10-20): tapping an online order's row on Faturalar should open the order drawer on Faturalar, not move
to the ikas page. Today `InvoiceList.open()` navigates to `/marketplace/ikas?order=…` because the drawer is only hosted
there; `app-ikas-order-drawer` is self-contained (`orderId` model, `changed` output), so Faturalar hosts it too.

**Files:**
- Modify: `src/angular/src/app/features/invoicing/invoice-list/{invoice-list.ts,invoice-list.html,invoice-list.spec.ts}`

**Interfaces:**
- Consumes: `IkasOrderDrawer` (`features/marketplace/ikas/ikas-order-drawer/ikas-order-drawer.ts`), `orderId` model,
  `changed` output.
- Produces: `InvoiceList.openOrderId = signal<string | null>(null)`; `open()` sets it for an order row (a fiş still
  navigates to `/sales/:id`); `(changed)` reloads the invoice list (`invoices.reload()` or the table state's own reload).
  The URL keeps `?order=` like the ikas page so Back closes the drawer and a refresh reopens it (mirror the ikas page's
  query-param handling).

- [ ] **Step 1: Failing spec** `opens an order's drawer on Faturalar without leaving it` — clicking an order row sets the
  drawer's `orderId` and does **not** call `router.navigate(['/marketplace/ikas'], …)`; a fiş row still navigates to
  `/sales/{id}`.
- [ ] **Step 2: Run** `npx ng test --watch=false --include "src/app/features/invoicing/**"` — Expected: FAIL.
- [ ] **Step 3: Implement** (import the drawer by its file, never through a barrel from a lazy route).
- [ ] **Step 4: Run** — Expected: PASS; 375×667 check in Task 10 covers it (drawer opens over Faturalar).

### Task 10: Live verification and reference

**Files:** `docs/marketplace/IKAS-INTEGRATION.md` (closure section, dev-store evidence), whatever `update-reference`
touches.

- [ ] **Step 1:** Start the new backend on 5122 (memory `shared-dev-servers-5122-4201`; check pending migrations first).
- [ ] **Step 2:** Connect a **throwaway tenant** (never Goldman) to the ikas development store `dev-kuyumsmart`
  (`IKAS_DEV_CLIENT_ID` / `IKAS_DEV_CLIENT_SECRET` in `.claude/settings.local.json`) in **demo** mode; invoice a paid
  sample order by hand (demo invoice); refund one line in the dev store (`refundOrderLine`, script pattern
  `ikas-closure-test.mjs`); wait one turn → the tab shows "Kısmen iade edildi", the bell has one entry; refund the rest
  → "İade edildi", a second entry; "Hallettim" → gone. Hold another unresolved order → gone from Kesilemeyenler,
  Faturalar "Şimdilik kesme" filter finds it, "Faturayı kes" issues it.
- [ ] **Step 3:** 375×667 browser check of all three tabs (filter panel folds, no sideways scroll, table container
  scrollWidth == clientWidth on a desk width), the drawer warning, the hold button (memory
  `browser-check-new-code-recipe`).
- [ ] **Step 4:** Update `IKAS-INTEGRATION.md`; run the `update-reference` skill.
- [ ] **Step 5:** Report every changed file to the user; commit only when they say so.
