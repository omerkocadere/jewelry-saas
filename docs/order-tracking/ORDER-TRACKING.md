# Sipariş Takip — Order Tracking

**Last Updated**: October 15, 2026 (phase 1: WhatsApp entry, ikas web orders, per-line stages, calls)

A shop's whole order book on one panel, for a jeweler selling online: every order, whatever it came
through, with its production stage per piece, its parcel and the calls made to its customer. The plan
module is `TenantModules.OrderTracking`; a shop may have it without the counter (`Core`).

Code: `*/OrderTracking/` in each backend layer (`Api/Endpoints/OrderTracking.cs`), the shared ikas
connection in `Api/Endpoints/IkasConnection.cs`, the sync in
`Infrastructure/Services/Background/OrderTrackingSyncJob.cs`, `features/order-tracking/` in Angular.

---

## How the parts fit

- **Two channels, one list.** A WhatsApp order is typed in the panel and lives only there. A web order is
  read from the shop's ikas store by the sync and stored. Both take the shop's next `Number`
  (`TrackedOrderNumbering`, a counter row per shop) — the number the shop says on the phone.
- **The sync** (`OrderTrackingSyncJob`, Hangfire): a dispatcher every two minutes queues one turn per
  shop with the module and an ikas connection, each under a per-shop app lock. A turn
  (`OrderTrackingSync`) reads the catalogue when it is 12 h old or an order names a product it has not
  met, then every order ikas changed since the last turn's start minus five minutes. The checkpoint moves
  only when the whole turn is saved. The owner's "sync now" and a changed variant mapping queue a turn at
  once; a mapping change also re-reads every order since `ImportFrom`.
- **ikas's variant types decide a line's columns**, not their position on a product: `VariantFieldMapping`
  files each type name ("Zincir Uzunluğu", "HARF TÜRÜ") under a panel field once per shop, guessed on
  first sight (`VariantFieldGuess`) and correctable by the owner. An unmapped or ignored type is kept on
  the line as an extra option — nothing ikas sent is dropped.
- **A new order rings every open page of the shop**: `IOrderArrivalBus`, an in-process bus keyed by the
  shop, streamed at `GET /api/order-tracking/orders/stream`. No notification row is written — a few
  hundred orders a week would drown the bell. See [SSE-SCALING.md](../platform/SSE-SCALING.md).
- **The sync spends the shop's ikas call budget** with the Pazar Yeri screens — one app, one budget
  (`IkasShopReader` goes through `IkasAdminApi`, see [IKAS-INTEGRATION.md](../marketplace/IKAS-INTEGRATION.md)).
- **Addresses are checked against Turkey's 81 provinces and 973 districts**, embedded in the Application
  assembly (`OrderTracking/Places/turkey-places.json`, read once from ikas). A district must be its
  province's; the WhatsApp paste is split by `AddressParser` on this server, with no model call — a
  customer's address never leaves it.

## Rules

- **Nothing is written to ikas.** The panel only reads the store: products, the merchant id, orders.
- **Each field has one owner.** What the web shop says — customer, address, lines, amounts, payment,
  cancellation, carrier, delivery — belongs to ikas; the sync rewrites it and the panel cannot edit it on a
  web order. What the shop decides — the kind, a ship-after date, urgency, its notes, each line's stage —
  belongs to the panel, and the sync never touches it (`TrackedOrder.ApplyChannel`). A WhatsApp order
  belongs to the panel whole.
- **Orders are stored**, unlike the Pazar Yeri screens' ([IKAS-INTEGRATION.md](../marketplace/IKAS-INTEGRATION.md)):
  the panel's whole point is what the shop adds to an order over days. Web orders placed before
  `OrderTrackingSettings.ImportFrom` (the connect day minus 30 days by default) stay in ikas.
- **An order is never deleted** — it is cancelled, and its timeline (`TrackedOrderEvent`) says who did it.
  A catalogue product gone from ikas is retired, never deleted: old orders still point at it.
- **The search is a substring match, on purpose** — the one exception besides ikas's own to
  `.claude/rules/backend.md` → *Search boxes*. The shop finds an order by letters anywhere on a piece ("NKC"
  in "N, K, C 6 numara", "unut" in "Unutkan"). It scans pre-folded columns, rebuilt by every change — the
  order's customer, phone and number keys (`TrackedOrder.*SearchKey`) and each piece's
  (`TrackedOrderLine.SearchKey`, what is written on it) — one shop's orders, open ones by default, after
  the other filters. `OrderSearchText.Compact` folds the term and the keys alike: letters and digits
  only, no marks, so spacing and punctuation never matter — and the columns are compared exactly (binary
  collation), since Turkish case rules have nothing left to match and only slow the scan.
- **Where the box looks is a choice** (`OrderSearchScope`, the list's "Nerede aransın"): everywhere, or
  only what is written, the customer, the phone or the numbers — "nkc" in what is written only does not
  bring Cüneyt Dinkçi. **"Everywhere" leaves the phone out**: its digits would answer every number typed.
- **Never searched: a product's name or a place.** "Altın Kaplama" is on nearly every piece, and "Ordu" or
  "Adana" sit inside names; the kind, group, product, province and district filters find those. Province
  and district match the place list exactly (`turkey-places.json`), which both channels store by.
- **The piece filters describe one piece** (`TrackedOrderFilterExtensions.Filter`): kind, group,
  stock-or-drawing, product and stage must all hold on the same line, and the letters are looked for on
  that line — with "Bileklik" picked, "NKC" written on the order's Kolye does not bring it. A row leads
  with the piece it was found by (`MatchingLinesAsync`), so the screen shows why it came.
- **Phones are stored in E.164** (`+905321234567`), from either channel (`AddressParser.NormalizePhone`);
  the phone key also holds the national form, so "0532 123" finds it.
- **Access**: every tenant role reads and enters orders, sets stages, logs calls and shipments; only
  `TenantAdmin` edits the catalogue, kinds, groups, mappings, stages and the import window. The ikas
  connection (`/api/integrations/ikas/connection`) is one group for both modules
  (`Marketplace | OrderTracking`) — see [SUBSCRIPTION-BILLING-SYSTEM.md § Module gating](../SUBSCRIPTION-BILLING-SYSTEM.md#module-gating).
  A suspended shop still reads (`/api/order-tracking` is a read-only path), and its sync goes on; only a
  shop that may not read at all is skipped.

## Traps

- **A typed line's choice must be one of the product's own ikas values** for a field the product has a
  variant for; a field it has none for takes free text. The check reads the catalogue, so it lives in the
  handlers (`TrackedOrderLineDrafts`), not the validator — same field-keyed 400. A blank choice is no
  choice, never a value to check.
- **A variant type's name is matched exactly**, case included: a live store holds "STİL" and "Stil" as two
  types. The column has a binary collation (`VariantFieldMappingConfiguration`) — the database's Turkish
  case-insensitive one would call them one name and refuse the whole sync turn.
- **ikas keeps a phone as the customer typed it** ("+905…", "05…", "5…") — the translator normalizes it; a
  number that does not normalize is kept as typed.
- **The ring needs a tap first**: browsers block audio until the page is touched, so the list has its own
  "sound on" switch (per device, `localStorage`). A locked phone hears nothing — that is push, not built.

## Not built yet

DHL's Excel matched to WhatsApp orders (phase 2; needs a real export from the shop), then DHL's API.
Stock by letter, invoicing, repair records, a customer's own order form, push notifications.

**Waiting on Ünal Bey's answer** (asked in the 13 October meeting, not settled):

- **"6" = "altı"**: a number written as a digit or as a word finding both ("6 numara kalp" / "altı numara
  kalp"). Open: which numbers (1–10?), and only in what is written. It must match whole words — "altı"
  sits inside "altın".
- **Initials, "Ö R" finding "Ömer"**: unclear from the transcript whether it was asked for; advised against,
  since every two-letter search would bring unrelated names.
