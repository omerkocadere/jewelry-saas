# Online-order invoices: "Şimdilik kesme", and orders cancelled or refunded in ikas

Design, 2026-10-19. Scope: ikas orders only — a fiş (counter sale) is out of scope throughout.

## Why

An online order's invoice is a legal document, and today two gaps leave the owner either lying to the system or blind:

1. **An order left without an invoice can only leave "Kesilemeyenler" by "Başka yerde kestim"**, which records that it
   *was* invoiced elsewhere. An owner who simply does not want to invoice it — for now, perhaps later — has no truthful
   way to take it off the list. Owners do decide this case by case after a failure (the user: "adam neyse bunun da
   faturası olmasın diyebilir", "sonra bir gün kesmeye karar verebilir").
2. **Nothing notices an order cancelled or refunded in ikas after its invoice was issued.** The automatic run asks ikas
   only for *paid* orders changed since its last look (`IkasVariables.PaidChangedSince`, `orderPaymentStatus = PAID`),
   so a refunded order (payment `REFUNDED`) never even appears. The owner keeps an issued invoice for a sale that no
   longer exists and is never told. Likewise an order waiting in "Kesilemeyenler" stays there after it is cancelled.

## Goals

- **A.** A button **"Şimdilik kesme"** that takes an order from "Kesilemeyenler" without an invoice, truthfully, and lets
  it be invoiced later with the ordinary "Faturayı kes".
- **B.** Notice, within one automatic-run turn (5 min), every order of the tenant that ikas has cancelled or refunded —
  also for tenants whose automatic invoicing is off, and also after the server was down for hours.
- **C.** Warn the owner, once, when an order whose invoice exists at PayFlex is cancelled or refunded: a notification and
  a new tab **"İptal / İade"** on the ikas orders screen, each row cleared by **"Hallettim"**.
- **D.** An order in "Kesilemeyenler" (or held by "Şimdilik kesme") that ikas cancels or refunds in full leaves the list
  on its own: it needs no invoice.

## Non-goals

- KuyumSmart never issues, cancels or reverses an invoice because of a cancellation or refund — it **only warns**
  (user's decision). It does not say which document the law wants (cancellation vs. return invoice): a live invoice's
  warning says to check with the accountant; a demo or test invoice's says GİB never received it and nothing needs
  doing.
- No "Geri al" for "Şimdilik kesme" (user agreed: "Faturayı kes" already does everything an undo would).
- No separate tab for held orders (user's decision); they are found through the Faturalar status filter.
- No filter by our invoice status on the ikas order list itself: that list is paged and counted by ikas, which does not
  know our statuses. Tabs are our own lists and are the only place our statuses become lists on that screen.
- An order ikas reports as closed in any way (including *partially* cancelled/refunded, and cancel/refund *requests*)
  is refused an invoice (`OrderInvoiceDraft.IsClosed` → `Invoicing.Order.OrderCancelled`) — and so is an order with
  any line ikas cancelled or refunded, since a line cancel leaves the order `CREATED` and its total unchanged (the
  final review found it invoiced in full). Invoicing the remaining part of a partially closed order is a separate
  piece of work.
- Fişler, PayFlex-side cancellation, Faturalar-list badges for closed orders.

## Anti-goals (would make this a failure even if it runs)

- A cancellation or refund that happened while the server was down is never noticed.
- The automatic run invoices an order the owner put on hold.
- An owner is warned twice for the same thing, or a warning disappears without "Hallettim" while its invoice still
  exists.
- An order that still needs an invoice (only part of it was refunded) silently leaves "Kesilemeyenler".

## Decided behaviour

### A — "Şimdilik kesme"

- **New invoice status `Deferred` = 7.** Turkish label **"Şimdilik kesme"** everywhere a status is named (invoice card
  in the order drawer, the invoice tag on the ikas order list, the Faturalar list and its status filter). English
  "Not invoicing for now", German "Vorerst nicht abrechnen" (builder may polish wording).
- **Offered only** on an order invoice whose status is `Failed` or `Unissuable` (i.e. in "Kesilemeyenler"), to the
  owner (`TenantAdmin`) — the same audience and place as "Başka yerde kestim" (`ikas-order-invoice.html`, the
  `extraActions` slot of `app-invoice-state`).
- **Pressing it** asks a short confirm (title like "#4346 şimdilik faturalanmasın mı?", message: it leaves Kesilemeyenler,
  automatic invoicing will not try it, and it can be invoiced any time with "Faturayı kes"). On accept: status →
  `Deferred`; the row keeps everything else (error code/message, figures, attempt count).
- **A `Deferred` row:**
  - is **not** in "Kesilemeyenler" (`GetUnresolvedOrderInvoicesQuery` lists only `Failed`/`Unissuable`; its filtered
    index stays `[Status] IN (4, 5)`), and not in its count;
  - is **never tried by the automatic run** (`CandidatesAsync` already skips any order with a standing row in the mode,
    except a `Failed` one with an account-fault code — `Deferred` is not `Failed`, so it is skipped);
  - **can be issued by hand**: the drawer offers "Faturayı kes" exactly as for a `Failed`/`Unissuable` row, and the
    issue goes through. On success the row is re-attempted in place (`Invoice.Retry`) and ends `Pending`/`Sent`/
    `Issued`; on a new refusal it becomes `Failed`/`Unissuable` again and therefore returns to "Kesilemeyenler" — which
    is why no undo is needed;
  - may also be marked "Başka yerde kestim" (the order was invoiced elsewhere after all). Its undo returns it to
    `Deferred`. So `StatusBeforeElsewhere` may hold 7, and the check constraint
    `CK_Invoices_ElsewhereKeepsItsStatus` becomes `[StatusBeforeElsewhere] IN (4, 5, 7)`.
- **Rule to keep in one place (domain):** "has no invoice and may be issued" = `Failed`, `Unissuable`, `Deferred`;
  "has no invoice and the owner has something to do" (= unresolved, the list, the bell, fiş badges) = `Failed`,
  `Unissuable` only. Today both are `InvoiceStatuses.IsUnresolved`; the issuing paths (`InvoiceIssuer.IssueAsync`,
  `EnsureNotInvoicedAsync`, `Invoice.Retry`, the drawer's `issuable`) must use the first, the lists the second. The
  frontend mirrors the same two helpers in `invoice-labels.ts`.
- **Figures and kind on a `Deferred` row:** a row held after a refusal still carries its figures and kind; one held
  after "Unissuable" has none (total 0, no lines). Show figures and kind when the row has lines, hide them when it has
  none — decided from the row's data, not from a remembered earlier status.
- **Faturalar opens an order in place:** tapping an online order's row on Faturalar opens the order drawer on
  Faturalar (today it moves to the ikas page). A fiş row still opens the fiş screen. (User, 2026-10-20.)
- **Faturalar status filter:** add "Şimdilik kesme". Also fix today's bug: "Kesildi" appears twice because `Sent` and
  `Issued` share the label. The filter shows **one** "Kesildi" option; choosing it lists both `Sent` and `Issued`
  (backend: `Status = Issued` matches `Sent` too, or the query takes a set — builder's choice, but the API contract
  must say which).
- Endpoint: TenantAdmin, on the ikas order group, beside `.../invoice/elsewhere`. 409 with a dedicated error when the
  row is not `Failed`/`Unissuable`; concurrency like `MarkOrderInvoicedElsewhereCommand` (row version → 409).

### B — Noticing cancellations and refunds

- **Where:** inside the existing per-tenant turn (`InvoiceAutoIssueRun.RunAsync`, run by `InvoiceAutoIssueJob.RunTenantAsync`
  under the tenant lock, every 5 minutes). No new Hangfire job.
- **Which tenants:** the dispatcher (`TenantsAsync`) adds a third group: tenants that have invoicing settings, an ikas
  connection, and at least one **order** invoice row in their current mode whose status is not `InvoicedElsewhere`.
  So a tenant with automatic invoicing **off** is still checked.
- **Order inside the turn:** settle unsettled invoices (as today) → **closure check** → automatic issuing (as today,
  only if switched on). The closure check runs whether or not automatic invoicing is on; it needs only the Marketplace
  module (`EffectiveModules()` contains `Marketplace`), the ikas credentials, and settings.
- **What it asks ikas:** a new read "orders changed since T" **without** the payment filter (`listOrder` with only
  `updatedAt >= T`, paged like `ListPaidOrdersChangedSinceAsync`), returning the fields listed below (line items
  included). Kept apart from the paid-orders read (that one must stay paid-only for issuing).
- **Watermark:** new column **`InvoicingSettings.ClosuresCheckedUntil`** (`DateTimeOffset?`), per tenant, independent of
  `AutoIssueCheckedUntil` (which is reset when automatic invoicing is switched off). The read starts at
  `ClosuresCheckedUntil − Overlap` (the same overlap constant as the issuing read). The watermark advances to the
  moment the read **started**, and only after the whole check succeeded; any failure (ikas down, credentials revoked)
  leaves it where it was, logs, and does **not** halt automatic invoicing or notify. Thus hours of downtime are caught
  up on the next turn.
- **First run** (watermark null): start from the `Created` of the tenant's oldest order invoice row in the current mode
  (minus overlap). One large paged read once; nothing older can matter because we hold no invoice older than that.
- **Which orders matter:** only orders we hold an order-invoice row for that **stand in the tenant's current mode** —
  the codebase's own rule, `StandingIn` (`InvoiceQueries.cs`): the current mode's rows plus a live
  `Pending`/`Sent`/`Issued` row from any mode, because that is the order's real legal invoice. A tenant that went live
  and later moved back to test is still warned about its live invoices. The same rule picks the dispatcher's third group
  and the first run's starting row. Everything else in the read is ignored.
- **Verified in the ikas development store `dev-kuyumsmart` on 2026-10-20** (API `cancelOrderLine` / `refundOrderLine` on
  sample orders; log in this session's scratchpad, `ikas-closure-test*.log`):

  | Action | Order `status` | Package status | Payment status | Line statuses | `updatedAt` |
  |---|---|---|---|---|---|
  | Refund 1 of 3 lines (paid, delivered) | `PARTIALLY_REFUNDED` | `PARTIALLY_REFUNDED` | **`OVER_PAID`** | that line `REFUNDED` | moved |
  | Refund the remaining lines | `REFUNDED` | `REFUNDED` | **`OVER_PAID`** (never `REFUNDED`) | all `REFUNDED` | moved |
  | Cancel 1 unfulfilled line (paid order) | **`CREATED`** (unchanged) | `PARTIALLY_FULFILLED` (unchanged) | `PARTIALLY_PAID` | that line `CANCELLED` | moved |
  | Cancel every unfulfilled line left (paid; two lines fulfilled) | **`CREATED`** | `PARTIALLY_FULFILLED` | `PARTIALLY_PAID` | 4 `CANCELLED`, 2 `FULFILLED` | moved |
  | Cancel an unpaid order's only line | — | — | — | — | ikas refused (`REFUND_ORDER_PAYMENT_ERROR`, sample data) |

  Conclusions the design rests on:
  - **`updatedAt` moves on every cancel and refund**, and "changed since T" (no payment filter) returned exactly the
    touched orders. The changed-since read is reliable; **there is no daily re-check** (it was considered as a safety
    net, and a status-filtered re-check could not have seen line-level cancels anyway).
  - **A cancel is visible only on the order's lines** — the order's own status and package status do not change, even
    when every unfulfilled line is cancelled. **Payment status is no guide to a refund** (`OVER_PAID`, never
    `REFUNDED`). So closure is decided from the **line items**, with the order-level fields as a second signal.
  - `orderedAt` combines with `orderPaymentStatus`, `orderPackageStatus` and `status` filters in one call (verified;
    not needed now that there is no re-check).
- **The read therefore asks for** `id`, `status`, `orderPackageStatus`, `cancelledAt` and `orderLineItems { status
  quantity }` per changed order.
- **What counts as closed — final states only, requests are ignored.** Lines are counted by quantity; a line is
  *closed* when its status is `CANCELLED` or `REFUNDED`:

  | ikas says | Closure |
  |---|---|
  | every line closed, or order `status` `CANCELLED`/`REFUNDED`, or `cancelledAt` set | **full** |
  | some lines closed, or order `status`/package `PARTIALLY_CANCELLED`/`PARTIALLY_REFUNDED` | **partial** |
  | lines or order only `CANCEL_REQUESTED`, `REFUND_REQUESTED`, `REFUND_REQUEST_ACCEPTED`, `RETURN_*`, anything else | nothing (yet) |

  Kind: **refunded** if any closed line (or the order) is `REFUNDED`, else **cancelled**. So four values: Cancelled,
  PartiallyCancelled, Refunded, PartiallyRefunded. Full beats partial. The full-cancel row of the evidence table could
  not be produced (ikas refused on unpaid sample orders); the line rule covers it whatever the order-level fields read.
- **Recorded on the invoice row:** `ChannelClosure` (enum above, nullable), `ChannelClosedAt` (when we noticed),
  `ClosureHandledAt` (nullable, set by "Hallettim"). If a later turn sees a **different** closure than the recorded one
  (partial → full), it records the new one, clears `ClosureHandledAt`, and the owner is warned again. The same closure
  seen again changes nothing. An order ikas later reopens is not cleared (rare; out of scope).

### C — Warning and the "İptal / İade" tab

- **Who is warned:** an order invoice row whose invoice exists at PayFlex — status `Sent` or `Issued` — with a
  `ChannelClosure` and no `ClosureHandledAt`. `InvoicedElsewhere` rows are never warned about (we issued nothing).
  A `Pending` row with a closure is warned about as soon as it settles to `Sent`/`Issued` (the settle step checks).
- **A warned invoice PayFlex refuses afterwards** (`Sent` → `Failed`): no invoice exists any more, so the row leaves the
  tab without "Hallettim" — that is correct, not a lost warning. A fully closed order then reads as in part D; a partly
  closed one returns to "Kesilemeyenler" like any refusal.
- **Notification:** a new `NotificationType` (e.g. `InvoicedOrderClosed`) to the tenant's TenantAdmins through
  `TenantOwnerNotifier`, written **once per (invoice, closure kind)**, opening the order's drawer. Text in the spirit
  of: "#4346'nın faturası kesilmişti; sipariş ikas'ta iade edildi. İptal ya da iade belgesi gerekebilir — muhasebecinle
  kontrol et." Partial kinds say "kısmen iade/iptal edildi".
- **Tab:** on the ikas orders screen, a third tab **"İptal / İade"** beside "Siparişler | Kesilemeyenler", with a count of
  the rows above, phone-first. **Every tab on that screen has the "Siparişler" tab's shape** (user, 2026-10-20):
  `app-filter-panel`, a lazy `p-table` on a desk, cards on a phone. "Kesilemeyenler" — today a plain list — is brought
  to the same shape. Filters: Kesilemeyenler — status, period, order-number search; İptal / İade — closure kind,
  period, order-number search. Each row: order number,
  invoice number, closure kind (partial ones labelled "kısmi"), when noticed, total; tapping opens the drawer; a
  **"Hallettim"** button on the row.
- **Drawer:** the invoice card shows the same warning as a message, with "Hallettim", for the owner — worded for the
  invoice's own mode: only a live invoice sends the owner to the accountant; a demo or test one says GİB never
  received it and there is nothing to do (final review).
- **"Hallettim":** TenantAdmin only; sets `ClosureHandledAt`; the row leaves the tab and the count. No undo (it hides a
  warning, nothing else).
- Visible to TenantAdmin only — the same audience as "Kesilemeyenler" (the marketplace invoicing group is
  `TenantAdminPolicy`, module `Marketplace`).

### D — "Kesilemeyenler" cleans itself

- A `Failed`, `Unissuable` or `Deferred` row whose order is **fully** Cancelled or Refunded leaves "Kesilemeyenler"
  (and is excluded from it), and its card and tag read **"İptal edildi — fatura gerekmez"** (or "İade edildi — fatura
  gerekmez"). This is the label, derived from status + full closure; no new status. The drawer's card says so in a
  short note in place of the refusal's help, and offers neither "Şimdilik kesme" nor "Başka yerde kestim" (final
  review).
- **Partially** cancelled/refunded orders **stay** in "Kesilemeyenler" — part of the sale still needs its invoice.
- No notification for D (nothing to do).

## Constraints

- Tenant isolation: background code reads past the tenant filter (`IgnoreQueryFilters([QueryFilters.Tenant])`) and
  names the tenant in every query, as the run does today.
- No legacy compatibility (fresh system): no shims for old rows or queued jobs; one migration for the new status
  usage, the three closure columns, `ClosuresCheckedUntil`, and the updated check constraint.
- All six translation files (backend `AppTranslations.{tr,en,de}.json`, frontend `{tr-TR,en-US,de-DE}.json`); the API
  client regenerated with Orval.
- Mobile-first: the tab, its rows and the drawer messages checked at 375×667.
- ikas: one extra paged read per checked tenant per turn; ikas limits are per tenant app, so this does not compete across
  tenants. The automatic run's worker count (`AutoIssueWorkers = 4`) is unchanged by this work.

## Left to the builder

- Names of endpoints, commands, errors, the notification type and enum members (follow existing conventions).
- Whether the Faturalar "Kesildi" filter is a backend mapping or a set parameter (must be stated in the API doc).
- Exact wording of messages within the meaning above; layout of the tab within the existing tab's pattern.
- Indexes for the new reads (the tab's list, the dispatcher's third group).
- Test layout. Must cover at least: hold → not listed, not auto-issued, issuable by hand; hold → refused again → back
  in the list; closure while down → caught on next turn; watermark not advanced on failure; partial vs full; partial →
  full re-warns; one notification per kind; InvoicedElsewhere never warned; StoreStaff gets 403 on every new endpoint.
