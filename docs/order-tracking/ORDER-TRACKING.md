# Sipariş Takip — Order Tracking

**Last Updated**: November 21, 2026 (stages are added on the spot from the two pickers and deleted at any time, their pieces keep the name; earlier: DHL'in Excel'i: the Kargolar page, how a parcel of DHL's export reaches its order, its locks against ikas and the dialog, Kalan tahsilat, the switch and the cutoff; earlier: the "Çakışma" flag is every order the panel closed — cancelled or returned — that ikas has not, red only for a cancel whose parcel has left; ikas's cancel leaves a returned order returned; earlier: a cancel says why — required at the box, the domain and the table; reopening a cancelled order; why a web order is not deleted)

A tenant's whole order book on one panel, for a jeweler selling online: every order, whatever it came
through, with its production stage per piece, its parcel and the calls made to its customer. The plan
module is `TenantModules.OrderTracking`; a tenant may have it without the counter (`Core`).

Code: `*/OrderTracking/` in each backend layer (`Api/Endpoints/OrderTracking.cs`), the shared ikas
connection in `Api/Endpoints/IkasConnection.cs`, the sync in
`Infrastructure/Services/Background/OrderTrackingSyncJob.cs`, `features/order-tracking/` in Angular.

---

## How the parts fit

- **Two channels, one list.** A WhatsApp order is typed in the panel and lives only there. A web order is
  read from the tenant's ikas store by the sync and stored. Both take the tenant's next `Number`
  (`TrackedOrderNumbering`, a counter row per tenant) — the number the tenant says on the phone.
- **The sync** (`OrderTrackingSyncJob`, Hangfire): a dispatcher every two minutes queues one turn per
  tenant with the module and an ikas connection, each under a per-tenant app lock, on its own `order-tracking`
  queue and server (two workers) so AI renders never hold a web order up; a tenant whose last turn is still
  waiting for a worker gets no second one. A turn (`OrderTrackingSync`) reads the catalogue when it is
  12 h old, when the owner asked for it, or when an order names a product it has not met, then every order
  ikas changed since the last turn's start minus five minutes. A catalogue read that fails ends the turn before
  any order is taken in — an order for a product not yet read would keep no link to it (no kind, no group).
  The checkpoint moves only when the whole
  turn is saved, and only if no re-read was asked for meanwhile (`OrderTrackingSettings.RereadRequests`).
- **A web order's status is its parcel's** (`IkasOrderTranslator.StatusOf`). Refunded, a refund asked for or
  accepted, or undeliverable is Returned; cancelled (or a cancel asked for) is Cancelled. A **partial** refund or
  cancel decides nothing: the order goes on with the pieces left — the closed line is left out — and reads where
  its parcel is, so "resend" never copies the pieces the customer kept.
- **What the owner asks for is kept in the settings, not handed to a job**: "sync now" sets `CatalogAsked`,
  a changed variant mapping or import date calls `RereadOrders` (every order since `ImportFrom` again), and
  then a turn is queued. A turn that finds the tenant busy leaves; the next one, at most two minutes on, does
  what was asked.
- **A connection ikas refuses stops the sync for the tenant** (`OrderTrackingSettings.ConnectionRefusedAt`): the app
  removed from the store, a secret no longer valid. No turn asks ikas again — asked every two minutes it would only
  feed the error rate at which ikas locks an app out — and the order list and the connection tab say the web orders
  have stopped. Connecting the store again (`ConnectIkasCommand`) lifts it, as it lifts automatic invoicing's halt.
  ikas not answering is not a refusal: the next turn simply tries again.
- **A re-read after a mapping change writes no history step** when ikas has not changed the order: each
  order keeps the version ikas last changed it at (`ChannelChangedAt`, ikas's `updatedAt`), and the same
  version read again only refiles its pieces.
- **ikas's variant types decide a line's columns**, not their position on a product: `VariantFieldMapping`
  files each type name ("Zincir Uzunluğu", "HARF TÜRÜ") under a panel field once per tenant. A type
  met for the first time fills no column until the owner files it — the system never guesses a column
  from a name. An unfiled or ignored type is kept on the line too, as choices under `Ignored` — nothing ikas sent
  is dropped.
- **A piece's choices are rows, one per chosen value** (`TrackedOrderLineChoice`, table `TrackedOrderLineChoices`): the
  panel `Field` it counts under (figure, chain type, size, plating, stone style, design, or `Ignored`), the ikas type it
  was picked under (`Option`; null for a plating from the tenant's list), the `Value` and its `Position` on the piece.
  A necklace sold with a "1. CHARM" and a "2. CHARM" holds two Figure rows, the form draws a list for each, and each is
  checked against its own type's values; two types of one product filed under one column are two rows, never joined
  text. A value is stored with its whitespace runs collapsed to one space (`OrderText.Choice`) and its case as written.
  The catalogue's variant values and the filters use the same spelling, and the catalogue is served through it too
  (`CatalogVariant.Spelt`), so a product stored earlier reads right before the next read from ikas. The `Value` column
  keeps the database's case-insensitive collation, and the filters' value list is deduplicated that way. Saving a piece
  writes only the difference between its held choices and the wanted ones, by `(Field, Option, Value)`
  (`TrackedOrderLine.Apply`), so the sync's re-read of an unchanged web order writes nothing.
- **A mapping change moves the stored choices**: `SetVariantMappingCommand`, filing a type under another column (or
  under `Ignored`), also sets `Field` on every stored choice made under that type, in the mapping's transaction — marked
  web orders and typed orders follow, so a type first met as ignored and later filed under Boy / ölçü is found by the
  size filter on every order.
- **The tenant number on pieces and choices is enforced by composite keys**, as on every key between two tenant tables
  ([TENANT-ISOLATION.md](../platform/TENANT-ISOLATION.md)): the foreign keys are the pairs `(TenantId, TrackedOrderId)`
  and `(TenantId, TrackedOrderLineId)`, so a row under another tenant's number is refused by the database, and setting
  the order's `TenantId` fills its pieces' and choices' even from a save whose scope stamps nothing
  (`LineChoiceTenancyTests`).
- **A new order rings every open tab of the tenant, on any page**: `IOrderArrivalBus`, an in-process bus keyed by the
  tenant, rides the bell's own stream (`GET /api/Notifications/stream`) as `order-arrived` events — the endpoint
  subscribes a tenant user to both buses and merges them (`ServerSentEventStream.Merge`), so a tab holds one long-lived
  request, not two. The `OrderArrivals` service (`core/services`) listens to `NotificationManager.orderArrivals$`, so
  it opens, closes and reconnects with the bell. An order announced while a tab's stream was down (a locked phone,
  a dropped network) reached nobody, so the list asks again when the stream comes back (`OrderArrivals.resynced$`).
  Only a *re*connect says it: the tab's first stream opens beside the page's own first reads, and its snapshot signal
  used to have the list and its three counters ask a second time a second after every load (4 requests became 8).
  A resend announces itself like a typed order. No notification row is written — a few hundred orders a week would
  drown the bell. See [SSE-SCALING.md](../platform/SSE-SCALING.md).
- **A changed order refreshes the open lists, with no ring**: `IOrderChangeBus`, the arrival bus's twin, rides the same
  stream as `order-changed` (`OrdersChanged`: the order ids of one save, and whether it may have changed the possible
  duplicates). The save publishes it, not the commands (`OrderChangeInterceptor`): any saved change to an existing
  order, its pieces, calls or history steps — by the ikas sync or in the panel — once it has landed. A save that
  changes nothing publishes nothing, and EF marks only what differs, so the sync's re-read of unchanged orders is
  silent. A new order is left to its arrival. Every stream of the tenant hears each change, the author's own included;
  a tab that falls 100 changes behind is let go instead, and its reconnect reads everything anew (`OrderChangeBus`).
  - **`DuplicatesMayChange` is the rule's own question**: an order joined or left it (`TrackedOrder.InDuplicateRule`,
    asked of the order as it was and as it is — a cancel, a return, a reopen, a dismissal), one in it on either side
    changed its customer key or day, an order was deleted, or a piece was added, taken off or renamed. A stage, a call,
    a note, a piece's choice or a parcel that leaves and arrives is not. A moved duplicate window
    (`OrderTrackingSettings.DuplicateWindowDays`) publishes a change naming no order and saying true. The mapping move
    (`SetVariantMappingCommand`) goes past the change tracker and says its own change, saying false.
  - **Who reads it**: the list reads again on every change (each row's "Mükerrer olabilir" depends on the window too);
    the duplicate count (`OrderDuplicateAlerts`) only on one saying true, besides start, an arrival and a resync — so
    the tab that saved asks nothing of its own, its change comes back on the stream. An open order drawer does not
    reload.
- **The sync spends the tenant's ikas call budget** with the Pazar Yeri screens — one app, one budget
  (`IkasShopReader` goes through `IkasAdminApi`, see [IKAS-INTEGRATION.md](../marketplace/IKAS-INTEGRATION.md)).
- **Addresses are checked against Turkey's 81 provinces and 973 districts**, embedded in the Application
  assembly (`OrderTracking/Places/turkey-places.json`, read once from ikas). A district must be its
  province's; the WhatsApp paste is split by `AddressParser` on this server, with no model call — a
  customer's address never leaves it.

## Rules

- **Nothing is written to ikas.** The panel only reads the store: products, the merchant id, orders.
- **A web order is ikas's until the tenant marks it "Güncellendi"; the mark is the only lock**
  (`TrackedOrder.MarkedUpdatedAt`, on the order, both channels). Unmarked, the sync rewrites everything the web shop
  says — customer, address, pieces, amounts, payment method, cancellation, parcel, status (`ApplyChannel`). Marked, the
  panel owns it and ikas still writes only (`TakeOverMark`): its order number and the customer's order count (facts
  the tenant never edits); a parcel field the panel holds empty — the link only while the panel holds no tracking
  number or the same one, so ikas's link never lands on another parcel; ikas's own cancel; and ikas's own status, which
  only moves the order forward (shipped → delivered → returned), never back; its cancel does not cancel an order the
  panel holds returned (ikas closes an unpaid order it never shipped by cancelling it, and the return stands). A WhatsApp order belongs to the panel
  whole, and the mark changes nothing on it. What the tenant decides — ship-after date, urgency, notes, payment note,
  whether the money came ("Bekleniyor / Alındı"), each piece's stage and "Görsele göre punta" — is the panel's on
  both channels, and the sync never touches it.
- **A cancelled order is never reopened by ikas**, marked or not, so the panel's cancel of a web order stands. The web
  shop's own status goes into `TrackedOrder.ChannelStatus` on every turn, marked or not, apart from the panel's
  `Status`; the cancel dialog says "ikas'ta da iptal edilmeli" for a web order, and the order is a "Çakışma" (below)
  until ikas reads Cancelled. Every web order holds it: the migration that added the column filled it from the status
  then stored (only the sync had set it), so null is a WhatsApp order's. The tenant cancels there by hand, as nothing is
  written to ikas.
- **A cancelled order always says why**, and the reason is **a row of the tenant's own list, held by id**
  (`OrderCancelReason`, `TrackedOrder.CancelReasonId`) — never typed, so the order list filters by it and the report
  counts it, and a rename follows every order. What the tenant wants to add goes in the optional `CancelNote`. Where ikas
  cancels (`TakeChannel`, `TakeOverMark`), or the order is older than the question, nobody picked a reason: the order holds
  `CancelSystemReason` instead, never both. One rule at every layer: the cancel dialog requires a picked reason,
  `CancelReasons.ResolveAsync` refuses one off the list or turned off, and `CK_TrackedOrders_CancelReason` holds the table
  to it — a cancelled status needs exactly one of the two, any other holds neither nor a note. The columns are nullable on
  purpose: `NOT NULL` would put a blank on every open order. A cancel made in the panel keeps the tenant's reason whatever
  ikas says after, and a reopen takes reason and note off (the `Cancelled` step keeps the words as they were that day).
  The system's reasons cannot be picked; the list's filter offers them (`SystemCancelReasons`). The Excel carries reason
  and note, and the report counts the window's cancelled sales by reason (`CancelReasons`, always the cancelled figure's
  own sum).
- **A cancel is taken back** (`TrackedOrder.Reopen`, any tenant role, as the cancel): the order stands where it would
  have stood never cancelled — a typed one where its parcel says, its customer's purchases counted again and its door
  offered back; a web one where ikas says (`ChannelStatus`; a marked one the further of that and its parcel, as
  `TakeOverMark`). **Refused when ikas cancelled it too** (`ChannelCancelled`): the sync's next turn would cancel it
  again.
- **"Çakışma"** (`TrackedOrder.InChannelConflict`): a web order the panel has **closed** — cancelled or returned — that
  ikas has closed neither way: still open there, or its parcel has left (Shipped, Delivered). The panel never writes to
  ikas, so the tenant owes the close there. ikas cancels only an unfulfilled order still awaiting payment; any other it
  refunds, which the sync reads as Returned (`IkasOrderTranslator.StatusOf`). Computed, never stored: the list flags,
  filters and counts it (`HasChannelConflict`, `ConflictsOnly`), so the line over the list is the tenant's list of closes
  still to be made in ikas; the drawer offers the reopen beside a cancel's, a return has none. **Urgency**
  (`conflictIsUrgent`): red only for a cancel whose parcel has left in ikas — a parcel to stop; amber for a cancel ikas
  still has open and for every return (its parcel is back). Two answers are no conflict because nothing is left to do:
  ikas has it returned (a refund; for a cancel the flag could never go otherwise), and ikas cancelled it (a returned
  order stays returned: `TakeOverMark`). An order still on its way (Open, Shipped, Delivered) is never a conflict: a
  "Güncellendi" order whose parcel the tenant typed is the panel's. A parcel of DHL's export is the other conflict
  (`InDhlConflict`, below), never this one. **Trap, unverified:** ikas says an amount-based refund
  leaves the order's status as it was and the sync reads no payment status, so such a refund may not clear a conflict.
- **What marks a web order by itself**, in the domain and in the same step as the change, so no path can skip it: a
  form save that changes what ikas owns (customer, address, pieces, amount, payment method, the gift note, the order
  day), a payment method change in the drawer, a parcel change in "Kargo bilgisi". **Never**: terms, the payment
  state, calls, stage moves, "Görsele göre punta" — a save of only those marks nothing. The first such change to an unmarked order is said
  before it is saved. A save that changes none of what ikas owns reads the form's switch, so turning it off hands the
  order back to ikas; a save that does change it cannot unmark it, or the next sync would take the change back unseen.
  The server draws that line (`TrackedOrder.Edit`); the form's copy of it (`web-edit.ts`) only words the warning and
  the switch. Taking a web order's mark off is asked first — in the drawer on the tap, in the form on the save — with
  the fact "İşaret kalkınca ikas bu siparişin bilgilerini yeniden yazar."; declined, the switch is on again.
- **A web order's amount is one typed figure** (`UpdateTrackedOrderCommand.Total`), stored as given: the web shop's
  discount is already in it, so the pieces' prices — each has its box, as on a WhatsApp order — are never summed into it. A WhatsApp order's total stays its
  pieces and shipping. The customer's own note stays read-only. A web order has no customer record, so editing it
  links and renames none; its "N. sipariş" stays ikas's, but a customer or a day set right counts the typed orders of
  the old and the new customer again (*A customer's purchases*). The "Kargo bilgisi" dialog opens on DHL when
  the order holds no carrier — a web order too, while its parcel is still to hand over (`handsOverToday`) — and keeps the
  carrier ikas gave it. It does not prefill a web order delivered or returned with no parcel behind it: a prefill would
  mark the order on a plain save. Where it does prefill, the dialog says the save marks the order before it is saved.
- **An order's days stay in order when the tenant types them** (the validators, against the tenant's day of `OrderedAt`):
  a parcel's delivery and return days fall between the ship day — none written: the order day — and today, an edit
  never moves the order day past the parcel's first day, and "Özel kargo tarihi" is never before the order day. **The
  ship day has no lower bound**: an order is often typed after its parcel went, so it may be before the order's own day
  (neither the dialog's picker nor the validator holds it to the order). Like every parcel day it is never after today:
  no future ship day is entered. ikas's days are taken as they come: the sync refuses nothing.
- **"Kargo bilgisi" opens on today and DHL, offers the tenant's carriers, and can be taken out whole.** An order
  holding no parcel at all (no carrier, tracking number or day — `holdsParcel`), still open or shipped, opens with the
  tenant's today as its ship day (`handsOverToday`; one delivered or returned with no day, ikas's word, opens as it is),
  and the dialog says the boxes are a suggestion: nothing is saved until Kaydet. A parcel the order holds, a carrier
  alone too, opens as saved, so a day cleared and saved stays cleared (#1206: the suggestion drawn as if saved made a
  removed parcel look still there, with no button to remove it). "Kargo firması" is an editable dropdown of `CARRIERS`
  (DHL eCommerce, Yurtiçi Kargo, PTT Kargo, Sürat Kargo), on `DEFAULT_CARRIER` (DHL) unless the order holds one: one
  not listed — ikas's own — is typed as it is. "Kargo
  bilgisini kaldır" (asked first) saves the parcel empty through the same `RecordTrackedOrderShipmentCommand`: every
  field goes, and the status goes back to "Hazırlanıyor" unless ikas says more. It is not offered on a web order whose
  ikas status is Shipped or Delivered — the next sync would fill every emptied field again, so the way back is in ikas.
- **A carrier or a tracking number needs a day.** Saved with none of the parcel's days (shipped, delivered, returned),
  the save is refused on the ship day (`Validation.OrderTracking.Shipment.ShipDayRequired`, the validator's rule, which
  the dialog mirrors as `needsShipDay`): a parcel handed to a carrier left on some day, and a carrier alone left an
  order "Hazırlanıyor" holding DHL and no parcel. A delivery or a return day on its own is enough, since nobody may have
  written down when it left. A web order ikas says has left (Shipped, Delivered or Returned) with no ship day on record
  needs none — the day is ikas's to give, and the tenant putting its carrier right has none to type; with a day on
  record, clearing it is refused. A parcel with nothing in it is the removal and asks for none. The rule is the
  validator's and the form's, not the table's: ikas's own rows and those saved before it carry a carrier with no day.
- **ikas's ship day is its package's creation, which is often the delivery.** `ShippedAt` on a web order is
  `orderPackages[].createdAt` (`IkasShopDocuments`). On KuyumSmartTest 501 of 520 delivered web orders (2026-10-29)
  have it within milliseconds of `deliveredAt`, so a web order's "kargoya kadar" in the reports counts the carrier's
  days too. Left as ikas has it: nothing is written to ikas, and the panel reads no other parcel date.
- **Orders are stored**, unlike the Pazar Yeri screens' ([IKAS-INTEGRATION.md](../marketplace/IKAS-INTEGRATION.md)):
  the panel's whole point is what the tenant adds to an order over days. Web orders placed before
  `OrderTrackingSettings.ImportFrom` (the connect day minus 30 days by default) stay in ikas.
- **A web order is never deleted**: it stays in ikas, and the sync takes a row that is gone again as soon as ikas
  changes the order — which cancelling it there does. It is cancelled here, and reopened if that was a mistake. Only a
  cancelled typed order is deleted (*Deleting*). The timeline (`TrackedOrderEvent`) says who did each step.
- **A timeline step names what changed, never the values** (`TrackedOrder.Parts()`: Customer, Address, Amount …;
  the screen words them under `orderTracking.event.part.*`). A web-shop change, a tenant's edit and a typed
  order's parcel each write a step only when a part differs, so reading the same order twice, or saving an
  untouched form, leaves none. Money is compared to the kuruş: the database holds `1859.00`, ikas says `1859`.
  A customer's old phone or address is not copied into the history.
  A catalogue product gone from ikas is retired, never deleted: old orders still point at it.
- **The search is a substring match, on purpose** — with the catalogue's (below), the WhatsApp customers' (the
  same folded keys on `WhatsAppCustomer`) and ikas's own, the exceptions to `.claude/rules/backend.md` → *Search boxes*. The tenant finds an order by letters anywhere on a piece ("NKC"
  in "N, K, C 6 numara", "unut" in "Unutkan"). It scans pre-folded columns, rebuilt by every change — the
  order's customer, phone and number keys (`TrackedOrder.*SearchKey`) and each piece's
  (`TrackedOrderLine.SearchKey`, what is written on it) — one tenant's orders, every one by default, after
  the other filters. `OrderSearchText.Compact` folds the term and the keys alike: letters and digits
  only, no marks, so spacing and punctuation never matter — and the columns are compared exactly (binary
  collation), since Turkish case rules have nothing left to match and only slow the scan.
- **A list page searches the tenant's orders once, from two indexes.** It takes the page's ids first, with the filter,
  the order and the paging, then reads those orders, their pieces and the pieces' choices by id in one statement
  (`GetTrackedOrdersQueryHandler`). The ids' statement reads the order's keys from `IX_TrackedOrders_TenantId_OrderedAt
  (TenantId, OrderedAt) INCLUDE (CustomerSearchKey, NumberSearchKey, PhoneSearchKey)` and each piece's from the pieces'
  index below, never a row; a page short of full is not counted (`PaginatedList.CreateAsync`). Read as one query split
  in three, the page ran the search again for its pieces and their choices, and the count a fourth time: on a copy of
  KuyumSmartTest's 1,554 orders, a page searched by a customer's name read 35,990 pages, and reads 3,252. The Excel
  keeps the split query and its three searches: past 2,100 ids EF sends them as one JSON parameter, which SQL Server
  reads with a lookup per id, and a 6,216-order sheet's orders, pieces and choices took 120,587 pages by id against
  1,357 with the filter.
- **The catalogue is searched the same way** (`GetOrderCatalogQuery`: the product picker, the list's product
  filter, the settings' catalogue tab) — word by word, each word anywhere in the folded name, so "aile 3"
  finds "Aile Kolyesi ( 3 harfli )". A tenant's catalogue is its web shop's products, tens to a few hundred:
  scanning them costs nothing an index would save.
- **Where the box looks is a choice** (`OrderSearchScope`, the list's "Nerede aransın"): everywhere, or
  only what is written, its letters in any order ("Harflerle"), the customer, the phone or the numbers — "nkc"
  in what is written only does not bring Cüneyt Dinkçi. **"Everywhere" leaves the phone out**: its digits would
  answer every number typed.
- **"Harflerle" finds a letter necklace by its letters in any order** (`OrderSearchScope.Letters`): staff remember
  the letters, not the order they were typed in, so "mire" finds `İ+R+E+M+SONSUZ+BOŞ KALP`.
  - Each piece keeps its letter charms, folded and sorted, in `TrackedOrderLine.LetterKey`
    (`OrderSearchText.LetterKeyOf`), written with the writing; "" when it holds none. The writing is composed (NFC)
    and cut at every character but a letter, a digit, a combining mark and an apostrophe; a part whose fold is
    exactly one letter is a charm. So `"S"`, `(H)` and `'S'` are charms and `M(8)Y` and `O&İ` hold two, while words,
    numbers, `M3` and a letter with a Turkish suffix (`B'Sİ`, `E'nin`) are none. A mark parts nothing, so decomposed
    writing reads as composed. A letter written twice is kept twice. Nothing beyond the Basic Multilingual Plane
    counts; it parts the letters around it.
  - **The rule reads letters, not intent.** A lone letter in a note counts too: `Z Z (HER İKİSİDE Z HARFİ)` is `zzz`,
    found by "zz" but not as its exact set.
  - The term's letters are folded and sorted the same way (`OrderSearchText.LettersOf`), digits and the rest left
    out. Two at least: the validators refuse fewer, and the list sends nothing until the second is typed and keeps
    the rows it had.
  - A piece matches when its key holds each of the term's letters as often as the term does, others allowed: the
    term's sorted letters joined by `%` (`LIKE '%e%i%m%r%'`) say exactly that. An order with a piece of exactly those
    letters comes first, then the rest, each group in the list's order (`InListOrder`, the Excel's too); with a piece
    filter set, the piece it chose.
  - `IX_TrackedOrderLines_TenantId_LetterKey (TenantId, LetterKey) INCLUDE (TrackedOrderId)` answers both: the
    pattern is read from the tenant's keys there, never from each piece's row, and the exact set is a seek.
  - **A stored key is the rule of the day it was written.** Changing `LetterKeyOf` re-keys a piece only when it is
    next saved; the pieces already taken need a backfill of their own, generated from the new rule as the first
    one was (`PieceLetterKeys.LetterMap`).
- **Never searched: a product's name or a place.** "Altın Kaplama" is on nearly every piece, and "Ordu" or
  "Adana" sit inside names; the kind, group, product, province and district filters find those. Province
  and district match the place list exactly (`turkey-places.json`), which both channels store by.
- **The piece filters describe one piece** (`TrackedOrderFilterExtensions.Filter`): kind, group,
  stock-or-drawing, product, chain type, size, figure, plating and stage must all hold on the same line, and the letters
  are looked for on that line — with "Bileklik" picked, "NKC" written on the order's Kolye does not bring it. Chain
  type, size, figure and plating match the value whatever its spacing and case (values are stored normalised, the
  column's collation ignores case) and offer the web shop's own values (`GetOrderLineChoicesQuery`, every product's or
  the picked product's), so a value left only on old orders is found by the search box, not by these filters; a figure
  matches as a first charm or a second, a plating on the chain or on the charm. A plating is offered as the entry form
  picks it: a product's own web-shop values, else the tenant's "Hazır seçenekler" list — so one dropped from that list
  stays on its old pieces and is no longer offered. Each is one test on the choice rows, `l.Choices.Any(c => c.Field == F && c.Value == v)`,
  answered by `IX_TrackedOrderLineChoices_Field_Value_TenantId (Field, Value, TenantId) INCLUDE (TrackedOrderLineId)`.
  Over 1M orders in 100 tenants, one tenant's "60 cm" filter reads 3,082 pages with the tenant filter as EF writes it
  (`@p = 1 OR TenantId = @t`, which hides the tenant from the seek) and 2,835 (count) or 1,027 (page) once it is
  `TenantId = @t` (issue #261). A row leads with the piece it was found by (`MatchingLinesAsync`), so the screen shows
  why it came.
- **A tenant's pieces are indexed by the pair their order's key is made of**, `(TenantId, TrackedOrderId) INCLUDE
  (ProductName, SearchKey)` — the name the duplicate rule matches by (`OrderDuplicates`) and the key the search reads
  for every order its name and numbers do not answer; an index on the order alone is never read.
- **Phones are stored one way, E.164** (`TrackedOrderFormRules.PhoneOf`): a Turkish number as `+905321234567`
  (`AddressParser.NormalizePhone`), a foreign one only when typed with `+` or `00` and its country code; a number
  read as neither is refused, on the entry form and the customer form alike. **No WhatsApp customer stands without a
  number**: every form refuses one, a resend of a web order without one is refused (`PhoneMissing`), and the table
  holds the line (`CK_WhatsAppCustomers_Phone`). The phone key also holds the national form, so "0532 123" finds it.
- **An edit checks only the customer fields it changes** (`TrackedOrderFormRules`): a name, phone, province, district
  or address left as the order holds it passes as it stands and is saved unrespelt. A web order's is ikas's — an
  address abroad, a district the list spells otherwise, no phone — and the edit form would otherwise refuse a save of
  the urgency alone, or respell ikas's data and mark the order.
- **"Sevk gecikme" counts from the day an order is due to leave** (`TrackedOrderReadModel.DelayDays`): the
  day it was placed, or its ship-after date when that is later — whole days on the tenant's calendar, to the
  day it shipped (or was cancelled or delivered), else to today. An order the customer asked to wait reads
  nothing until its day, so it never turns red for a delay nobody caused. The list reds it past three days
  (`LATE_AFTER_DAYS`), and the Excel prints the same figure.
- **The tenant's decisions are edited in the drawer, where they are read — never in a dialog over it.** The
  ship-after day, urgency and the order's "Güncellendi" switch save as they are changed (`OrderTermsPanel`; the
  switch goes by its own call and sends none of the terms); the notes
  under "Notlar" open as boxes by the pencil (`OrderNotesPanel`), each named for its use — "Ödeme notu" for the
  money, "Sipariş notu" for what to do before it ships, and a WhatsApp order's "Hediye notu" — with the example as a
  hint inside the box, not in the label. A web order's gift note is what the customer wrote in the web shop: the
  notes box shows it and the server ignores it there (`TrackedOrder.EditTerms`) — the sync may have changed it since
  the drawer read it, which must not refuse the terms beside it; only the form changes it, which marks the order. Both panels send the
  values together (`termsBody`) and lock while the read after a save is out, so a second change never sends the old
  ones. The list shows the gift note and each line of the order note under the parcel state, and stripes the edge of
  a piece whose letters follow the picture ("Görsele göre punta", `TrackedOrderLine.FontByImage`) — Ünal Bey reads
  both without opening the order. The list's "Yeni sipariş" opens a tab of its own, so the list stays filtered. An
  order's payment — method and "Bekleniyor / Alındı" — is changed the same way (`OrderPaymentPanel`,
  `PUT orders/{id}/payment`); on an unmarked web order the first change of the method asks, then marks it. Help
  beside a figure is `<app-explain>`, never a tooltip: the counter is worked from a phone.
- **The open order is in the address only where a link put it.** `?order=` comes from a link, and from "Güncelle" onto
  the history entry it leaves (`OrderList.leaveForEdit`), so Back from the edit page opens the drawer again. A click that
  opens the drawer rewrites nothing: `ModalHistory` takes the drawer's own entry back off only while no navigation is in
  flight and the URL is the one it was pushed at, so an address written on open or close leaves a dead step for Back.
- **The kind is how an order came to be, never picked by hand.** Typed = Yeni satış; "İadeden yeniden sevk et" on a
  returned order = a new order, kind `ResendAfterReturn` (`TrackedOrder.ResendOf`, `POST orders/{id}/resend`):
  the same customer and pieces copied as they are, no stage, Havale/EFT + Bekleniyor, `SourceOrderId` the
  returned one, which stays returned — two parcels for the DHL matching. Once per returned order, a cancelled
  resend aside: the handler checks, and a filtered unique index (`[Kind] = 2 AND [SourceOrderId] IS NOT NULL AND
  [Status] <> 4`) refuses the second row of a race. "Tamir / bakım gönder" on a delivered order opens the entry form filled from it (`?repairOf=`), free,
  the note saying what is to be done (required); saved, it is kind `Repair` with its source — its pieces go
  through the typed-line check like any typed order's. A resent piece keeps the options no column takes (its `Ignored` choices) through
  an edit, and a web piece the catalogue never knew (`CatalogProductId` null) stays on the resend as the product it
  is: the edit form shows it and sends it back with a null product, which only an existing such line may do — a new
  order or a repair must pick a product for it. With no list to pick from, such a piece takes no choice it does not
  hold already (`TrackedOrderLineDrafts`). A resend is a purchase of the customer's — their next, the returned order
  staying theirs — and a repair is none (*A customer's purchases*). The kind is set
  once, where the order is made (`TrackedOrder.Enter` with `repairOf`, `ResendOf`, `Import`); `OrderTerms` carries
  none. The entity owns both rules (`CanResend`, `CanRepair`), and the drawer offers the two actions by the
  server's `CanResend` / `CanRepair`, never by its own reading of the status. The drawer links each order to its
  source and its copies; the list tags every non-sale kind and "Sipariş türü" filters all three.
- **The list is a row per piece; the order's own cells span its pieces.** The server still pages orders, so a page
  never cuts one in two: the desk table draws the rows from `pieceRows` and spans the order's cells with PrimeNG's
  `rowGroupMode="rowspan"`. Its sort puts the group field in front of the column clicked (and sorts by the group
  alone when its input settles), which the server would refuse: `sortOfOrders` passes on only the column. It pages
  with a standalone `p-paginator` (`DESIGN-SYSTEM.md`). A piece the filters or the letters chose is marked (`TrackedOrderLineDto.IsMatch`). The parcel
  state ("Sipariş durumu", the order's) and the production stage (the piece's, with the day it entered it,
  `TrackedOrderLine.StageSetAt`) are separate columns, and both always show on a phone.
- **Ticked pieces move to a stage together** (`SetTrackedOrderLinesStageCommand`, `PUT lines/stage`, at most 200):
  the line ids the screen ticked, one history step per order; a cancelled order's pieces are passed over and counted,
  never a reason to refuse the rest. An order whose parcel has left — shipped, delivered, returned — still takes a
  stage: the tenant sets right a piece that left on the stage it was last given. The drawer's one piece
  (`TrackedOrder.SetLineStage`) is held to the same rule, refused with `Cancelled` on a cancelled order. The bar's
  picker and the drawer's are one component (`StagePicker`): a typed name no stage has makes its first row add it
  (the stage bullets below); the bar still needs its "Aşamayı ver" tap after an add, the drawer applies at once. A phone
  ticks through "Seç"; the ticks survive the next page, the desk's paging and a refresh — a tick off screen stays (`keepTicks`,
  the table's `selectionPageOnly`) — and go when the filters change.
- **The desk table's columns are the tenant's choice** (the shared `ColumnPicker`, kept per browser). Nothing the tenant
  must see lives in a hideable cell: the parcel's cell, which always shows, carries the payment awaited, the days
  waited, the ship-after day and the notes.
- **"Son işlem" is the latest timeline step** (`TrackedOrder.LastActivityAt`, written by `Record`), never
  `LastModified`: that moves when a new order recounts the customer's older ones, and not when a piece changes stage.
  What the step was and who took it are read for the page's orders one by one (`TrackedOrderReadModel`): each order's
  newest step, of two at one instant the one saved last, a `TOP(1)` per order on
  `IX_TrackedOrderEvents_TenantId_TrackedOrderId_At_Id (TenantId, TrackedOrderId, At, Id) INCLUDE (Kind, CreatedBy)`.
  The step takes its order's id from the order: from the step's own column, EF numbers the tenant's whole timeline
  (`ROW_NUMBER`) and joins it, which read 975 pages for a page of 25 on KuyumSmartTest and grows with every step. The
  Excel prints the step's day alone and reads no step.
- **The ship day is on every row and a day the period can read.** The list item carries `ShippedAt`: the parcel's cell
  and the phone's head show "Kargo: 30.10.2026", the drawer shows it with the tracking number, and the Excel has a
  "Kargo tarihi" column. The period's own dropdown offers it — "Kargo tarihine göre" (`OrderDate.Shipped`), beside the
  order day, "Oluşturulma" and "Son işlem" — so "3 gün önce kargoya verdiklerim" is "Aralık", "Kargo tarihine göre" and
  a day: no boxes of their own, and the panel stays as small as it was. An order with no ship day is in no period read
  by it, one open at an end included. The two days of "Aralık" offer "Bugün / Dün / 3 gün önce / 1 hafta önce" (the
  first) and "Bugün / Dün" (the last) in one tap.
- **The special day is on every row and a day the period reads too.** `SpecialShipDate` — the day the customer asked
  the parcel not to go before — is written as "Özel tarih: 03.11.2026" under "Kargo: …", the two one above the other and
  in the same cell on both layouts (the `shipDays` template: the parcel's cell and the phone's head). The period's
  dropdown offers it as "Özel tarihe göre" (`OrderDate.SpecialShipDate`). It is a `DateOnly`, so the range is compared
  as days, both ends taken, with no tenant midnight to convert; a range ahead of today is fair, since the special day
  is mostly ahead. An order with no special day is in no period read by it.
- **The list's other filters**: the period (Tümü / Bugün / Bu hafta / Bu ay / Aralık — a filter like the others,
  in the tenant's days), read on the day the tenant picks beside it (`OrderDate`: the order day, the ship day, the
  special day, "Oluşturulma" or "Son işlem"; the list and its Excel alike), "Sipariş durumu", "Ödeme yöntemi", "Ödeme durumu" and "Ödeme notu", "Arama" (a dropdown, one choice at a time —
  `CallFilter`: `Planned` "Aranacaklar", every order holding a call-back day; `Due` "Günü gelmiş", the ones whose day has
  come, today or gone, on the tenant's day; `Called` "Aranmışlar", at least one call on record — a deleted call leaves
  no mark. Two choices were refused: "never called", since most orders never get a call and it would list nearly all of
  them; and "touched by a call", which overlaps the others, a deleted call counting in it),
  "Güncellenenler" (the order's mark),
  "Mükerrerler" (below), and one customer (`CustomerKey`, from the customer drawer's or the customers page's
  "Siparişlerini listede gör").
- **An order has one call-back day; the calls are only a log.** `TrackedOrder.CallBackOn` is the plan, set and moved in
  place (a call's "Tekrar ara" / "Başka güne al", or the drawer's own day box), closed by a call ("Aradım, iş bitti"),
  left by one ("Aynı kalsın": only a note) or given up ("Kaldır"). A call (`TrackedOrderCall`) carries a note and no
  day, so nothing in the log can be read as a plan; the plan's changes are timeline steps (`CallBackSet`,
  `CallBackCancelled` — a call closes it with no step of its own). The plan may carry a line on why
  (`TrackedOrder.CallBackNote`), written beside the day in the drawer's day box and shown under it: it is the day's, so it
  is replaced with the day (a day sent with no words clears it), goes when the day does, and the table refuses one with
  no day (`CK_TrackedOrders_CallBackNote`). A call's "Başka güne al" and "Aynı kalsın" leave it as it is — what was said
  on a call is the call's own note, in the log — and the `CallBackSet` step carries the day and, after a space, the note.
  The call and its call-back are one command, so they land together. A day is never in the past on the tenant's day: the validators' rule, since the domain has no tenant day.
  A logged call is deleted, never edited (`TrackedOrder.DeleteCall`): by the one who logged it or the tenant's owner
  (`TrackedOrderCallAccess.MayDelete` — the same question behind the drawer's `CanDelete`, so the button is never offered
  to one the server would refuse). The row and the `Called` step that repeated its note both go, so what was written is
  gone from the order; a `CallDeleted` step (who, when, no note) stays, and the call-back day is not touched. The step is
  found by the instant it shares with its call: `RecordCall` stamps both with the same `now`.
- **The server counts how far the day is** (`CallBackInDays`, tenant days: 0 today, negative overdue); the screen never
  works it out from the browser's clock. The line over the list ("N arama günü geldi", the due ones over the whole tenant)
  is counted again on arrivals and changes, when the tab is looked at again, and at the tenant's midnight — a day turning
  over is the one thing that makes an order due with nothing happening to it, and a counter's tab stays open all night.
- **"Aranacaklar" and "Günü gelmiş" are a call queue.** With either on and no column clicked, the list and its Excel run
  by call-back day, soonest first (the overdue on top, `CallFilter.RunsByDay`); every other list stays newest first —
  "Aranmışlar" too, since most of its orders have no day. The line over the list ("N arama günü
  geldi") is the shortcut to "Günü gelmiş" and the same setting, not a second filter. The desk table cannot cancel a header's
  sort (PrimeNG 22 has no `removableSort`) — "Temizle" is the way back, and clears the filter too — and the phone has
  no sort, so this order is its only one.
- **"Mükerrer olabilir" is computed when read, never stored** (`OrderDuplicates`): a flag would go stale with every
  cancel, return, edit and dismissal of either side. The rule is C# (`DuplicatePairs`); its data is the tenant's
  repeat customers' rows (`OrderDuplicates.CandidatesAsync`): the keys held by two or more counting orders, one
  `GROUP BY … HAVING COUNT(*) > 1` over `IX_TrackedOrders_TenantId_CustomerKey`, then those customers' counting orders
  with their pieces' product names, through the same index and `IX_TrackedOrderLines_TenantId_TrackedOrderId`. Most
  customers order once, so the rule reads a small share of a tenant's orders: its repeat customers'. The keys go to
  SQL Server as one parameter each, in batches of at most 2,000, so the second statement's cached plan is shared only
  by tenants with about as many repeat customers, and EF never sends them as one JSON array. Keep the two statements
  and the rule in C#: in one statement (the rule in SQL, or the keys in a subquery) a tenant runs on whichever
  tenant's plan was compiled first. `DuplicatePlanStabilityTests` holds a tenant within twice its own plan's pages
  under plans other tenants compiled. It is read three ways: the page's orders' others, for the page's customers
  only (`OfAsync`); the "Mükerrerler" filter, its count and the Excel, which take the flagged ids first and narrow the
  paged query by them (`FlaggedIdsAsync`); and the customers page's marker and its own "Mükerrerler" switch
  (`GetOrderCustomersQuery.DuplicatesOnly`, `?duplicates=1`). A page — the entry form's name box asks on every
  keystroke — reads the rule for the keys of its customers' orders, the switch for the whole tenant, and both read the
  flagged orders' owners by their ids, to narrow before the page is cut and to mark its rows. No step pairs every order
  with every other: the flagged orders are found by each one's neighbours in time, and others only for a page's orders.
  Two orders count as possible duplicates when both are new sales (a resend or a repair is a deliberate copy), neither
  is cancelled or returned (a re-order after a return is no mistake) or dismissed, they share a `CustomerKey`, a piece
  of each has the same product name, and they were placed within the tenant's window of each other. The comparison is
  the engine's, not the old SQL's: the key ordinally, since it is folded before it is stored; a product's name under
  tr-TR, blind to case, width and kana (`İnci` is `inci`, `INCI` is not `ınci`, a mark keeps its letter apart); trailing
  spaces on neither, as SQL Server's `=` pads, so a name clipped to its column after a space still matches. That
  matches `Turkish_CI_AS` on Turkish case, width and kana; where it differs, on every host and on ICU or NLS alone, is
  in `DuplicatePairs`' remarks. `DuplicateRuleDifferentialTests` holds the rule to the old SQL on every case it seeds.
  Either channel, and shipped ones count — a duplicate can come after the first has left. The window is
  `OrderTrackingSettings.DuplicateWindowDays`, 1 to 60, 10 until the owner sets it (the "Hazır seçenekler" tab); it is
  measured between order moments (`OrderedAt` ± N × 24 h), not tenant calendar days, so two orders N days apart can
  fall out by hours. "Bu mükerrer değil" (`DuplicateDismissedAt`) takes an order out of the rule for itself and for the
  others, and is taken back the same way; each is a history step. A web-only customer has no customer record, so their
  duplicates show on the list and the order drawer, not on the customers page. The icon (`app-duplicate-icon`) names
  each other order on a line of its own — number, order day, status (`DuplicateOrderDto`) — in a tooltip on hover at a
  desk and a popover on a tap on a phone (`NavigationStore.isMobile`). The order drawer shows them in one quiet row
  under its tags (`OrderDuplicatesPanel`, no message box, nothing that animates): a "Mükerrer olabilir" tag, each other
  order's number a link that opens it in the drawer, "Karşılaştır" (outlined, info) and "Bu mükerrer değil" (outlined,
  success); once dismissed, a quiet line with "Mükerrer uyarısını geri getir". "Karşılaştır" opens "Mükerrer siparişleri
  karşılaştır" (`OrderCompareDialog`): the order on screen and every other one side by side, a column each, the labels
  frozen on the left and the table scrolling both ways inside the dialog on a phone. The others are read in full
  (`getTrackedOrder`, in parallel). A cell that differs from the order on screen is in the warning colour with an icon
  named "Farklı" (`differences`, `order-compare.ts`): text folded as the rule folds a customer (marks dropped, ı/I/İ one
  letter, case and spacing ignored), the order day in the tenant's zone, a phone by its digits, the pieces as a sorted
  set of name, quantity, letters, "görsele göre punta" and attributes. "Siparişi aç" opens that order in a new tab
  (`/order-tracking?order=`); dismissing stays on the drawer's row. The "Siparişler" menu badge and the line over the
  list that opens them (`OrderDuplicateAlerts`) count every flagged order, shipped ones too: the list's own question
  ("Mükerrerler") read for its `totalCount`, never a second rule.
- **A WhatsApp customer is a record** (`WhatsAppCustomer`, one per `(TenantId, Key)`; `Key` = the E.164 phone and
  the folded name — Ünal Bey: "telefon numarası, isim … aynıysa aynı kişidir"; the same phone with another name is
  someone else). Every WhatsApp order points at one (`TrackedOrder.CustomerId`); a web order's customer is the web
  shop's and has none. Every change to a record goes through `WhatsAppCustomers` (find-or-make, rename with the
  orders, merge, the save that survives two tabs making the same new customer). A customer's orders — the purchases
  and the returns alike — are the record's WhatsApp orders plus the web orders of the same `CustomerKey`, one
  definition (`CustomerHistory.OrdersOf`, *A customer's purchases* below). An earlier return, either channel, is warned
  of in the order drawer and in the entry form, a new order and an edit alike (an edit counts its own order among the customer's, as their drawer does, but not its own return — `ExceptOrderId`). A new order
  finds its record by key or makes one, and keeps its own typed spelling. The record carries the tenant's note about
  the customer (`WhatsAppCustomer.Note`), shown in their drawer and in the entry form once they are typed; a merge
  joins the two notes, and two that do not fit together refuse the merge (`NotesTooLongToMerge`) — never cut.
- **The customer drawer is the one place a customer is read** — their counts, note, address and orders of both
  channels — opened by the name on the customers page, the order list, the order drawer and the entry form. The
  drawer and the customers page count a customer one way (`CustomerRow.Of`): the record's orders read once, grouped by
  record, and the web orders of its phone and name — the returns and the purchases — sought by key, customer by
  customer. The page takes its ids first and reads its rows by them, so those are sought for its own rows only, unless
  it is sorted by returns or by orders. With a
  subquery per figure, worked out for every customer before the page was cut, it read 12,465 pages on KuyumSmartTest. Orders
  and customers stack: an order tapped in the customer drawer opens over it and closing it shows the customer again;
  the customer opened from an order opens over the order. "Düzenle" turns the drawer into the form in place; the
  dialog is for "Yeni müşteri" and the page's pencil. Hosted by the entry form, the drawers' actions that leave the
  page (Yeni sipariş, Düzenle, Tamir) open a new tab (`inNewTab`), so what is typed stays. A drawer that may stack carries `appDrawerEscape` with
  `[closeOnEscape]="false"` — PrimeNG 22's own Escape closes every open drawer at once.
- **A customer's purchases are every order of theirs not cancelled, either channel** (`TrackedOrder.CountsAsPurchase`).
  A returned order still counts (it was placed), a resend after a return counts as the next (the returned one stays
  theirs), a repair none. Whose an order is is **one definition** for the purchases, the returns and the recount
  (`CustomerHistory.OrdersOf`): the record's WhatsApp orders by `CustomerId`, and the web orders of the same
  `CustomerKey` — a web customer has no record, so the key is all that joins them. A web order's own "N. sipariş" is
  **ikas's, never rewritten**: ikas knows the orders from before the import.
- **"N. sipariş" is a stored count: whatever moves a purchase counts the typed orders again** (`CustomerHistory.Recount`,
  oldest first, per customer; a web order only takes its place among them). A web order's change is heard by the panel
  itself — the sync's turn (ikas's cancel, a late arrival, a customer moved) and the panel's cancel, reopen and edit of
  a web order go through `CustomerHistory.RecountKeysAsync`, the old key and the new.
- **A name alone is no customer**: a web order with no phone is held under `|name` and joins no purchases and no returns
  (`TrackedOrder.KeyNamesAPerson`), and cannot be sent again (`PhoneMissing`). The duplicate rule still matches it by
  that key: it only warns, and the tenant decides.
- **Each order holds its own copy of the customer** (the parcel's label). The record's name and phone are written
  onto its orders only on a correction — the customers page's dialog, or an order edit:
  `UpdateTrackedOrderCommand.CustomerChange`. The same key spelt otherwise is set right unasked. Another key, when
  the customer has other WhatsApp orders, must say which it is — `Correction` (the record and all its orders follow;
  a record already holding the new key takes them in, a merge) or `AnotherCustomer` (this order alone) — or the save
  is refused (`CustomerChangeUnstated`). The dialog refuses another record's key unless `Merge` is set. "N. sipariş"
  is counted again by order date (`CustomerHistory.Recount`) for every record an order joins or leaves.
- **The record's address is the last one** (`WhatsAppCustomer.AddressAt`): an order's address replaces it only when
  the order is no older than it — an order typed today from last week's chat holds last week's door — and the
  dialog's address is the newest. The address is never written onto orders: a shipped parcel went where it went.
- **Production stages read in Turkish alphabetical order** everywhere (the setup query orders by name; the tenant has
  no order of its own to give them). `ProductionStage.SortOrder` is still a column and a field of the settings save, but
  nothing reads it for order: a stage added from a picker carries 0. A tenant that adds a stage a day soon has
  hundreds, so every stage picker is searchable.
- **A production stage's colour is only a colour** (`ProductionStage.Color`, one of a closed `StageColor` palette, the
  owner's to pick): no rule reads it, so "ready to ship" is not a property of a stage — a rule that needs one gets a
  field of its own, never a colour. A stage added from a picker is orange until the owner recolours it. A piece with no
  stage (and no deleted stage's name, below) has a tag only on an open order ("Aşama verilmemiş"); a closed order's
  shows nothing.
- **Every tenant role adds a stage by its name** (`AddProductionStageCommand`, `POST stages/add`, the `staff` group), from
  the two pickers. It takes a name and nothing else, so it cannot rename, recolour or delete; a taken name is refused
  (`DuplicateName`) and the picker selects the existing stage instead. The picker offers no add row for a name an
  existing stage folds onto (`foldStageName`: Turkish marks and case, wider than the database's collation, which is all
  the server's check and the (tenant, name) unique index have). The settings tab's own add and edit stay on
  `SaveProductionStageCommand` (owner only).
- **Any stage is deleted, in use or not** (`DeleteProductionStagesCommand`, `POST stages/delete`, a list of ids, at most
  1000, `TenantAdmin`; the settings row sends one). There is no "Kullanımda" switch and no list of turned-off stages:
  a stage is on or gone. The pieces on it keep its name as text (`TrackedOrderLine.RetiredStageName`, copied in the
  delete's own statement, `ProductionStageId` going null) and read it as a grey tag with no colour; while a stage
  exists its name is read live and follows a rename. **The delete is quiet**: no history step, no move of any order's
  last activity, `StageSetAt` as it was — hundreds of old orders must not read as touched today. A deleted stage is in
  no picker and no filter. The confirmation reads `POST stages/pieces` only when it opens, and says how many pieces
  stand on the stage and how many of those are on open orders (lines, not the report's quantities): those leave the
  workshop report.
- **"Aşamasız" means no stage and no deleted stage's name** (`withoutStage` in `TrackedOrderFilter`; the report's
  `ReportLine.OnDeletedStage`): the list's "Aşama verilmemiş" filter and tag and the report's "aşamasız" row all use
  it, so a piece on a deleted stage reads its grey name and is counted in no report row, not even that one. Choosing
  "no stage" for such a piece is a real change — it clears the name and writes the usual stage step, unlike the delete
  (`TrackedOrderLine.SetStage`, `IsAtStage`).
- **Deleting**: a customer record only with no order at all (a mistaken duplicate with orders goes by merging); an
  order only by the owner (`TenantAdmin`), only a cancelled WhatsApp one, and only when no resend or repair was made
  from it (`TrackedOrder.CanDelete`, `HasCopies`). Its number is not given out again.
- **"Güncellendi" is on the order, never on a piece**: one switch in the edit form and one in the drawer, each
  change a history step of its own; a cancelled order cannot be marked. The list shows it once on the order.
- **Everything typed in the panel is a WhatsApp order.** The create command takes no channel; a web order comes
  only by the sync.
- **A typed order's moment is the one the customer wrote** (`OrderedAt` on the create and the edit command): one
  field, day and time, that opens on now — on an edit, on the order's own moment — and never takes a day to come (the
  server refuses a time more than 10 minutes ahead). It is sent only when set by hand (the field's `dirty`): left
  alone, a new order is stamped by the server when saved and an edit keeps its moment to the second. A moment set
  right is a history step ("Order") and counts the customer's orders again (`CustomerHistory.Recount`), "N. sipariş"
  being by day.
- **Ready-made choices** — one tab ("Hazır seçenekler"), two kinds. **The cancel reasons and the payment notes are rows
  of their own and an order holds them by id** (`OrderChoice`: `OrderCancelReason`, `OrderPaymentNote`; one name once per
  tenant, turned-off entries included): a rename reaches every order; an entry an order holds is turned off
  (`IsActive`), never deleted (`ChoiceInUse`); the list filters offer the ones turned off under a heading; and one cancel
  reason always stays in use (`LastCancelReason` — a CHECK cannot see other rows; a tenant with none gets
  `OrderCancelReason.Defaults` on its first read, `OrderChoiceStore.EnsureCancelReasonsAsync`). The wire still names an
  entry by its words, which are unique — and for a cancel reason never a system reason's (`SystemReasonName`), since the
  filter and the report read those words as the system's — and the handler resolves them (`PaymentNotes`,
  `CancelReasons`): one turned off is taken only from the order that holds it. **The platings and the order notes are shortcuts**
  (`OrderTrackingSettings.PlatingChoices`, `OrderNoteChoices`, JSON columns on the settings row). A plating is the list's
  rule: one value picked from it, alphabetical, never typed — the server refuses any other (`TrackedOrderLineDrafts` for a
  plating the web shop does not sell — a product's own ikas plating values win over the list), so the list filters by it
  exactly; it is stored as the piece's own text, so one dropped from the list only stops being offered. The order note
  takes its list as a shortcut only: one-tap buttons that add the note on a line of its own (`withNote`, never twice), the
  box still free text. **The list's "Sipariş notu" filter is picked from that list but matches the words**
  (`ITrackedOrderFilter.OrderNote`): an order is found when its note holds the picked one as a line of its own. An order
  holds no id of a ready-made note — linking them would keep one fact in two places — so a note since renamed or dropped
  no longer finds the orders holding its old words.
- **A new order starts on "Kapıda nakit" and each piece on GOLD** (Ünal Bey) — GOLD as the list it is picked from
  writes it, or none when that list has no GOLD (`defaultPlating`); both stay changeable.
- **Access**: every tenant role reads and enters orders, adds, edits, merges and deletes customer records, sets
  stages and add one by its name, log calls and shipments, cancel and reopen orders; only the owner deletes an order;
  only `TenantAdmin` edits the catalogue, kinds, groups, mappings, the ready-made choices and the import window, and
  renames, recolours and deletes stages. The ikas
  connection (`/api/integrations/ikas/connection`) is one group for both modules
  (`Marketplace | OrderTracking`) — see [SUBSCRIPTION-BILLING-SYSTEM.md § Module gating](../SUBSCRIPTION-BILLING-SYSTEM.md#module-gating).
  A suspended tenant still reads (`/api/order-tracking` is a read-only path), and its sync goes on; only a
  tenant that may not read at all is skipped.

## DHL'in Excel'i

The tenant downloads DHL's "Gönderi Takip Raporu" from DHL's portal (an `.xls`; `.xlsx` is taken too) and uploads it on
the **Kargolar** page; every parcel in it ties itself to its order, or waits on that page for a person. Both channels.
Design: [the spec](../superpowers/specs/2026-11-03-order-tracking-dhl-export-design.md); DHL's own API, still to come:
[DHL-API.md](DHL-API.md). Code: `Application/OrderTracking/Dhl/`, `DhlParcel` / `DhlUpload` in `Domain/OrderTracking/`,
`features/order-tracking/dhl-parcels/`.

- **The switch** — "DHL Excel'i" under Katalog ve ayarlar → Bağlantı (`OrderTrackingSettings.DhlExportOn`, off by
  default, `PUT /api/order-tracking/dhl-export`, `TenantAdmin` only). Off: every Kargolar endpoint answers
  `OrderTracking.Dhl.Off` (409), the route and both "Kargolar" links are gone, the status filter has no DHL steps and
  the Kalan tahsilat box is hidden. Turning it off keeps every parcel and every tie. The side menu learns it from the
  profile (`UserProfileDto.DhlExportOn`, read only where the plan holds `OrderTracking`); saving the switch updates the
  session, so the row follows without a reload.
- **The file** is read by `DhlExportFile` (ExcelDataReader: ClosedXML reads no `.xls`). The header row is found by
  its cells and every column by its name, never by its letter; a workbook without DHL's headers is refused
  (`OrderTracking.Dhl.Unreadable`). 10 MB at most (`OrderTracking.DhlUploadMaxBytes`; a month of Eli Star is 2 MB).
  A row with a tracking number that cannot be read (no ship day, no recipient, a bad amount or day) is listed by row
  in the summary, never dropped unseen.
- **The cutoff** — a row whose `GONDERI TARIHI` is on or before `DhlExport:LastRefusedShipDay` touches nothing, not even
  its parcel; it is counted ("777 satır 15 Eki ve öncesi gönderilmiş — işlenmedi"). The day is the server's
  configuration, never the client's: Production takes the code's default, **2026-11-04** (nothing shipped before 5 Nov is
  read there; the real exports start 6 Nov); `appsettings.Development.json`
  and `appsettings.Staging.json` set **2026-10-15** so the October exports are readable on the test database. Each upload
  keeps the cutoff it ran under.
- **The parcel** (`DhlParcel`, table `DhlParcels`) is the tenant's, keyed by its tracking number (`GONDERI NO`, unique
  per tenant: `IX_DhlParcels_TenantId_TrackingNumber`). A later upload of the same number updates it — overlapping
  exports several times a day are the normal case. Its **step** (`CarrierStep`) is read from DHL's sentence, else its
  short word; Geri Geliyor is İade only with `IADE TESLIM TARIHI`. An older export uploaded after a newer one never
  moves a parcel back from delivered or returned, nor from coming back to on its way out (`DhlParcel.Reach`).
  **DHL's sentence stays "Geri Geliyor" for a parcel that has reached the sender**, so wherever a tag shows it, a
  returned parcel is named by its step instead (`carrierSentence`: "Geri döndü"), DHL's own words kept on hover.
- **Tying, first hit wins** (`ImportDhlExportCommand`):
  1. **Already tied** — every order holding it takes the new row ("güncellendi" in the summary).
  2. **Untied by hand** (`DhlWaitReason.UntiedByHand`) or **set aside** (`Dismissed`) — no rule below ties it again, its
     tracking number on an order included (ikas writes the number back onto a web order it was untied from); it waits
     until a person ties it. A set-aside parcel only takes DHL's news and is counted apart (`DhlUpload.Dismissed`), never
     as waiting.
  3. **Its tracking number already on an order** (typed in Kargo bilgisi, or written by ikas) — those orders.
  4. **An ikas parcel** (`REFERANS NO` = `IK-<store>-<n>-<k>`) — the web order whose ikas number is `<n>`, no name, city
     or amount asked. That order holding another DHL parcel → waits (`OrderHasParcel`, "#2822'nin zaten bir kargosu
     var"); holding another tracking number → waits (`OrderHasOtherNumber`).
  5. **A WhatsApp order, only when exactly one fits** (`DhlMatching.AutoMatch`): WhatsApp, **Hazırlanıyor (Open)** or
     **Kargoda / Teslim edildi entered by hand with no tracking number** (DHL is the only authority — its parcel replaces
     what was typed, whatever carrier was typed, PTT included; never İptal or İade), no DHL parcel and no tracking
     number, a payment method that is not blank or
     "Diğer", ordered on or before the ship day
     and at most **60 days** before it (`DhlExport:MatchWindowDays`); the **name** has the same words as `ALICI ADI`
     after folding case and Turkish marks, in any order; the **province** is the same, DHL's spelling mapped to the 81
     provinces (`AFYON` = Afyonkarahisar); the **amount** — the order's expected door amount
     (`TrackedOrder.ExpectedDoorAmount`: Kapıda nakit / kart → the total, Havale/EFT → Kalan tahsilat, Kredi kartı → 0)
     equals `KAPIDA TAHSILAT BEDELI` (blank = 0). Two orders that fit → it waits.
  6. Otherwise it waits (`NoOrder`).
- **One DHL parcel per order; a parcel may hold several orders** (one customer's two orders in one box, tied by hand).
  A cancelled or returned order is never tied by name, city and amount (rule 5) — but the same tracking number (rule 3)
  and the ikas order number (rule 4) tie it too: the parcel did leave, and the **DHL çakışma** tells the tenant to stop
  it. Tied by hand, or cancelled by ikas after its tie, it likewise stays İptal, takes DHL's fields and raises it.
- **"DHL çakışma"** (`TrackedOrder.InDhlConflict`): a cancelled order of either channel that holds a DHL parcel — a parcel
  to stop, or one that came back, its match left to take off. **Its own question beside ikas's "Çakışma"**, never folded
  into it: the answer is with DHL and the Kargolar page, so it has its own row chip, filter, count line over the list and
  drawer block (`HasDhlConflict`, `DhlConflictsOnly`, `OrderConflictAlerts.dhlCount`), and one order may be in both.
  Computed, never stored: untying the parcel or reopening the order clears it. **Urgency** (`dhlConflictIsUrgent`) by
  DHL's own step: red while the parcel is out (on the road, undelivered, delivered, coming back), amber once it is
  `Returned`.
- **What a tie writes on the order** (`TrackedOrder.TakeDhlParcel`): carrier "DHL eCommerce", the tracking number, the
  ship day; delivered → Teslim edildi with `TESLIM TARIHI`; returned → İade with `IADE TESLIM TARIHI`; every other step
  → Kargoda. DHL's sentence and when it changed (`CarrierStatusText`, `CarrierStatusAt`) and the step (`CarrierStep`)
  sit beside the status in the list and the drawer ("DHL: Teslim Edilemedi · 3 Kas"). Each change of step, sentence or
  status is one history step (`DhlParcelTaken`; `DhlParcelDropped` for an untie); the same row again writes nothing.
  `CK_TrackedOrders_DhlParcel` holds the step, the moment and a tracking number exactly while `DhlParcelId` is set;
  the key is the pair `(TenantId, DhlParcelId)`, `Restrict`.
- **Locked against ikas** — while an order holds a DHL parcel the sync writes none of its parcel fields and no status
  read from them, an ikas refund included (`TakeChannel`, `TakeOverMark`): a parcel DHL calls Teslim Edildi stays
  Teslim edildi after an ikas refund (owner, 2026-11-04: "DHL tek yetkilidir"). ikas keeps the customer, lines, prices and
  its **cancel**. Narrower than "Güncellendi": a tie never sets `MarkedUpdatedAt`.
- **Locked against the dialog** — "Kargo bilgisi" shows DHL's parcel read-only under "DHL'den geldi · {day} yüklemesi";
  the server refuses a hand edit (`OrderTracking.Dhl.ParcelLocked`). Its one action is **Eşleşmeyi kaldır**
  (`DELETE /dhl/parcels/{id}/orders`, `UntieDhlParcelCommand`): the parcel leaves every order holding it, each goes back
  to where it stood before the parcel (`DropDhlParcel`: a WhatsApp order Hazırlanıyor, a web order ikas's own status —
  ikas's cancel if it had cancelled; its tracking number and link are cleared with the parcel, and ikas writes them
  again only when ikas next changes that order — the sync reads only the orders ikas reports changed; a cancelled order
  stays cancelled), and the
  parcel waits as `UntiedByHand` — no later upload ties it by itself. An order without a DHL parcel keeps today's
  manual Kargo bilgisi.
- **The per-tenant DHL write lock** (`IDhlWriteLock`, `SqlDhlWriteLock`): `sp_getapplock` on `dhl-tenant:{tenantId}`,
  exclusive, owned by the transaction, released by its commit or rollback; a write waits up to 20 s, then answers
  `OrderTracking.Dhl.Busy` (409). **Every command that writes `DhlParcelId` or a parcel's wait must take it inside
  `ExecuteInTransactionAsync`, before it reads anything it decides on** — today the upload, the tie, the untie, setting
  aside and taking back (`DhlParcelBulk.ChangeAsync`), deleting an order (`DeleteTrackedOrderCommand`, which puts a deleted order's parcel back to waiting) and the "Kargo
  bilgisi" save (`RecordTrackedOrderShipmentCommand`: an upload tying the order at that moment is never written over,
  and a "Kargo bilgisini kaldır" never meets `CK_TrackedOrders_DhlParcel`; it answers `DhlParcelLocked` once the tie
  has committed). The ikas sync does not take the lock: in the millisecond window it can drift only the status and the
  link of an order a tie is writing, and the next upload's rule 1 rewrites both. Two writers
  without it each read the other's old state and can leave a parcel marked tied that no order holds. Should two uploads
  still meet, the unique tracking number stops the second, which reads the parcels again and runs once more.
- **Kalan tahsilat** (`TrackedOrder.RemainingCollection`) — what DHL is to collect at the door of a **WhatsApp order paid
  by Havale/EFT**: 0 when everything came by transfer, the rest when part did. Required, never negative, never above the
  total, and held by no other order (a web order never, whatever its method). Form, validator, domain
  (`SettleRemainingCollection`) and the table agree: `CK_TrackedOrders_RemainingCollection` requires it exactly on a
  WhatsApp bank-transfer order, between 0 and `Total`, and null everywhere else; the migration backfilled existing
  bank-transfer orders with 0. The box shows only while the switch is on, and never in the list.
- **The Kargolar page** (`/order-tracking/parcels`, `dhlOnGuard`; reached from the order list's header and the side
  menu's "Kargolar" row, right above "Katalog ve Ayarlar" — owner, 2026-11-05). The upload (`POST /dhl/uploads`) and the hand tie are `AnyTenantRolePolicy`, like recording a
  shipment; the switch is the owner's. A table like Siparişler (owner, 2026-11-03), the order list's phone rows at 375 px:
  - **Over the table, one row of tags** (information only — the tabs are the way to a list, so nothing is said twice,
    owner 2026-11-04): the last upload — its day, who sent it and the days its report covered; and, amber, the last
    upload's rows on or before the cutoff. "DHL Excel yükle" is the header's button; rows the file could not read open in
    a dialog.
  - **Four tabs** in the address (`?tab=tied`, `?tab=dismissed`, `?tab=uploads`): Bekleyen, Bağlı, Yok sayılanlar,
    Yüklemeler, each with its count from every upload (`GET /dhl/counts`, its own read because a tie or an untie moves
    them without an upload).
  - **The tracking number is written whole** in the table, the phone rows and the match sheet; the search box still takes
    its end, or all of it.
  - **Filters** (`DhlParcelFilter`, the list's and its Excel's, `GET /dhl/parcels/export`): one search box — the
    recipient or province with or without marks (`DhlParcel.SearchKey`, both folded by `TextFolding.FoldDiacritics`,
    apart by `|`), or digits alone as a tracking number's end ("…4780") — both carried by the tab's index
    (`IX_DhlParcels_TenantId_WaitReason_ShippedOn`), the page read by its ids; DHL's step; why it waits (waiting tab); the
    ship day (the order list's periods); the province as the panel names it, matched against DHL's spellings of it
    (`AFYON` for Afyonkarahisar); whether DHL collects at the door. Sorted by ship day (default, newest first),
    recipient or door amount.
  - **Eşleştir** (one tap) only when the best offer's name agrees (`Same` or `Partial`) **and no other offer is exactly as
    good** (`DhlSuggestion.Rivals`, owner 2026-11-04: one customer's Monday and Tuesday orders of one amount fit a Wednesday
    parcel alike, so nothing ties by itself and the one on top, merely the newer, is not picked for the person; a tag says
    "1 eşit öneri daha"); "Başka sipariş" always. An offer
    whose WhatsApp order a person marked shipped by hand says "elle kargolandı" (`DhlSuggestedOrderDto.ShippedByHand`).
    **The offer is one column of two lines** (owner, 2026-11-04 — rows stay two lines, and three columns for it was
    too many): the order number, and beside it who the order is for (a name tag and a province tag) over what it costs
    (an amount tag, and "elle kargolandı" when a person marked it). Each tag says what the order has with an icon and a
    colour for how it reads against DHL (✓ the same, − some of the name, ✗ different); the verdict in words is its
    tooltip; an amount that differs names DHL's ("₺1.259 · DHL ₺0"). A phone and the sheet draw the same tags
    (`DhlAgreement`). A name that does not agree shows as an amber or red tag; there is no one-tap Eşleştir then.
    **The buttons stand one under the other, in the same place in every row**: Eşleştir in the first row, "Başka
    sipariş" and "Yok say" (an icon on the desk) side by side in the second; where there is no Eşleştir the first row
    stays empty.
    The Bağlı tab lists each parcel's orders (`DhlTiedOrderDto`), each opening the order drawer over the page, and
    **Eşleşmeyi kaldır**.
  - **Yok say** (`POST /dhl/parcels/dismiss` and `/restore`, owner 2026-11-05): a waiting parcel the tenant does not want
    in Bekleyen is **set aside**, never deleted, and taken back from the Yok sayılanlar tab.
    - **It is a wait reason, not a flag** (`DhlWaitReason.Dismissed`): `WaitReason` already picks the tab, so the tab's
      index serves it and `CK_DhlParcels_Wait` (no `WaitOrderId`) needs no second column. So **a query that means
      "waiting" goes through `DhlParcelFilter.InTab` / `IsWaiting`, never `WaitReason != null`**, which would count it.
    - Only a waiting parcel is set aside (a tied one is untied first, `DhlParcelNotWaiting`); only a set-aside one is
      restored, back to `NoOrder` (`DhlParcelNotDismissed`). Tying it by hand takes it back like any waiting parcel.
    - An upload still brings its news (step, sentence, door amount) but never ties it or makes it wait
      (`ImportDhlExportCommand.Place`); the journal counts it in a column of its own.
    - **The bulk acts on the question, not on rows** (`IDhlParcelSelection`: the list's applied criteria, or up to
      `DhlParcelBulk.MaxParcelIds` ids) and **on the count a person confirmed**: `ExpectedCount` is the number on the
      button, and a list that changed meanwhile is refused whole (`DhlSelectionChanged`, 409). One row asks nothing; the
      bulk asks first, with its count.
  - **The door gap** (`DhlDoorGapDto`, `DhlDoorGaps`): the waiting list's red amount tag is gone once a parcel is tied, so
    a tied parcel whose orders expect another amount at the door than DHL collected says so — on the Bağlı tab and in the
    order drawer's DHL line — and the count line over the Bağlı list (`DhlCountsDto.DoorGaps`, read by `HasDoorGap`'s own
    rule so number and list agree) or "Tutarı uyuşmayan" narrows the list to them (`HasDoorGap`, the Excel's too).
    **Derived, never stored**: the tied orders' `ExpectedDoorAmount`, a box's summed, against `DhlParcel.DoorAmount`, sent
    only while they differ, so it clears when the order is put right (Kalan tahsilat on a havale order, the payment
    method on any other). An order that does not say how it is paid has no door to compare: no gap. Amber, not red — the
    customer may have paid another way. **One rule, two forms**: `TrackedOrder.ExpectedDoorAmountExpression` is what the
    filter runs in SQL and mirrors `ExpectedDoorAmountOf`; `RemainingCollectionTests` reads every payment method through
    both, so a change to one that misses the other fails there.
  - **The upload journal** (`GET /dhl/uploads`, newest first): when, who, the file, its counts, and the days the report
    covered (`DhlUpload.RangeFrom` / `RangeTo`) — its title's ("1.10.2026 ile 2.11.2026 Arası Gönderi Takip Raporu"),
    else the first and last ship day of its rows, those before the cutoff included. Both or neither
    (`CK_DhlUploads_Range`); an upload made before the journal names none.
  - **Suggestions** (`DhlMatching.Suggest`, ten at most) are a person's to confirm, never automatic: orders with no DHL
    parcel, not cancelled, ordered on or before the ship day and at most **120 days** before it
    (`DhlSuggestions.WindowDays`; any channel, any status). Kept when the name
    agrees at all, or the province and amount both do; a pair of one customer's orders whose amounts add up to DHL's is
    offered together. The weights are the constants in `DhlMatching`.
  - **Başka sipariş** ties up to ten orders at once (`PUT /dhl/parcels/{id}/orders`). It offers to set Kalan tahsilat to
    DHL's figure only for exactly one WhatsApp bank-transfer order whose remainder differs and whose total covers DHL's
    figure, off by default. Tying a parcel already tied moves it: its old orders go back first.
  - **The guide** ("Eşleştirme nasıl çalışır?", `dhl-guide`) states every rule of this section with its numbers; the
    cutoff and the window come from the server (`DhlExportSetupDto`), never a second copy. A rule added or changed
    changes the guide in the same commit.
- **The order list has two boxes, two questions** (2026-11-04). "Sipariş durumu" is the order's own state (Hazırlanıyor,
  Kargoda, Teslim edildi, İptal, İade; `?status=Shipped`). "DHL durumu" is where DHL says the parcel is — all seven
  `CarrierStep`s, several at once (`?dhl=Undelivered,ComingBack`), drawn only while the DHL switch is on — and the two are
  asked together: both must hold. They mostly agree, because a tied parcel moves the order's state (every step but the
  two ends is Kargoda; Teslim Edildi is Teslim edildi; a return that reached the sender is İade), but not always: a
  cancelled order keeps İptal while its parcel is still on the road (the conflict), and an order with no DHL parcel has no
  step at all. "Who do I call today" is Teslim Edilemedi + Geri Geliyor in the DHL box. The Turkish names are DHL's own
  sentences (`GONDERI DURUM ACIKLAMA`), the words the DHL column shows, never a short word of ours: the person picks what
  they read ("aynı dili kullanalım", the meeting with the tenant's owner). Only "İade" (a return that has reached the
  sender, `Returned`) has no DHL sentence of its own: DHL still says "Geri Geliyor" there. A link from before the split
  (`?status=dhl:…`) opens on no filter. The Kargolar page's own "DHL durumu" is the same box, several at once
  (`?step=Undelivered,ComingBack`; a link with one step still opens).
- **DHL is the only authority** (2026-11-03). On Eli Star's test copy most waiting WhatsApp parcels belonged to orders
  marked Kargoda or Teslim edildi by hand with no number (174 orders; once an Open-only rule skipped them), so such an
  order now ties itself like an open one. The tie writes DHL's carrier, number and days over the typed ones and the
  status follows DHL (a hand-Teslim order whose parcel is still on the road becomes Kargoda; a hand-Kargoda one DHL
  delivered becomes Teslim edildi). **Eşleşmeyi kaldır** leaves it Hazırlanıyor — the hand state is not restored. One
  that carries a tracking number is no candidate: an equal number is rule 3, a different one never ties by itself.

## Reports

**Hidden for now:** the page has no menu row and no route, so nobody reaches it. The component
(`features/order-tracking/reports/`), the endpoint and its client stay in the code for later; bringing it back is the
route in `order-tracking.routes.ts` and the row in `menu-items.ts`.

`/order-tracking/reports` ("Raporlar") is the owner's (`TenantAdmin`, like the counter's `/reports`: it shows
turnover). One request answers every section: `OrderTrackingReports` (its own endpoint group, so its client is
`order-tracking-reports.service`) → `GetOrderTrackingReportQuery` → `OrderTrackingReportBuilder`, a pure class that
defines every figure over a projection of all the tenant's stored orders. The page (`features/order-tracking/reports/`)
only picks the period and draws; it computes no figure of its own.

- **Days are the server's.** The period resolves to tenant days on the server (`ReportWindow`), and the comparison
  windows come back named (`PreviousWindow`, `LastYearWindow`) — the page never recounts a date.
- **Days to the carrier are the list's `DelayDays`**, one rule over the entity and the report's fields, so the list's
  "sevk gecikme" and the report never disagree.
- **"Uzun bekleyen" is the tenant against its own normal** (the P90 of its recent shipments), not a fixed number. The
  list's red still uses its fixed 3 days (`LATE_AFTER_DAYS`); whether it should follow the report's rule is open.
- **Change badges** follow `DASHBOARD-THRESHOLDS.md` #15, with lower-is-better figures inverted (`deltaReading`), no
  badge on a share (it moves in points), and none against a window the stored history does not cover whole
  (`comparable`).
- **Last year is drawn as zero where there is no data**, as on the counter's trend — the user's choice.
- Thresholds: [DASHBOARD-THRESHOLDS.md](../DASHBOARD-THRESHOLDS.md#sipariş-takip-report).

Traps the report is built around:

- **The import starts 30 days before the connect day**, so the first weeks of history are incomplete: a comparison
  window reaching back there holds only its tail, and a parcel shipped then is there only if it was quick. Hence
  `comparable` and `ShipHorizonDays` — drop either and the page measures the import, not the tenant.
- **A cash-on-delivery refusal shows only once the parcel reached the door**: the loss by payment method is out of the
  settled orders (`ReportPaymentDto.Settled`), never all of them.
- **A WhatsApp order's hour is when it was typed into the panel**, not when the customer wrote — the hour grid says so
  and lets the reader pick the channel.
- **Most web pieces carry no plating**, so the plating donut counts only what is written and names the rest under it.
  A piece with two platings (one on the chain, another on the charm) counts under each, one holding the same plating
  twice only once, so the rows can add up to more than the pieces.

## Traps

- **Test ikas orders on Goldman (tenant 1)**, which is connected to the ikas development store. Eli Star (tenant 6) on KuyumSmartTest is a copy of the real tenant's data and its ikas connection opens with this machine's key, so write nothing to ikas from it: see `docs/marketplace/IKAS-INTEGRATION.md` → Stored credentials.
- **WhatsApp copies a phone with no-break spaces and direction marks** (U+00A0, U+202A…): `AddressParser` folds every
  Unicode space to a plain one and drops the marks before reading, or the number lands in the address.
- **The page is never machine-translated** (`translate="no"` and `<meta name="google" content="notranslate">` in
  `index.html`): a translating browser turned "Üretim aşaması" into nonsense on a tenant's laptop.
- **WhatsApp orders saved before the register have no `CustomerId`** (KuyumSmartTest only — PROD had none): they
  belong to no customer until they are edited, when the edit finds or makes their record. No backfill.
- **A typed line's choice must be one of the product's own ikas values** for a field the product has a
  variant for; a field it has none for takes nothing, the plating aside (the tenant's list) — the form draws no box
  there, so a value could only be one no screen shows. The check reads the catalogue, so it lives in the handlers
  (`TrackedOrderLineDrafts`), not the validator — same field-keyed 400. A blank choice is no choice, and a value the
  line already holds stays: an import or an old order is never refused on its next save.
- **A variant type's name is matched exactly**, case included: a live store holds "STİL" and "Stil" as two
  types. The column has a binary collation (`VariantFieldMappingConfiguration`) — the database's Turkish
  case-insensitive one would call them one name and refuse the whole sync turn.
- **ikas keeps a phone as the customer typed it** ("+905…", "05…", "5…") — the translator stores it by the same
  rule (`PhoneOf`); a number the rule cannot read is kept as typed, never refused: the order is the web shop's.
- **The ring needs a tap first**: browsers block audio until the page is touched, so there is a "sound on" switch
  (per device, `localStorage`) — in the topbar beside the bell, for a user of a tenant with the module, and on the
  order list. After a reload the switch is already on, but the audio starts only with the first touch anywhere on
  the site; an order that arrives before it is not rung for (the list shows it). A closed tab and a locked phone
  hear nothing — that is push, not built.
- **One ring per order, however many tabs**: every open tab receives the order; the tabs claim it with the Web Locks
  API (`order-ring-{id}`) and only the one that gets the claim rings. A tab the user has not touched cannot start
  its audio and does not claim.
- **No ring for an order you typed yourself**: an arrival names who typed it (`OrderArrival.EnteredBy`, null for a
  web order); the author's own pages refresh but stay quiet — twenty orders typed in a sitting are not twenty rings.

## Not built yet

DHL's API (the Excel is built: [DHL'in Excel'i](#dhlin-exceli); what remains is in [DHL-API.md](DHL-API.md#open)).
Stock by letter, invoicing from the panel, a customer's own order form, push notifications, a "Hediye / promosyon"
kind (decided against: a free gift is a typed order at 0).

**Waiting on Ünal Bey's answer** (asked in the 13 October meeting, not settled):

- **"6" = "altı"**: a number written as a digit or as a word finding both ("6 numara kalp" / "altı numara
  kalp"). Open: which numbers (1–10?), and only in what is written. It must match whole words — "altı"
  sits inside "altın".
- **Initials, "Ö R" finding "Ömer"**: unclear from the transcript whether it was asked for; advised against,
  since every two-letter search would bring unrelated names.

**To ask Ünal Bey before the go-live:**

- **How many orders a day** reach the web shop, and how many a shift are typed from WhatsApp. The import
  window (the last 30 days) and the list's page size are sized by it.
- **How old is the oldest order not yet shipped?** The window is the last 30 days and nothing outside it is
  taken: a web order older than that, still waiting, stays in ikas. Decided 2026-10-21 not to take waiting
  orders of any age — a tenant with years of unpaid ones would fill the list's "Hazırlanıyor" orders with them. If he has
  some that are real work, the owner moves the date back under "Katalog ve ayarlar".
