# Sipariş Takip — WhatsApp customers as records, and deleting a mistaken order

**Date:** 2026-10-24 · **Module:** `OrderTracking` · **Branch:** `feat/order-tracking`

## Why

Today a WhatsApp "customer" is not stored anywhere: it is every WhatsApp order that carries the same phone and folded
name (`TrackedOrder.CustomerKey`), and the "WhatsApp müşterileri" page groups orders by that key. So a customer can be
neither added (nothing exists without an order) nor edited or deleted in one place. The user, plainly: "müşteri ekleme,
edit yapma gibi şeyler neden yok … silme de olacak … best practice bir şekilde yap". The deletion case they named is
**a record opened by mistake** — they just had to ask for a test order to be deleted on PROD by hand (#938 on Eli Star),
because an order can only be cancelled in the app.

The user delegated the design ("en best practice, en kullanışlı tasarımı yapacaksın"). Everything below marked
*(my call)* is a decision made under that delegation.

## Goals

1. **A WhatsApp customer is a record**: name, phone, last address. It exists without an order.
2. **Add** a customer from the customers page.
3. **Edit** a customer in one place; their WhatsApp orders' name and phone follow.
4. **Merge** two records that are one person (the realistic mistake: "Memet Yilmaz" and "Mehmet Yılmaz").
5. **Delete** a customer opened by mistake.
6. **Delete** a WhatsApp order opened by mistake.
7. The order entry form keeps working as it does: pick a known customer or type one; a new one is recorded on save.

## Non-goals

- Web (ikas) customers in the register — ikas owns them and the sync would overwrite any edit *(my call)*.
- A customer's own notes, tags, or call history — nothing asked for it.
- Deleting a web order — the next sync brings it back.
- KVKK erasure ("bilgilerimi silin") — not asked; a different, larger feature.
- Linking the KuyumSmartTest data that exists today — the user: "test verisi hiç önemli değil". PROD has **no** WhatsApp
  order on any tenant (checked 2026-10-24), so no data needs carrying over anywhere. No backfill.

## Anti-goals (would be a failure even if it works)

- A delete that silently takes orders, or their history, with it.
- An edit that changes the address on an order already shipped.
- Two records for the same phone + name.
- A form that guesses a customer and links the order wrongly without the tenant seeing it.

## The model

### `WhatsAppCustomer` (new entity, `Domain/OrderTracking/WhatsAppCustomer.cs`)

`BaseAuditableEntity<int>, ITenantEntity` — the same base as `TrackedOrder`.

| Field | Rule |
|---|---|
| `Name` | required, ≤ `TrackedOrder.NameMaxLength`, cleaned like an order's (`OrderText.Clean`) |
| `Phone` | required, **exactly the order form's rule** *(my call)*: 10–12 digits, stored as `TrackedOrderFormRules.PhoneOf` makes it — E.164 when `NormalizePhone` can, else as typed, trimmed. Every phone an order accepts makes a valid record, so saving an order never fails on its customer |
| `City`, `District`, `AddressLine` | optional; the **last address** — offered to the next order. If a city is given it must be one of the 81, and a district one of that city's (the order form's rule) |
| `AddressAt` | when that address became the customer's — see "The last address" |
| `Key` | derived: `TrackedOrder.KeyOf(Name, Phone)` — phone + folded name. **Unique per tenant** (`(TenantId, Key)`) |
| `SearchKey`, `PhoneSearchKey` | derived, as on an order, so the customers page searches the same way |

The same phone with another name is another customer (Ünal Bey's rule, kept: Gönül / "asdasd").

### `TrackedOrder.CustomerId` (new, `int?`, FK → `WhatsAppCustomer`, `OnDelete Restrict`)

- Every WhatsApp order points at its customer. A web order's is null.
- The order **keeps its own copy** of name, phone and address: it is the document the parcel label is printed from.
- `TrackedOrder.CustomerKey` stays, on every order: it is how a web order (no customer record) is matched to a WhatsApp
  customer for the return warning.

### What reads what

| Question | Answered from |
|---|---|
| "N. sipariş" of a WhatsApp order | the customer's orders by `CustomerId` (new sales, not cancelled, by order date — `CustomerHistory.Recount`, as now) |
| Return warning (either channel) | WhatsApp orders by `CustomerId` + web orders whose `CustomerKey` = the customer's `Key` |
| The customers page | the `WhatsAppCustomers` table, with counts from their orders |
| The order list's "one customer" filter (`?customer=`) | stays on `CustomerKey`, so it shows the customer's web orders too |

## Behaviour

### Customers page ("WhatsApp müşterileri")

- Lists the **records**, newest activity first (last order date, else the record's creation date), including customers
  with no order ("0 sipariş").
- Columns stay as they are (name, phone, place, order count, return count, last order), plus a row menu:
  **Düzenle · Yeni sipariş · Sil**. On a phone the row keeps its tap (open their orders) and gets a "⋮" button for the
  menu *(my call: actions must be reachable at 375 px without a second screen)*.
- **"Yeni müşteri"** button in the page header → the customer dialog, empty.

### The customer dialog (add and edit; `p-dialog` via `app-dialog`)

Fields: name, phone, city, district, address. Saving:

- **Add**: if a customer with that phone + name already exists → refused with "Bu müşteri zaten kayıtlı" and a link that
  opens that customer's dialog *(my call: never a second record, never a silent merge on add)*.
- **Edit, same key** (a spelling fix — "Ahmet ornek" → "Ahmet Örnek"): saved; every WhatsApp order of the customer takes
  the new name and phone (one history step each, as today's correction).
- **Edit to another customer's phone + name**: the dialog does not save; it shows "Bu bilgilerle *X* zaten kayıtlı (*N*
  sipariş). İki kayıt birleştirilsin mi?" with **Birleştir** / **Vazgeç**. Merge = this customer's orders move to *X*
  (their name and phone become *X*'s), "N. sipariş" is counted again over the joined orders, this record is deleted.
  *X*'s address is kept unless this dialog's address was changed *(my call)*.
- **Address**: changes only the record's last address. Orders keep theirs — a shipped parcel went where it went.

### Deleting a customer

- Allowed only when the customer has **no orders at all** (any state). That is the mistaken record.
- With orders: the menu item is disabled with the reason "N siparişi var — yanlış kayıtsa doğru müşteriyle birleştirin"
  (the merge above is how a mistaken duplicate with orders goes away).
- A confirm (`ConfirmDialogHelper`) before deleting. Hard delete — nothing points at it.
- Who: any tenant role *(my call: the staff who type orders are the ones who make the mistake; nothing is lost)*.

### Deleting a WhatsApp order

- Allowed only when the order is **WhatsApp**, **cancelled**, and **no other order was made from it** (a resend or repair
  points at it via `SourceOrderId`).
- Who: the **owner** (`TenantAdminPolicy`) *(my call: a delete loses the order's history; cancelling stays everyone's)*.
- Where: the order drawer, on a cancelled WhatsApp order: "Siparişi sil", behind a confirm that names the order.
- Hard delete with its pieces, calls and history steps (they cascade already). The customer record stays (it may now have
  no orders and can then be deleted itself). Counts need no recount: a cancelled order counts for no one after it.
- The order number is not reused (the counter only goes up; web and WhatsApp share it).

### The order entry form

- "Kayıtlı müşteri ara" searches the **register** and fills the form, as now; and the page can open filled
  (`/order-tracking/new?customer={id}`, the customers page's "Yeni sipariş").
- On save the server finds the customer by the typed phone + name (`Key`) or **creates** one; the order points at it, and
  the customer's last address becomes this order's address.
- Editing an order keeps today's rules, now acting on the record:
  - same key, other spelling → the customer record and all their WhatsApp orders take it (no question);
  - another key, the customer has other orders → the form asks, as today:
    - **"Müşterinin bilgisini düzelt"** = edit the customer record (all their orders follow; if the new key is another
      existing customer, the two are merged — the form's choice is the tenant's answer, as today);
    - **"Bu sipariş başka bir müşterinin"** = the order moves to the customer of the new key (found or created); both
      customers are counted again.
  - another key, no other order → the order's customer record is simply edited; if the new key is another existing
    customer, the two are merged (the empty record goes), as "Müşterinin bilgisini düzelt" does.
- The returning-customer warning (earlier returns) and "N. siparişi olacak" read the register.

### The last address *(my call)*

Today the customers page offers the address of the customer's **latest order by order date**, not by when it was typed
(an order typed today from last week's chat holds last week's address). The record keeps that rule with `AddressAt`:

- An order's address becomes the customer's when the order is saved (created, edited, or moved to them) **and its
  `OrderedAt` is not earlier than `AddressAt`**; `AddressAt` becomes that `OrderedAt`. A backdated order, or an edit of
  last month's order, leaves a newer address alone.
- Editing the address in the customer dialog sets it with `AddressAt` = now: the tenant's own word is the newest.
- A customer added without an order and without an address has none; the first order gives it one.

### Resends and repairs *(my call)*

A resend or repair is a WhatsApp order, so it points at a customer like any other: the handler finds or creates the
customer from the source order's name and phone (a returned **web** order's customer becomes a WhatsApp customer here —
that is exactly when the tenant starts talking to them on WhatsApp). The phone rule above means the web shop's phone always
makes a valid record.

### A new order with an existing customer's details

Typed with a known phone and a name that folds to the same key ("ahmet örnek" for "Ahmet Örnek"): the order links to that
customer and keeps its own typed spelling; the record's spelling is not changed by a new order — only by an edit
(the order edit's spelling rule, or the dialog).

### Concurrency

Two saves creating the same new customer at once: the unique `(TenantId, Key)` index refuses the second insert; the
handler catches `DbUpdateException`, reads the customer the first one created, and links to it (the resend handler's
pattern).

## API (all under `/api/order-tracking`, module `OrderTracking`)

| Method | Route | Policy | What |
|---|---|---|---|
| GET | `customers` | any tenant role | the register, paged, `SearchTerm` (exists — now reads the table) |
| GET | `customers/{id}` | any tenant role | one customer, for the dialog and `new?customer=` |
| POST | `customers` | any tenant role | add → 201 with id; 409 `CustomerExists` (the dialog finds the existing record itself) |
| PUT | `customers/{id}` | any tenant role | edit; 409 `CustomerExists` when the key is another's unless `Merge = true` |
| DELETE | `customers/{id}` | any tenant role | 409 `CustomerHasOrders` when it has any |
| DELETE | `orders/{id}` | owner | 409 `NotCancelled` / `ChannelOwned` / `HasCopies` |
| GET | `customers/history` | any tenant role | unchanged contract; reads the register |

Errors are `OrderTrackingErrors` entries with translations in all six files.

## UI copy (tr, final wording in the translation files)

- "Yeni müşteri", "Müşteriyi düzenle", "Müşteriyi sil", "Siparişi sil", "Yeni sipariş"
- "Bu müşteri zaten kayıtlı."
- "Bu bilgilerle {{name}} zaten kayıtlı ({{count}} sipariş). İki kayıt birleştirilsin mi?"
- "{{count}} siparişi var — yanlış kayıtsa doğru müşteriyle birleştirin."
- "#{{number}} siparişi silinecek. Bu geri alınamaz."

## Constraints

- Mobile first: every action works at 375×667; dialogs are `app-dialog`; a row menu is a PrimeNG `p-menu` on a button.
- PrimeNG first (check the MCP for `p-menu`, `p-dialog` usage on 22.1.3).
- Never trust a client tenant; every command `ITenantScoped`; the global filter scopes the reads.
- No backfill, no shim for old rows. A WhatsApp order with a null `CustomerId` (KuyumSmartTest's old rows only) simply
  belongs to no customer; editing it links it (the edit finds-or-creates by key).
- Regenerate the client with Orval; never hand-edit `core/api`.
- The migration adds a table and a nullable column — nothing destructive; PROD gets it through Manage-KuyumSmart.
- Commit only when the user says so.

## Left to the builder

- Exact component split on the frontend (a `customer-dialog` component in `customer-list/` is expected).
- The `p-menu` vs. an inline button group on desktop, as long as phone and desk both reach every action.
- Test layout, following `CustomerCorrectionTests` / `CustomerHistoryTests`.
