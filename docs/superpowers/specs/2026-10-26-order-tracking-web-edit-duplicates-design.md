# Sipariş Takip — editing and cancelling web orders, and duplicate orders

Date: 2026-10-26 · Branch: `feat/order-tracking` · Asked by Ünal Bey through the user.

## Why

Web orders (from ikas) are read-only in the panel today: every field is the web shop's, the sync rewrites them each
turn, and the panel can neither edit nor cancel one. In practice the tenant has to correct them (a wrong address, a
letter, the amount agreed on the phone) and to cancel them. And customers sometimes order the same thing twice — often
two cash-on-delivery web orders — and the tenant wants to see that before it produces the second piece.

## Decisions (the user's)

1. **A web order is edited like a WhatsApp order** — the same "Güncelle" form: customer name, phone, province,
   district, address, the pieces (letters, size, plating…, add/remove), payment method and status, shipping fee, notes,
   order day, urgency, ship-after day.
2. **The amount of a web order is edited as one figure.** The form shows the order's total (e.g. #1006: 1.376,55 —
   the web shop's 5 % havale discount already in it) and the tenant types the new total. Nothing about the discount.
3. **"Güncellendi" moves from the piece to the order, for both channels.** The tenant marks a whole order "Güncellendi";
   there is no per-piece mark any more.
4. **The mark is the only lock.** A web order marked "Güncellendi" is never overwritten by ikas again. There is no other
   lock.
5. **On a web order the tenant can also change** the payment boxes in the drawer, the carrier information and the
   status (the "Kargo bilgisi" dialog).
6. **A web order is marked "Güncellendi" by itself when the tenant changes it by hand**, and the tenant is told so before
   it saves. A WhatsApp order is marked only by the switch.
7. **A web order can be cancelled in the panel at any time.** The confirmation warns that the order must also be
   cancelled on the ikas site.
8. **Duplicate orders:** orders with the same customer name, phone and product name are marked "Mükerrer olabilir".
   - Shipped orders are **not** excluded (a duplicate can be placed after the first one shipped).
   - Only orders placed within N days of each other; **N is configurable** by the owner (default 10).
   - The warning shows on the Orders page, the Customers page and the customer drawer (customer details).
   - The tenant can **dismiss** it ("Bu mükerrer değil") when the orders are not duplicates.

## Design calls (mine — the builder may follow them as written)

### The "Güncellendi" mark, on the order
- `TrackedOrder.MarkedUpdatedAt` replaces `TrackedOrderLine.MarkedUpdatedAt`, which is dropped. The form's per-piece
  switch becomes one switch for the order, beside "Acil"; on a new order it is not shown. It is set and cleared only
  by that switch — on, it stamps the moment; off, it clears it — except that a hand change to a web order turns it on
  (below).
- My call: the same switch also sits in the order drawer beside "Acil", saved on the tap like "Acil" — so a payment
  or parcel changed in the drawer can be marked without opening the form. One command for it
  (`MarkTrackedOrderUpdatedCommand(Id, Marked)`), cancelled orders refused. `OrderLineDraft.MarkUpdated` / `TrackedOrderForm`'s per-line
  `MarkUpdated` go; the update command takes one `MarkUpdated`.
- History: new steps `OrderMarkedUpdated` / `OrderUnmarkedUpdated` ("Güncellendi olarak işaretlendi" / "Güncellendi
  işareti kaldırıldı"). The old `PieceMarkedUpdated` steps
  already in the history stay readable as they are.
- List: the mark shows once on the order (desk and phone), not under a piece; the "Güncellenenler" filter asks the
  order's mark; the Excel filter follows. The order drawer shows it by the status tags.
- **Data:** PROD holds piece marks. The migration copies, per order, its earliest piece mark to the order before it
  drops the column — the marks the tenant set are not lost.

### Editing a web order
- `TrackedOrder.EditManual`'s `IsManual` guard is lifted; the same command (`UpdateTrackedOrderCommand`) and form serve
  both channels. Rules that stay channel-specific:
  - A web order has no WhatsApp customer record (`CustomerId` stays null): the customer-record linking
    (`LinkCustomerAsync`, `CustomerChange`, merge/rename of records) runs only for WhatsApp orders.
  - **Total:** a WhatsApp order's total is its pieces + shipping, as today. A web order's total is sent as a figure
    (`UpdateTrackedOrderCommand.Total`, required for a web order, ignored for a WhatsApp one) and stored as given; the
    form shows a "Tutar" box in place of the computed total for a web order, and hides the per-piece price boxes there
    (the web shop's piece prices stay stored as they were).
  - The customer's own note from the web shop (`CustomerNote`) stays read-only.
  - A web piece's ikas-only data (`ExternalLineId`, extra options, a product the catalogue never knew) is kept through
    the edit as the resend path already does.
- **Drawer payment boxes** (`ChangePayment`) and the **"Kargo bilgisi" dialog** (`RecordShipment`) open to web orders.
- **A hand change marks a web order** (the user): a "Güncelle" save that changes something, a drawer payment change,
  or a "Kargo bilgisi" save that changes something sets `MarkedUpdatedAt` when it is not set — in the domain, in the
  same step as the change, so no path can skip it. The form's switch on a web order is therefore on after any change;
  the tenant may still turn it off on purpose (the order then follows ikas again), after one confirm on a web order:
  "İşaret kalkınca ikas bu siparişin bilgilerini yeniden yazar." Terms, calls and stages mark nothing:
  the sync never touches them.
- **The warning, before the save** (the user), only on a web order not yet marked:
  - "Güncelle" form and "Kargo bilgisi" dialog: a line under the save button once something changed — "Kaydedince
    sipariş 'Güncellendi' olur: ikas bu siparişin bilgilerini artık değiştirmez."
  - Drawer payment boxes (saved on the change, no button): a confirm dialog before the first change, with the same
    sentence; after that the order is marked and nothing is asked again.
  - The drawer's "Güncellendi" switch on a marked web order carries an `app-explain` naming what ikas still writes
    (an empty parcel field, ikas's cancel).
- The drawer's terms (urgency, ship-after day, the tenant's notes), calls and stage moves are untouched by the sync
  already and need no mark.

### What ikas still writes on a marked web order
- **Nothing the tenant owns:** customer, address, pieces, amount, payment, notes, order day.
- **The parcel, only where the panel's is empty** (my call): a tracking number, link, carrier or a shipped/delivered/
  returned day ikas reports fills the panel's field while it is empty, and never replaces one the panel holds. An
  order marked for an address fix still gets its tracking number when the tenant ships it through ikas; a carrier typed
  in the panel stays. The status follows the parcel that results, as `RecordShipment` derives it (`StatusOf`).
- **ikas's cancel still cancels it** (my call): a cancel on the web shop is the customer's, never a value the tenant
  typed.
- **ikas's own status** is always kept apart in `TrackedOrder.ChannelStatus` (nullable, web orders only), written by
  every sync turn, marked or not.
- A cancelled order stays cancelled — ikas never reopens it. An unmarked web order follows ikas entirely, as today.

### Cancelling a web order
- `TrackedOrder.Cancel` allows a web order. It needs no mark: the rule above keeps it cancelled.
- The order drawer of a web order cancelled in the panel shows "Bu sipariş ikas'ta da iptal edilmeli" while
  `ChannelStatus` is not Cancelled; it disappears on its own once ikas reports the cancel.
- The cancel confirmation dialog says the same before the tenant confirms.
- Deleting stays WhatsApp-only (a web order is never deleted; its number came from the web shop).

### Duplicates
- **Rule:** two orders are possible duplicates when — both new sales (`Kind == NewSale`: a resend or a repair is a
  deliberate copy of its source, never a duplicate), both neither cancelled nor returned (a re-order after a return is
  no mistake), neither dismissed, the same `CustomerKey` (phone + folded name), at least one piece of each with the same
  product name, and their order days at most N days apart. Either channel.
- **Product name match:** `TrackedOrderLine.ProductName` compared as stored, under the database's case-insensitive
  collation — a piece's name is the catalogue's (or ikas's), never typed, so one product reads the same on both orders.
  No new column, no backfill.
- **Window N:** `OrderTrackingSettings.DuplicateWindowDays` (int, default 10, 1–60), set by the owner in "Katalog ve
  ayarlar" → "Hazır seçenekler" tab (one number box, saved with the tab).
- **Dismiss:** `TrackedOrder.DuplicateDismissedAt` — "Bu mükerrer değil" on an order in its drawer; a dismissed order
  is neither flagged nor flags others. Reversible ("Mükerrer uyarısını geri getir"). A history step either way.
- **Where it shows** (the user: an icon with a tooltip, never a sentence on every order):
  - Orders list: a warning-coloured icon on the order (desk and phone) whose tooltip names the other order(s)
    ("Mükerrer olabilir: #1006"), and a "Mükerrerler" filter (a switch, like "Aranacaklar"); the Excel filter follows.
  - Order drawer: the same icon by the order number, the other order(s) as links, and the dismiss button.
  - Customers page: the same icon on a customer who has possible duplicates.
  - Customer drawer: the icon on each such order in its order list.
- **What counts, explained once:** an `app-explain` beside the "Mükerrerler" filter and beside the day box in the
  settings — counts: same name + phone + product, at most N days apart, either channel, shipped ones too; does not
  count: cancelled, returned, resend, repair, dismissed. The rule also goes into `docs/order-tracking/ORDER-TRACKING.md`.
- Computed at read time (no stored flag): the list asks for the page's orders' duplicates in one query; the filter reads
  the flagged orders' ids first and narrows the page to them, and the customers page reads those orders' owners once and
  marks its rows after paging — an `EXISTS` inside the paged query took 6–17 s on a thousand orders. One tenant's orders,
  indexed by `CustomerKey`.

## Not in scope
- Writing anything to ikas (the standing rule: nothing goes back to ikas until the user says go live).
- The ring for back-dated typed orders (asked separately, unanswered).
- A web order's customer becoming a WhatsApp customer record, and web customers on the Customers page (the user:
  not now). A web-only customer's duplicates show on the Orders page and the order drawer only.

## Data changes
One migration: `TrackedOrders.MarkedUpdatedAt` (datetimeoffset, null; filled from the pieces' marks, then
`TrackedOrderLines.MarkedUpdatedAt` dropped), `TrackedOrders.ChannelStatus` (int, null),
`TrackedOrders.DuplicateDismissedAt` (datetimeoffset, null), `OrderTrackingSettings.DuplicateWindowDays` (int, default
10). `ChannelStatus` is filled for the web orders already stored, `ChannelStatus = Status` where
`ExternalOrderId` is set: until then only the sync set a web order's status, so it is ikas's. The sync re-reads only
the orders ikas changed since its checkpoint, so left null every web order ikas had cancelled before would read "ikas'ta
da iptal edilmeli" (27 on the test database). A WhatsApp order stays null. A second migration,
`OrderDuplicateIndexes`, widens `IX_TrackedOrders_TenantId_CustomerKey` (INCLUDE Kind, Status, DuplicateDismissedAt,
OrderedAt, Channel, CustomerId) and `IX_TrackedOrderLines_TrackedOrderId` (INCLUDE ProductName) so the duplicate rule
reads neither table's clustered index.

## Verification
Backend tests per rule (a marked web order survives a sync turn, an unmarked one is overwritten; ikas fills an empty
parcel field and leaves a typed one; a hand change marks a web order (form, drawer payment, shipment) and never a WhatsApp one; terms, calls and stages mark nothing; the
migration carries piece marks to the order; panel cancel survives ikas;
`ChannelStatus` clears the warning; the duplicate rule — window, cancel, dismiss, product match, either channel; the
setting's bounds). Frontend specs for the form's "Tutar" box and the tags. A browser check at 375 and 1440 on the
test DB; PROD untouched until the user publishes.
