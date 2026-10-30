# Sipariş Takip — Customer Drawer, Note and Order-Form Customer Box Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A customer drawer opened from wherever a customer is named, a note on each customer seen while typing
orders, the order form's name box as the customer search with a prominent return warning, one phone rule, and the
customer form/dialog fixes.

**Architecture:** Backend: `WhatsAppCustomer.Note`, one `PhoneOf` returning null for an unreadable number (validators
refuse it, the ikas translator falls back to the raw text), `CustomerId` on the order list/detail DTOs (own, else the
record of the key), richer `GET customers/{id}` and `customers/history`. Frontend: one `customer-form` component
(dialog on the customers page, in place in the drawer), one `customer-drawer` hosted by the orders page, the customers
page and the order form, and the order form's name `p-autocomplete`.

**Tech Stack:** .NET 10 / EF Core / FluentValidation / xUnit; Angular 22, Signal Forms, PrimeNG 22.1.3, Transloco, Orval,
Vitest.

**Spec:** `docs/superpowers/specs/2026-10-25-order-tracking-customer-drawer-design.md`

## Global Constraints

- Branch `feat/order-tracking`, no branch switch / worktree / staging; **no commit until the user says so**.
- 5122/4201 are the user's; client regen via `.superpowers/sdd/2026-10-24-order-tracking-customers/tools/regen.sh`
  (5123, Development), 5123 closed by PID.
- Never hand-edit `core/api`; six translation files for every key; mobile-first, verified at 375×667 and 1440.
- The order drawer may stack over the customer drawer (closing returns); never two of the same drawer.
- PROD is touched only in Task 7, by guarded `sqlcmd` (backup + undo), never a migration.
- `dotnet csharpier format` / `prettier` on changed files, reading the whole output.

## Review Focus

1. A merge started from the drawer's edit state leaves the drawer on the kept record (the shown one may be deleted).
2. A name + phone matching only returned web orders still raises the warning (no record, no link).
3. Edit mode: the order itself is not counted in the warning's orders / returns.
4. A foreign number typed with spaces (`+44 7911 123456`) and the same digits typed as `0044…` make the same key.
5. Tapping an order in the customer drawer on the order form stacks the order drawer — the half-typed order survives.

---

### Task 1: One phone rule

**Files:** `Application/OrderTracking/Common/TrackedOrderForm.cs`, `Common/IkasOrderTranslator.cs`,
`Customers/WhatsAppCustomerForm.cs`, `Places/AddressParser.cs` (only if the foreign rule lives there),
the order/customer validators; tests `Tests/OrderTracking/TrackedOrderFormValidationTests.cs`,
`WhatsAppCustomerCommandsTests.cs` (validation class), `AddressParserTests.cs`.

**Produces:** `TrackedOrderFormRules.PhoneOf(string phone) : string?` — `NormalizePhone` (TR → `+90…`), else a
foreign number: input (trimmed) starts with `+` or `00`, digits after that 8–15 long and not starting `90` →
`"+" + digits`; else `null`. `CustomerKeyOf` uses it (`?? phone.Trim()` for keys of unreadable input, lookups only).
Validators: `Must(p => PhoneOf(p) is not null)` with `Validation.OrderTracking.Phone.Invalid` (text updated: "Telefon
numarası okunamadı. Türk numarasını 0 ile, yurtdışı numarasını + ve ülke koduyla yazın."). The ikas translator:
`PhoneOf(x) ?? x.Trim()`.

- [ ] Tests first: `PhoneOf("0555 441 40 42") == "+905554414042"`, `PhoneOf("+44 7911 123456") == "+447911123456"`,
  `PhoneOf("0044 7911 123456") == "+447911123456"`, `PhoneOf("53546112181") is null`, `PhoneOf("+90 555 441 40 42")`
  is the TR form; the order validator refuses `53546112181`, accepts `+44 7911 123456`; the customer validator the same.
- [ ] Run → build fails / tests fail. Implement. Run → pass.

### Task 2: The customer note and the richer customer read

**Files:** `Domain/OrderTracking/WhatsAppCustomer.cs` (`Note`, `NoteMaxLength = 2000`, `SetNote`), configuration,
migration `WhatsAppCustomerNote`; `Customers/AddCustomer`, `UpdateCustomer` (+ validators), `GetCustomer`
(`WhatsAppCustomerDto` + `Key`, `Note`, `OrderCount`, `ReturnCount`, `AllOrders`), `Common/WhatsAppCustomers.MergeAsync`
(notes joined, clipped); tests in `WhatsAppCustomerCommandsTests`, `WhatsAppCustomersTests`.

- [ ] Tests first: add/update keep a note; `Get` returns note + counts; merge joins two notes ("A\nB") and keeps one
  when the other is empty; a note over 2000 is refused by the validator.
- [ ] Implement; migration (additive, one nullable column); run → pass.

### Task 3: Who the order's customer is, on every read

**Files:** `Common/OrderTrackingDtos.cs` (`TrackedOrderListItemDto.CustomerId`, `TrackedOrderDetailDto.CustomerTenantNote`),
`Common/TrackedOrderReadModel.cs` (batch lookup: own `CustomerId`, else the record of `CustomerKey`),
`Orders/GetTrackedOrder/GetTrackedOrderQuery.cs`, `Customers/GetCustomerHistory/GetCustomerHistoryQuery.cs`
(`+ int? ExceptOrderId` param; DTO `+ CustomerId`, `Note`); tests in `CustomerHistoryTests`, `WhatsAppCustomerCommandsTests`.

- [ ] Tests first: a WhatsApp order's list item carries its own `CustomerId`; a web order of a recorded key carries the
  record's; a web order with no record carries null; history with `ExceptOrderId` leaves that order out of both counts;
  history of a name+phone with only web returns has `ReturnCount > 0` and `CustomerId == null`.
- [ ] Implement; run all OrderTracking tests → pass; full backend suite.

### Task 4: Client, and the customer form

**Files:** regen `core/api`; `customer-list/customer-form.ts` (new: fields, clash, merge — moved out of
`customer-dialog.ts`), `customer-list/customer-dialog.ts` (wraps the form), i18n.

- [ ] Regenerate. Move the form; address and note `pTextarea autoResize`; province/district `{ name }` + `filterLocale="en"`.
  `customer-clash.spec.ts` stays green; lint, build.

### Task 5: The customer drawer, everywhere

**Files:** `features/order-tracking/customer-drawer/customer-drawer.{ts,html}` (new), hosts in
`order-list/order-list.{ts,html}` (name cell → drawer; drawer row → order drawer, one at a time),
`customer-list/customer-list.{ts,html}` (name → drawer; pencil and "Yeni müşteri" → dialog; hosts the order drawer too),
`order-detail/order-detail.{ts,html}` (customer name → `customerOpened` output; the "Siparişlerini gör" link goes; the
note shown), `order-entry` (in Task 6); i18n.

Drawer: `p-drawer` right / full on phone; `getWhatsAppCustomer(id)`; orders via `TableState` + `getTrackedOrders({
CustomerKey })`; desk `p-table` (no, date, status tag, pieces, total), phone stacked list; actions Düzenle (form in place),
Yeni sipariş, "Siparişlerini listede gör", Sil (none with orders → warn toast, as the page). Row → `orderOpened` output;
every host opens its order drawer stacked over the customer drawer; the order drawer's customer name → `customerOpened`:
the host closes the order drawer when that customer's drawer is already open, else opens the customer drawer.

- [ ] Spec first for the pure part (`drawerRowTarget(host)` or equivalent if one is extracted); then the component;
  lint, build, `ng test`.

### Task 6: The order form's customer box

**Files:** `order-entry/order-entry.{ts,html}`, i18n.

- [ ] Name input → `p-autocomplete` (`optionValue="name"`, free text, suggestions name / phone / place / "N sipariş" /
  "M iade" danger); remove "Kayıtlı müşteri ara"; known customer in edit mode too (history with `ExceptOrderId`);
  warning box under the customer fields (warn with returns, info otherwise) with note and "Müşteriyi gör"; footer
  one-line reminder with returns; the customer drawer and the order drawer hosted here (stacked, nothing navigates).
- [ ] Lint, build, `ng test`; browser check with a returned customer (new and edit).

### Task 7: PROD phone cleanup

- [ ] Read-only: every WhatsApp record / order on PROD whose phone `PhoneOf` would store differently (report).
- [ ] Backup JSON of customer 1 and order 959 (tenant 6); guarded transaction: phone `''`, `Key`/`CustomerKey` =
  `TrackedOrder.KeyOf("Nilgün Kalkan", "")` (computed in C#/Python the same way and asserted), `PhoneSearchKey` `''`;
  undo script; verify by query.

### Task 8: Verify, document, review

- [ ] Browser 375×667 + 1440 on 5123: customers page filters/sorts/actions; drawer from the four places; edit in the
  drawer incl. a merge; note seen in the order form; warning new + edit (incl. a web-only return); phone refused /
  foreign accepted; drawer row stacks the order drawer on the form and closing returns. Clean every test row.
- [ ] `docs/order-tracking/ORDER-TRACKING.md` (note, drawer, phone rule, warning) — rules and traps only.
- [ ] Full backend suite, lint, build, full `ng test` (also `TZ=UTC`), csharpier/prettier.
- [ ] Fresh reviewer (opus) on the uncommitted diff; fix every true-positive finding; report — no deferred list.
