# Sipariş Takip — WhatsApp Customer Register Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** WhatsApp customers become records the tenant can add, edit, merge and delete, every WhatsApp order points at one,
and a cancelled WhatsApp order opened by mistake can be deleted by the owner.

**Architecture:** A new `WhatsAppCustomer` entity (unique per tenant by the existing phone + folded-name key) and a
nullable `TrackedOrder.CustomerId` FK. One Application helper, `WhatsAppCustomers`, finds-or-creates, renames, merges
and moves orders between records; every order handler that touches a customer goes through it. `CustomerHistory`
counts WhatsApp orders by `CustomerId` and keeps `CustomerKey` only to reach web orders. The customers page reads the
table and gains a dialog and a row menu; the order drawer gains "Siparişi sil" for the owner.

**Tech Stack:** .NET 10 / EF Core (SQL Server) / FluentValidation / xUnit (`[RequiresDockerFact]`, `SqlServerFixture`);
Angular 22 zoneless, Signal Forms, PrimeNG 22.1.3, Transloco, Orval, Vitest.

**Spec:** `docs/superpowers/specs/2026-10-24-order-tracking-customers-design.md`

## Global Constraints

- Branch `feat/order-tracking`; no branch switch, no worktree, nothing left staged. **No commit until the user says so.**
- Ports 5122/4201 are the user's; regenerate the client from a build on 5123 (scratchpad `regen.sh`), close 5123 by PID.
- Never hand-edit `src/angular/src/app/core/api`; regenerate with Orval.
- Every command/query `ITenantScoped`; never a client tenant id; global filters scope reads.
- No backfill, no shim: a WhatsApp order with `CustomerId = null` (old KuyumSmartTest rows only) belongs to no customer
  until it is edited.
- Six translation files for every new key (`AppTranslations.{tr,en,de}.json`, `i18n/{tr-TR,en-US,de-DE}.json`).
- Mobile-first: every action reachable at 375×667; dialogs via `app-dialog`; PrimeNG first (`p-menu` checked with the MCP).
- The phone of a record is `TrackedOrderFormRules.PhoneOf` (made public): E.164 when it normalises, else trimmed as typed.
- Format: `dotnet csharpier format` on changed C# files; `prettier` on changed frontend files; read the whole output.

## Review Focus

1. Two orders saved at once for the same new customer → one record, both orders linked (unique index + re-read).
2. An order edit whose new key is another existing customer, with "Müşterinin bilgisini düzelt" → one record, all
   orders recounted in date order, the emptied record gone.
3. A backdated order or an edit of an old order never replaces a newer last address.
4. A customer with any order (cancelled included) cannot be deleted; an order with a resend/repair made from it cannot be.
5. A StoreStaff call to `DELETE orders/{id}` is refused (403) — checked against the API, not the screen.

---

### Task 1: The record and the link

**Files:**
- Create: `src/backend/Domain/OrderTracking/WhatsAppCustomer.cs`
- Modify: `src/backend/Domain/OrderTracking/TrackedOrder.cs` (add `CustomerId`, `BelongTo`)
- Modify: `src/backend/Domain/OrderTracking/OrderTrackingErrors.cs` (`CustomerNotFound`, `CustomerExists`, `CustomerHasOrders`, `NotCancelled`, `HasCopies`)
- Create: `src/backend/Infrastructure/Data/Configurations/WhatsAppCustomerConfiguration.cs`
- Modify: `TrackedOrderConfiguration.cs` (FK `CustomerId` → `WhatsAppCustomer`, `Restrict`; index `(TenantId, CustomerId)`)
- Modify: `IApplicationDbContext.cs`, `ApplicationDbContext.cs` (`DbSet<WhatsAppCustomer> WhatsAppCustomers`)
- Migration: `WhatsAppCustomers` (Release configuration while 5122 runs)
- Test: `src/backend/Tests/OrderTracking/WhatsAppCustomerTests.cs`

**Interfaces — Produces:**
```csharp
public sealed class WhatsAppCustomer : BaseAuditableEntity<int>, ITenantEntity
{
    string Name; string Phone; string? City; string? District; string? AddressLine; DateTimeOffset? AddressAt;
    string Key; string SearchKey; string PhoneSearchKey;
    static WhatsAppCustomer Create(string name, string phone);            // Key = TrackedOrder.KeyOf(cleaned name, phone)
    void Rename(string name, string phone);                               // re-derives Key and search keys
    void SetAddress(string? city, string? district, string? addressLine, DateTimeOffset at);   // the dialog: always
    bool TakeAddressOf(TrackedOrder order);   // only when AddressAt is null or order.OrderedAt >= AddressAt
}
// TrackedOrder
public int? CustomerId { get; private set; }
public void BelongTo(WhatsAppCustomer customer);   // sets CustomerId (or the navigation-free id after save)
public Result CanDelete();                         // WhatsApp, Cancelled — the copy check is the handler's (a query)
```
Errors: `CustomerNotFound` (NotFound), `CustomerExists` (Conflict), `CustomerHasOrders` (Conflict),
`NotCancelled` (Conflict), `HasCopies` (Conflict); English developer messages.

`BelongTo` must work before the customer has an id (a new record saved in the same `SaveChanges`): give `TrackedOrder`
a `WhatsAppCustomer? Customer` navigation (private set) configured with the FK, and set it in `BelongTo`.

- [ ] **Step 1: Write the failing tests** (`WhatsAppCustomerTests`, plain `[Fact]`s)
  - `Create_KeysTheCustomer_LikeAnOrder`: `Create("Ahmet  ÖRNEK", "+905321112233").Key == TrackedOrder.KeyOf("Ahmet Örnek", "+905321112233")`.
  - `Rename_ReKeys`: after `Rename("Mehmet", "+905330000000")` the key equals `KeyOf("Mehmet", "+905330000000")`.
  - `TakeAddressOf_KeepsANewerAddress`: customer given an order at 10:00 then an order at 09:00 → `false`, address still the 10:00 one.
  - `TakeAddressOf_TakesTheFirstAndALaterOrdersAddress`: null `AddressAt` → `true`; a later order → `true`.
  - `SetAddress_IsTheNewest`: after `SetAddress(..., at: now)` an order dated before `now` does not replace it.
  - `CanDelete_OnlyACancelledWhatsAppOrder`: open → `NotCancelled`; web (via `Import`) cancelled → `ChannelOwned`; WhatsApp cancelled → success.
- [ ] **Step 2: Run** `dotnet test src/backend/Tests --artifacts-path src/backend/Tests/bin/alt --filter "FullyQualifiedName~WhatsAppCustomerTests"` — Expected: build fails (`WhatsAppCustomer` missing).
- [ ] **Step 3: Implement** the entity, `TrackedOrder.CustomerId/Customer/BelongTo/CanDelete`, errors, configurations (lengths from `TrackedOrder` constants; `Key` unique `(TenantId, Key)`; `SearchKey`/`PhoneSearchKey` BIN2 collation like the order's), DbSets.
- [ ] **Step 4: Run the tests** — Expected: PASS (6).
- [ ] **Step 5: Migration** `dotnet ef migrations add WhatsAppCustomers --configuration Release --project src/backend/Infrastructure --startup-project src/backend/Api --output-dir Data/Migrations` — Expected: a `CreateTable` + one nullable column + FK + indexes, nothing dropped.

---

### Task 2: One place that finds, makes, renames and joins customers

**Files:**
- Create: `src/backend/Application/OrderTracking/Common/WhatsAppCustomers.cs`
- Modify: `src/backend/Application/OrderTracking/Common/CustomerHistory.cs` (WhatsApp side by `CustomerId`)
- Modify: `TrackedOrderForm.cs` (`PhoneOf` public)
- Test: `src/backend/Tests/OrderTracking/WhatsAppCustomersTests.cs`

**Interfaces — Produces:**
```csharp
public static class WhatsAppCustomers
{
    // The record of this phone + name, made if the tenant has none; not saved (the caller's SaveChanges does).
    Task<WhatsAppCustomer> FindOrMakeAsync(IApplicationDbContext c, string name, string phone, CancellationToken ct);
    // The customer's WhatsApp orders, any state.
    IQueryable<TrackedOrder> OrdersOf(IApplicationDbContext c, int customerId);
    // Rename a record and every WhatsApp order of theirs (one history step each, TrackedOrder.CorrectCustomer).
    Task RenameAsync(IApplicationDbContext c, WhatsAppCustomer customer, string name, string phone, DateTimeOffset now, CancellationToken ct);
    // `from`'s orders become `into`'s (name and phone too), both counted again in date order, `from` removed.
    Task MergeAsync(IApplicationDbContext c, WhatsAppCustomer from, WhatsAppCustomer into, DateTimeOffset now, CancellationToken ct);
    // Save, and on a unique-key race re-read the record the other request made and link the orders to it.
    Task SaveAsync(IApplicationDbContext c, CancellationToken ct);
}
// CustomerHistory (changed): NewSalesBeforeAsync(c, int? customerId, int? exceptOrderId, ct);
// ReturnsAsync(c, WhatsAppCustomer? customer, string key, int? exceptOrderId, ct)  — WhatsApp by id + web by key;
// OtherOrdersAsync(c, int? customerId, int exceptOrderId, ct); Recount unchanged.
```
`SaveAsync`'s race path follows `ResendTrackedOrderCommand`: catch `DbUpdateException`, detach the losing new record,
find the winner by `Key`, re-point the tracked orders, save again; anything else rethrows.

- [ ] **Step 1: Failing tests** (`[RequiresDockerFact]`, tenant per test like `CustomerHistoryTests`)
  - `FindOrMake_FindsByTheFoldedKey`: a record "Ahmet Örnek"/+905321112233 exists → `FindOrMakeAsync("ahmet ornek", "0532 111 22 33")` returns it (same id), name unchanged.
  - `FindOrMake_MakesAnUnsavedRecord_WhenNoneMatches`.
  - `Rename_MovesEveryWhatsAppOrder_AndLeavesWebOrders`: two WhatsApp orders + a web order (Import) with the same key → after rename both WhatsApp orders carry the new name/phone/key, the web order its own.
  - `Merge_JoinsTheOrders_CountsThemAgain_AndRemovesTheEmptyRecord`: Mehmet (1 order) ← Memet (2 orders, entered after) → counts 1,2,3 by date, one record left.
  - `ReturnsAsync_CountsWhatsAppByRecord_AndWebByKey`.
  - `Save_ARaceForTheSameNewCustomer_EndsInOneRecord`: two contexts each `FindOrMakeAsync` the same new customer, link an order each, save one then the other via `SaveAsync` → one `WhatsAppCustomers` row, both orders' `CustomerId` equal.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WhatsAppCustomersTests"` — Expected: build fails.
- [ ] **Step 3: Implement** the helper and the `CustomerHistory` changes; make `PhoneOf` public.
- [ ] **Step 4: Run** — Expected: PASS (6).

---

### Task 3: Every order handler links its customer

**Files:**
- Modify: `Orders/CreateTrackedOrder/CreateTrackedOrderCommand.cs` (find-or-make, link, `TakeAddressOf`, count by id)
- Modify: `Orders/ResendTrackedOrder/ResendTrackedOrderCommand.cs` (the source's name/phone → find-or-make)
- Modify: `Orders/CancelTrackedOrder/CancelTrackedOrderCommand.cs` (recount by `CustomerId`)
- Modify: `Orders/UpdateTrackedOrder/UpdateTrackedOrderCommand.cs` (the four cases below)
- Modify: `Orders/GetTrackedOrder/GetTrackedOrderQuery.cs` (`CustomerOtherOrders` and returns via the record)
- Modify: `Customers/GetCustomerHistory/GetCustomerHistoryQuery.cs` (read the record by key; counts by id; web returns by key)
- Modify tests: `CustomerCorrectionTests.cs`, `CustomerHistoryTests.cs`, `OrderCopiesTests.cs` (assert `CustomerId` where they assert keys)

The edit's four cases (spec "The order entry form"):
1. same key, other spelling → `RenameAsync(record, typed)`;
2. another key, others exist, `Correction` → target exists ? `RenameAsync` then `MergeAsync(record → target)` : `RenameAsync`;
3. another key, others exist, `AnotherCustomer` → order `BelongTo(FindOrMake(new))`, recount old and new;
4. another key, no others → as 2 without asking (empty old record merged away when the target exists).
An order with `CustomerId = null` (old rows) is linked by find-or-make on any edit. In every case the order's own
address is offered with `TakeAddressOf`.

- [ ] **Step 1: Failing tests** (add to `CustomerCorrectionTests` / new `CustomerLinkTests`)
  - `ANewOrder_MakesItsCustomer_AndTheNextOneFindsIt` (2 orders, 1 record, counts 1,2).
  - `ANewOrder_ToAKnownCustomer_KeepsItsOwnSpelling` (record name unchanged, order's typed name kept).
  - `ABackdatedOrder_DoesNotReplaceANewerAddress`.
  - `AResendOfAWebOrder_MakesAWhatsAppCustomer`.
  - `AnOldOrderWithoutACustomer_IsLinkedWhenEdited`.
  - The existing correction tests, now also asserting one record per customer and `CustomerId`s.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~OrderTracking"` — Expected: the new tests FAIL (no record made), old ones pass.
- [ ] **Step 3: Implement** the handler changes through `WhatsAppCustomers`.
- [ ] **Step 4: Run** — Expected: all OrderTracking tests PASS.

---

### Task 4: The register's own commands and endpoints

**Files:**
- Modify: `Customers/GetOrderCustomers/GetOrderCustomersQuery.cs` → reads `WhatsAppCustomers` (keep `Name`/`Phone` exact-key filter and `SearchTerm`; order by last order date, else `Created`, then `Id`)
- Create: `Customers/GetCustomer/GetWhatsAppCustomerQuery.cs`
- Create: `Customers/AddCustomer/AddWhatsAppCustomerCommand.cs` + `…Validator.cs`
- Create: `Customers/UpdateCustomer/UpdateWhatsAppCustomerCommand.cs` + `…Validator.cs`
- Create: `Customers/DeleteCustomer/DeleteWhatsAppCustomerCommand.cs`
- Modify: `Api/Endpoints/OrderTracking.cs` (staff: `GET customers/{id:int}`, `POST customers`, `PUT customers/{id:int}`, `DELETE customers/{id:int}`)
- Modify: six translation files (errors, property names, UI copy of Task 6)
- Test: `src/backend/Tests/OrderTracking/WhatsAppCustomerCommandsTests.cs`, validators in `TrackedOrderFormValidationTests.cs`

**Interfaces — Produces:**
```csharp
public sealed record OrderCustomerDto(int Id, string Key, string Name, string Phone, string? City, string? District,
    string? AddressLine, int OrderCount, int ReturnCount, int AllOrders, DateTimeOffset? LastOrderedAt);
// AllOrders = any state, any kind — what "Sil" is closed by.
public sealed record WhatsAppCustomerDto(int Id, string Name, string Phone, string? City, string? District, string? AddressLine);
public sealed record AddWhatsAppCustomerCommand(string Name, string Phone, string? City, string? District, string? AddressLine) : ICommand<int>, ITenantScoped;
public sealed record UpdateWhatsAppCustomerCommand(...same..., bool Merge = false) : ICommand, ITenantScoped { int Id }
public sealed record DeleteWhatsAppCustomerCommand(int Id) : ICommand, ITenantScoped;
```
Rules: Add with an existing key → `CustomerExists`. Update to another record's key: `Merge = false` → `CustomerExists`;
`Merge = true` → `RenameAsync` + `MergeAsync(this → other)`, the other keeps its address unless this command's address
differs from this record's saved one. Address fields set with `SetAddress(..., now)` only when they changed.
Delete with any order → `CustomerHasOrders`. Validators: name/phone as the order form (`TrackedOrderFormRules`
rules extracted into one `ApplyCustomer` used by both), city/district valid when given, district needs a city.

- [ ] **Step 1: Failing tests**: `Add_RefusesAKnownCustomer`, `Add_WithoutAnAddress`, `Update_SpellingFix_FollowsOnOrders`,
  `Update_ToAnotherCustomer_AsksFirst` (`CustomerExists` without `Merge`), `Update_Merge_JoinsAndCountsAgain`,
  `Update_Address_LeavesOrdersAlone`, `Delete_RefusesACustomerWithACancelledOrder`, `Delete_RemovesAnEmptyRecord`,
  `List_ShowsACustomerWithoutOrders`, validator cases (empty name, 9-digit phone, district without city).
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~WhatsAppCustomerCommandsTests|FullyQualifiedName~TrackedOrderFormValidationTests"` — Expected: build fails.
- [ ] **Step 3: Implement** commands, queries, validators, endpoints (named `internal static` handlers with XML summaries: `GetWhatsAppCustomer`, `AddWhatsAppCustomer`, `UpdateWhatsAppCustomer`, `DeleteWhatsAppCustomer`), translations.
- [ ] **Step 4: Run** — Expected: PASS.

---

### Task 5: Deleting a mistaken order

**Files:**
- Create: `Orders/DeleteTrackedOrder/DeleteTrackedOrderCommand.cs`
- Modify: `Api/Endpoints/OrderTracking.cs` (owner group: `DELETE orders/{id:int}` → `DeleteTrackedOrder`)
- Test: `src/backend/Tests/OrderTracking/DeleteTrackedOrderTests.cs`

`DeleteTrackedOrderCommand(int Id) : ICommand, ITenantScoped` — `CanDelete()`, then no order with `SourceOrderId == Id`
(`HasCopies`), then remove (lines, calls, events cascade). The customer record stays.

- [ ] **Step 1: Failing tests**: `ACancelledWhatsAppOrder_IsDeleted_WithItsPieces`, `AnOpenOrder_IsRefused`,
  `AWebOrder_IsRefused`, `AnOrderAResendWasMadeFrom_IsRefused`, `TheCustomerStays`.
- [ ] **Step 2: Run** `--filter "FullyQualifiedName~DeleteTrackedOrderTests"` — Expected: build fails.
- [ ] **Step 3: Implement**; endpoint `.ProducesProblem(404/409)`, policy = the owner group (`TenantAdminPolicy`).
- [ ] **Step 4: Run** — Expected: PASS. Then the full backend suite (PayFlex external tests excluded) — Expected: all pass, 0 skipped.

---

### Task 6: Client and the customers page

**Files:**
- Regenerate: `src/angular/src/app/core/api/**` (scratchpad `regen.sh`, `restore-eol.mjs`)
- Create: `src/angular/src/app/features/order-tracking/customer-list/customer-dialog.ts` (+ `.spec.ts`)
- Modify: `customer-list/customer-list.{ts,html}`
- Modify: `order-entry/order-entry.ts` (`?customer={id}` fills the form via `getWhatsAppCustomer`; "Kayıtlı müşteri ara" maps the new DTO)
- Modify: `i18n/{tr-TR,en-US,de-DE}.json`

Dialog (`app-dialog`, Signal Forms, `submitToApi`/`submitForBody`): name, phone, city (`p-select` with filter), district,
address. While name + phone are typed (debounced like the entry form), `getOrderCustomers({ Name, Phone, PageSize: 1 })`
finds a record with that key; if it is another record → an inline `p-message` "Bu bilgilerle {{name}} zaten kayıtlı
({{count}} sipariş)…" with **Birleştir** (save with `merge: true`) and the save button closed; on add → "Bu müşteri zaten
kayıtlı" with "Müşteriyi aç". Page: header "Yeni müşteri"; desk rows get a `p-menu` (Düzenle, Yeni sipariş, Sil);
phone rows a "⋮" button beside the tap target; "Sil" disabled with the reason when `allOrders > 0`, else
`ConfirmDialogHelper.confirmAction` → `deleteWhatsAppCustomer`; refresh after every save/delete.

- [ ] **Step 1: Regenerate** the client — Expected: new models (`WhatsAppCustomerDto`, commands), changed `OrderCustomerDto`.
- [ ] **Step 2: Failing spec** `customer-dialog.spec.ts`: the pure helper `customerClash(saved, typedKeyAnswer)` →
  `null` for the same record / no match, `{ id, name, count }` for another record (as `customer-edit.ts`, answer must be for the typed name+phone).
- [ ] **Step 3: Run** `npx ng test --include …customer-dialog.spec.ts --watch=false` — Expected: FAIL (module missing).
- [ ] **Step 4: Implement** dialog, page, entry `?customer=`, translations (PrimeNG `p-menu` usage checked with the MCP first).
- [ ] **Step 5: Run** the spec, `npm run lint`, `npm run build` — Expected: PASS / clean.

---

### Task 7: "Siparişi sil" in the drawer

**Files:**
- Modify: `order-detail/order-detail.{ts,html}` (owner only — `SessionStore.isTenantAdmin()`; shown on a cancelled WhatsApp order without copies)
- Modify: i18n files

`ConfirmDialogHelper.confirmAction(() => api.deleteTrackedOrder(id), { message: "#{{number}} siparişi silinecek. Bu geri alınamaz.", … })`; on success the drawer closes and the list refreshes (the cancel path's pattern).

- [ ] **Step 1: Implement**; **Step 2:** lint, build, full `ng test` — Expected: clean / all pass.

---

### Task 8: Verify, document

- [ ] Browser at 375×667 and 1440 on 5123 (Development, KuyumSmartTest), StoreStaff: add a customer without an order;
  add the same again (refused, "Müşteriyi aç"); edit spelling (orders follow); edit to another's details (merge prompt →
  merged, counts); delete an empty customer; "Sil" disabled with orders; "Yeni sipariş" opens the filled form; a new
  order for a known customer links (no second record). As TenantAdmin: cancel then delete a test order. As StoreStaff:
  `DELETE /api/order-tracking/orders/{id}` → 403 (API, not the screen). Cancel/delete every test row made.
- [ ] `docs/order-tracking/ORDER-TRACKING.md`: replace "no customer table" with the register rule, the delete rules, the
  last-address rule (the `update-reference` skill's test: rules and traps only).
- [ ] Full backend suite, `npm run lint`, `npm run build`, full `ng test`, csharpier/prettier on changed files.
- [ ] Final whole-branch review (fresh reviewer), fix every true-positive finding, then report — no "deferred" list.
