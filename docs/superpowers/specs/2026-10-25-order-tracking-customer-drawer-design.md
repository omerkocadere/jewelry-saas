# Sipariş Takip — the customer drawer, the customer note, and the customer in the order form

**Date:** 2026-10-25 · **Module:** `OrderTracking` · **Branch:** `feat/order-tracking` (on top of `7750fd22`, the
customer register)

## Why

The customer register (`WhatsAppCustomer`) shipped as records with add / edit / merge / delete on "WhatsApp
müşterileri". Using it, the user found:

- Row actions were a `p-menu` behind "⋮" — the design system's rule is a row actions cell of `text` icon-only buttons
  (`info` pencil, `danger` trash) (`docs/platform/DESIGN-SYSTEM.md`).
- The customers page cannot be filtered by province / district, nor sorted by orders, returns or last order.
- The dialog's address is one line; it should be a textarea like the order form's.
- Typing "Nural" into the order form's name box suggested nothing: the registered-customer search is a separate box,
  and only on a new order. The suggestion should be the name box itself, and show each customer's orders and returns.
- A customer with returns must be warned of, prominently, whenever the tenant is on an order of theirs — new or edit.
- Clicking a customer should open a customer drawer listing their orders; jumping to the filtered order list becomes
  an action button there.
- The tenant wants a note on a customer, seen while typing a new order.
- Phones should look the same everywhere: a number the form cannot read should not be stored; a foreign number is
  allowed with its country code; the one unreadable number stored today (PROD: Nilgün Kalkan, `53546112181`) is cleared.

The user delegated the design ("best practice"); answers given: the note is seen on a new order too; the drawer's
order table columns (no, date, parcel state, pieces, total) are enough "for now"; foreign customers do occur; delete
the wrong phone.

## Already built (uncommitted, in the tree) — keep

- `GetOrderCustomersQuery`: `City` / `District` filters on the record's last address; `SortColumns`
  `name`, `orderCount`, `returnCount`, `lastOrderedAt` (= last order date, else the record's creation); default
  `lastOrderedAt desc`; returns counted in the projection. Tests in `WhatsAppCustomerCommandsTests`
  (`List_FiltersByCityAndDistrict`, `List_SortsByOrders_Returns_AndLastOrder`).
- `customer-list`: province / district selects in the filter panel (`{ name }` options, `filterLocale="en"`, the
  province change clears the district in one write), sortable headers, and the row actions cell (pencil `info`,
  new order `pi-cart-plus` `secondary`, trash `danger`) on desk and phone. Delete of a customer with orders answers
  at once with a warn toast saying how (merge via Düzenle) — no confirm that can only fail.

## Goals

1. **Customer drawer** — one component, opened from everywhere a customer is named.
2. **Customer note** — one free-text note per customer.
3. **The name box is the customer search** — new order and edit alike, with orders and returns in each suggestion.
4. **Return warning wherever an order of a known customer is being typed or edited**, prominent.
5. **One phone rule**: a Turkish number in E.164, or a foreign number `+<country><number>`; anything else refused.
6. The dialog's address (and the note) are textareas; the dialog's province / district selects fold like the list's.

## Non-goals

- A dated log of notes (one note, edited in place — *my call*; calls already have their own dated log).
- Columns beyond no / date / parcel / pieces / total in the drawer's table ("yeterli şimdilik").
- Blocking an order for a customer with returns — it warns, never refuses (*my call*).
- Any change to web (ikas) orders' phones or customers.

## Design

### Customer note

- `WhatsAppCustomer.Note` (`string?`, ≤ 2000 — `WhatsAppCustomer.NoteMaxLength`), cleaned like an order's notes.
- Written in the one customer form (below) — add and edit — and nowhere else.
- Read in: the customer drawer (under the contact), the order form's customer box (below), the order drawer's customer
  section.
- On a merge the kept record's note stays; the merged record's note is appended to it on a new line when both have
  one, clipped at the limit (*my call*: a merge must not lose what the tenant wrote; two full notes are rare).

### Customer drawer (`app-customer-drawer`, `features/order-tracking/customer-drawer/`)

- A `p-drawer` from the right, like the order drawer; full screen on a phone. Input: the customer's id. It reads
  `GET customers/{id}` (extended: `Note`, `Key`, `OrderCount`, `ReturnCount`, `AllOrders`) and the orders with the
  existing `GET orders?CustomerKey=…` (both channels, newest first, paged) — no new orders endpoint.
- **Top:** name, phone, last address; tags "N sipariş" and, when any, "M iade" (`danger`); the note.
- **Actions:** Düzenle (the drawer turns into the customer form in place — a medium form edited beside its context,
  the side-sheet pattern; a merge from there leaves the drawer on the kept record), Yeni sipariş (`/order-tracking/new?customer={id}`), "Siparişlerini
  listede gör" (`/order-tracking?customer={key}` — today's filtered list), Sil (only when it has no order; the same
  rule as the page).
- **Orders:** a lazy `p-table` (`TableState`) on a desk — no, date, parcel state, pieces (product names), total; a
  stacked list on a phone. A row opens that order's drawer **stacked over the customer drawer**; closing it returns to
  the customer, so several of their orders are looked through in a row. Every host of the customer drawer (orders page,
  customers page, order form) also hosts the order drawer — on the order form nothing navigates, so a half-typed order
  is never lost. The order drawer's customer name, when the customer drawer is already open under it, closes the order
  drawer (back); otherwise it opens the customer drawer over it. At most one of each is open. (UX research: stacked
  modals are discouraged, a drawer over a drawer with a clear way back is accepted; the user: "best practice UX ne ise".)
- **Opened from:**
  - customers page: the customer's name (today it opens the filtered list — that moves to the drawer's action);
  - orders list (desk and phone): the customer's name; the "N. sipariş" tag stays a plain tag;
  - order drawer: the customer's name (today's "Siparişlerini gör" link goes);
  - order form (new and edit): "Müşteriyi gör" in the customer box, once the customer is known.
- A web order whose phone and name match a WhatsApp record opens that record's drawer; a web order with no record
  shows its name without a link. The list / detail DTOs carry `CustomerId` = the order's own, else the record of its
  `CustomerKey` (one batch lookup per page in `TrackedOrderReadModel`).

### One customer form (`customer-form`)

The fields (name, phone, province, district, address, note), the clash check and the merge offer live in one component:
the customers page's "Yeni müşteri" and the row's pencil show it in a dialog (a short focused task over the list), and
the drawer shows it in place for Düzenle. `customer-clash.ts` stays its
pure helper.

### The order form's customer box

- The name input is a `p-autocomplete` over the register (`getOrderCustomers({ SearchTerm })`, ≥ 2 letters, 300 ms),
  free text allowed, `optionValue="name"` so the field stays the typed / picked name. Each suggestion: name, phone,
  place, "N sipariş", and "M iade" in `danger` when any. Picking fills phone and, when the record has one, the address
  (an address-less record keeps what was typed — today's rule). The separate "Kayıtlı müşteri ara" box goes.
- **Known customer** = a record matching the typed name + phone (the existing debounced `getCustomerHistory`, extended
  to return the record id and note). In edit mode the order itself is left out of the counts.
- **Returns are warned of with or without a record**: a name + phone matching only returned web orders still raises
  the warning (today's behaviour — the cash-on-delivery web return is the case that started it), just without the note
  and the "Müşteriyi gör" link.
- **The box under the customer fields** (top of the form, not the sticky footer):
  - with returns → `p-message severity="warn"`: "Bu müşterinin 2 iadesi var · 5 siparişi var. Göndermeden önce ödemeyi
    alın." + the note + "Müşteriyi gör";
  - without returns → a quiet info line: "Bu müşterinin 4. siparişi olacak" (new) / the counts (edit) + note + link.
- The sticky footer keeps a one-line reminder when there are returns ("2 iade — ödemeyi alın"), so it is seen again at
  "Kaydet".
- Edit mode's existing customer-change question (correction / another customer) is unchanged.

### Phones

- `TrackedOrderFormRules.PhoneOf` becomes the one rule, used by the order form, the customer dialog and every customer
  record: `AddressParser.NormalizePhone` (Turkish → `+90…`), else a foreign number — the input starts with `+` (or
  `00`), its digits are 8–15 long and do not start with `90` → `+<digits>`; else **invalid**.
- Validators (order create / update, customer add / update) refuse an invalid phone with
  `Validation.OrderTracking.Phone.Invalid` ("Telefon numarası okunamadı…" — exact text in the translation files), so
  everything stored is either `+90…` or `+<foreign>`.
- New web orders take the same rule where it reads (`IkasOrderTranslator`: `PhoneOf(x) ?? x.Trim()` — a sync never
  refuses an order over its phone), so a foreign web customer's key matches their WhatsApp record. Stored web rows are
  not rewritten.
- `formatPhone` (frontend) shows `+90…` the Turkish way and a foreign number as `+49 151 …` grouped by threes, or as
  stored.
- **PROD data:** Nilgün Kalkan's phone (`WhatsAppCustomers.Id = 1`, `TrackedOrders.Id = 959`, tenant 6) is cleared:
  phone empty, `Key` / `CustomerKey` re-derived (`TrackedOrder.KeyOf(name, "")`), `PhoneSearchKey` empty — in one
  guarded `sqlcmd` transaction run by me on the user's explicit word ("sil gitsin"), with a backup and an undo script,
  never a migration (hard-coded ids would hit KuyumSmartTest and the Azure test site). The next edit of that order or
  customer must give a valid number. Any other stored WhatsApp phone the new rule would store differently is reported,
  not changed (*my call*: only the one named). KuyumSmartTest data is not cleaned (the user: test data does not matter).

### The dialog

- Address and note are `pTextarea` with `autoResize`, like the order form.
- Province / district selects use `{ name }` options and `filterLocale="en"` (the list's folding).

## Anti-goals

- A warning that only shows at the bottom of a long form on a phone.
- Two places to write the same note.
- A stack with no way back: closing the top drawer always shows the one under it.

## Left to the builder

- Component split inside `customer-drawer/`, the exact copy (translations in all six files), tests' layout.
