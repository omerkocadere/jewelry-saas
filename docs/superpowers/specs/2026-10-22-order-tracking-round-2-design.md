# Sipariş Takip — round 2 (Ünal Bey, 22 October 2026)

**Status:** design, every question answered (22.10.2026); awaiting the user's approval. Source: the user's four
meeting transcripts with Ünal Bey (22.10.2026) and the user's answers in the session that followed. Module
docs: [ORDER-TRACKING.md](../../order-tracking/ORDER-TRACKING.md). Read it first — its rules (two owners per
order, nothing written to ikas, an order is never deleted, a timeline step names what changed) all still hold.

## Why

Ünal Bey has used the panel for a day at the counter. Nothing he asked for changes what the module is; he
asks for the things that make it his daily sheet: find any order fast, move a batch of pieces through
production in one go, see where a parcel stands apart from where its pieces stand, handle a return and a
repair as real shipments the DHL matching can tell apart, and be warned before sending to a customer who
sent the last one back. Success: he stops opening his Excel.

## Already done (22.10.2026, uncommitted, verified at 375×667)

- The list opens on **every** order (no default status tab). The four tabs ("Hazırlanan / Kargoda / Kapanan
  / Tümü") are gone from the bar; the panel holds a **"Kargo durumu"** dropdown with the five states, one
  at a time (`?status=` in the address).
- The search box hint no longer says "telefon" (the phone is searched only when "Telefon" is picked).
- **Every order typed in the panel is a WhatsApp order** (the user: "panelden web siparişi hiçbir şekilde
  eklenmeyecek"). `CreateTrackedOrderCommand.Channel` and the entry form's channel picker are gone; a web
  order comes only by the sync.
- **Ready-made choices (was G8)** — a "Hazır seçenekler" tab under Katalog ve ayarlar (owner only), three
  lists stored on `OrderTrackingSettings` (JSON columns, migration `OrderChoices`): **Kaplama**,
  **Hazır ödeme notları**, **Hazır sipariş notları**, each a PrimeNG InputTags. The entry form's plating box
  (a product with no plating variant in ikas) is a `p-autocomplete` offering the list and still taking any
  text; under each of the tenant's two note boxes — in the entry form and in the drawer — the notes are
  one-tap buttons that add the note on a line of its own (never twice). Goldman's test tenant holds Ünal's
  values: *14K altın 0,10 mikron · 14K altın 0,20 mikron · Rodyum beyaz rodaj · 22K kaplama*,
  "Görselden sonra havale bekleniyor", "Kargo öncesi görsel atılacak".

## Goals

Numbered so the plan can refer to them. Each says what the tenant sees; the "how" notes are the parts
already decided. Everything else is the builder's.

### G1. A WhatsApp-copied phone is read

The address parser misses a number copied from WhatsApp: WhatsApp writes it with non-breaking spaces
(U+00A0) and direction marks (U+202A … U+202C) around it. Reproduced 22.10 with Ünal's own message:
typed by hand it parses whole; with the WhatsApp characters `phone` is empty and the number lands in the
address line. **How:** `AddressParser.Parse` folds Unicode spaces (`\p{Zs}`, U+00A0, U+202F, U+2007) to a
space and drops the format marks (U+200E/F, U+202A–U+202E, U+2066–U+2069, U+FEFF) before reading. A
test with exactly that message.

### G2. The page is never machine-translated

On Ünal's laptop Chrome auto-translated the page and mangled labels ("üretim bölgesi kişnemiş"). **How:**
`<html translate="no">` and `<meta name="google" content="notranslate">` in `index.html`. App-wide, on
purpose — every screen's Turkish is already Turkish.

### G3. One row per piece, with the order merged across its pieces

The user: "ne kadar ürün varsa o ürünler satır olarak görülmeli ve seçilebilmeli." Today a row is an order
and shows its first (or matching) piece with "+1".

- **Desk table:** one row per piece; the order's own cells (number, date, customer, parcel state, total)
  span its pieces — PrimeNG Table's `rowGroupMode="rowspan"` with `groupRowsBy` the order id (checked in the
  PrimeNG MCP, 22.1: `rowspangrouping` example). Each piece row has its own picture, letters, values and
  **stage**. Paging stays by order (the server pages orders; the screen flattens each order's pieces), so a
  page never cuts an order in two.
- **With a piece filter or letters in the search,** the order still shows all its pieces; the ones that
  brought it are marked (today's `MatchingLinesAsync`), so the tenant sees why it came and what else is on it.
- **Phone:** the same idea in the list — an order block with one line per piece.
- **Excel** already prints one row per piece; unchanged.

### G4. Parcel state and production stage, side by side

They are already two things in the data (`TrackedOrder.Status` per order, `ProductionStage` per line);
the screen still mixes them.

- **Desk table:** a "Kargo durumu" column (per order, merged) beside "Üretim aşaması" (per piece row).
- **Phone:** both tags, always (today it shows the stage *or* the status). The user's standing rule:
  states stay visible at every width; a narrow screen stacks them, never drops one.
- **The day a piece entered its stage** is shown with the stage ("P18 · 18.10") — Ünal: P18 means "sent to
  punta on the 18th", and the day must be visible. Stored on the line when the stage is set
  (`TrackedOrderLine.StageSetAt`); the history keeps recording the step as today.
- **Filters:** "Kargo durumu" (done) and "Üretim aşaması" (exists) stay separate dropdowns.
- **A WhatsApp order can be marked returned.** Today `RecordShipment` derives Open/Shipped/Delivered
  only, so "İade" can only come from ikas. Add a "returned on" day to the shipment a tenant records
  (`OrderShipment.ReturnedAt` → `TrackedOrderStatus.Returned`). DHL will set it later (phase 2); until then
  the tenant does, in the drawer's parcel section. A return is never a production stage.
- **Kept:** "Sevk gecikme" stays an Open-order figure.

### G5. Date filter on the list

"Sipariş tarihi": Tümü · Bugün · Bu hafta · Bu ay · Aralık — the Faturalar list's preset picker
(`presetForm` / `datePreset.*` in `invoice-list`), on `OrderedAt`, in the tenant's days
(`DateOnly.AtTenantMidnight()`, `[From, To + 1)`) with the shared date-range validator. Inside the folded
panel, and **a filter like the others** (counted on the badge, cleared by "Temizle", in the address) — not
a tab. This is also Ünal's "search only the last month": he picks "Bu ay" and searches.

### G6. Tick pieces, set one stage

With G3 every piece is a row, so **the tenant ticks pieces, not orders** — what moves is exactly what was
ticked (the bileklik on the same order as a ticked kolye stays where it is).

- A checkbox per piece row (PrimeNG Table `selectionMode="multiple"` + `p-tableCheckbox`, `dataKey` the
  line id) and a header checkbox for the page; "Aşama ver" → a stage (or "Aşama verilmemiş") → apply.
- One command for the batch (line ids + stage), one history step per order, a cancelled order's pieces
  refused per order, not for the batch. Cap the batch at 200 pieces (Ünal: "100–200 in a day").
- **Phone:** a "Seç" mode that turns the piece lines into checkboxes; the action bar sits at the foot of the
  screen (frontend rule: the primary action stays reachable).
- Every tenant role may do it, like a single stage change today.

### G7. "Aranacaklar"

The call log is the drawer's phone button ("Arama kaydı": what was said, and **"Tekrar arama tarihi"**,
`TrackedOrderCall.CallBackOn`); the calls are listed in the drawer under "Müşteri aramaları". Ünal set a
call-back for 31 Ekim and asked how he would find it again:

- A list filter **"Aranacaklar"**: orders whose **latest** call carries a call-back day, whichever day.
  Logging a new call without a call-back day takes the order off. *(First built as "due only" — today or
  past — on the guess that a call-back for next week is not work for today. Wrong: the tenant set the 31st
  and the order was not on the list until the 31st, so nobody could find it again. Corrected 2026-10-29.)*
- A phone icon on the row while a call-back is due, today or past (both widths) — that is what tells today's
  calls from the later ones inside the filter.

### G8. Payment on a WhatsApp order: a state, and a filter

A WhatsApp order's method is already editable (the drawer's pencil opens the whole order in the entry
form); what is missing is whether the money is in. Ünal: "havale bekleniyor — söz verenler var", later
"havale geldi".

- New `PaymentStatus` on the order: **Bekleniyor / Alındı**, null = not said. Set and changed in the
  drawer **in place** (like the terms panel: no dialog over the drawer), **WhatsApp orders only** — every
  order typed in the panel, resend and repair copies included (they are WhatsApp orders now, see above). A
  web order shows no payment state and cannot be given one — ikas owns its payment. Each change is a
  history step ("Ödeme").
- List filters: **"Ödeme yöntemi"** and **"Ödeme durumu"**. "Havale bekleniyor" = Havale/EFT +
  Bekleniyor; no separate value.
- The method may also be changed in place in the drawer (WhatsApp only), so changing it does not mean
  opening the whole edit form.

### G9. Resend after a return, and repair — a new order, copied

Today "İadeden yeniden sevk" is a kind toggled on any order. Ünal: it must make a **new row**, because the
returned parcel and the new one are two DHL shipments, and the matching must find each.

- **From a returned order** (any channel, status `Returned`): "İadeden yeniden sevk et" → confirm ("Yeni
  bir sipariş açılacak, onaylıyor musunuz?") → a new order opens, a copy of the customer, address and
  pieces, kind `ResendAfterReturn`, linked to its source (`SourceOrderId`), its own number, no stages,
  no parcel. The source stays `Returned`, untouched.
- **From a delivered order:** "Tamir / bakım gönder" → same confirm → a copy, kind `Repair`, **editable
  before it is saved** (it opens in the entry form prefilled), with a description in the order note
  ("kilidi kırıktı"). Price 0 by default (it is sent free); the tenant may type one. No separate
  "Hediye / promosyon" kind (the user: "olmasın") — a free gift goes out as an ordinary typed order at 0.
- **The kind is no longer chosen by hand.** It is set by how the order was made: typed = Yeni satış, the
  resend action = İadeden yeniden sevk, the repair action = Tamir / bakım. The kind control leaves the
  drawer's terms panel and the entry form. The server refuses a resend whose source is not `Returned` and
  a repair whose source is not `Delivered` (a 409 coded under `OrderTrackingErrors`).
- **The copy is a WhatsApp order**, whatever the source's channel (everything made in the panel is).
- **What the copy carries** (my calls): the pieces **exactly as the source holds them** — a retired product,
  an option ikas no longer offers or an extra option is copied as it is, without the catalogue check a
  typed line goes through (it is the same piece going out again; in the repair form a copied line is
  checked only if the tenant changes it — **amended in the plan: a repair is saved through the entry form, so its
  pieces go through the normal typed-line check**; only the resend copies verbatim). The resend keeps the source's prices and shipping fee, takes
  payment method **Havale/EFT** with state **Bekleniyor** (Ünal: "arasında havale yaptı") — all editable
  afterwards like any typed order. The repair takes price 0 (see above), no payment method.
- **How many** (my calls): a returned order is resent **once** — a second "İadeden yeniden sevk" from the
  same source is refused (409), which also stops a double tap making two orders; if the resend comes back
  too, it is itself `Returned` and is resent from there. A delivered order may be sent for repair **any
  number of times**; the drawer lists every repair.
- **Counting** (my call): a resend or a repair is not a new purchase — it does not raise "N. sipariş".
- Both orders link to each other in the drawer ("Bu siparişin iadesinden açıldı: #1023" / "Yeniden
  gönderimi: #1088").
- The list tags every non-sale kind (resend, repair), and "Sipariş türü" filters all three.

### G10. A WhatsApp customer's earlier orders, and the return warning

Ünal: typing a returning WhatsApp customer should fill their phone and address, say "4. siparişi", and
**warn when an earlier order came back** — he then asks for a transfer before sending.

- **Where "N. sipariş" comes from.** A web order's number is ikas's own (`customerOrderCount`) and is shown
  as ikas gives it. ikas knows nothing of WhatsApp orders, so a WhatsApp order's number is ours.
- **Who is the same customer (WhatsApp).** Ünal: "telefon numarası, isim … aynıysa aynı kişidir" — **the same
  phone and the same name** (folded: case, marks and spacing ignored — "Gönül polat" = "Gönül
  Polat"). Today the count matches the phone alone, which is why #917 "asdasd" read "2. sipariş": #903
  "Gönül polat" (WhatsApp, typed that morning) has the same number. **Confirmed by the user.**
- **Entry form:** typing a name or a phone offers earlier WhatsApp customers (name · phone · city, from their
  latest order); picking one fills name, phone, province, district and address — all still editable.
- **Warning in the entry form and in the drawer:** "Bu müşterinin daha önce N iadesi var" when an earlier
  order of the same customer is `Returned`, with a link to them.
- **"N. sipariş"** shown on the row and in the drawer, as a link that opens the list filtered to that
  customer.
- **"WhatsApp müşterileri" page** under Sipariş Takip: one row per customer with a WhatsApp order — name,
  phone, city, order count, return count, last order day; tap → the list filtered to that customer. Search
  by name or phone.
- **My call: no customer table.** Everything asked for is read from the orders themselves; a table earns its
  place only when the tenant records something about a person that is on no order (a note, a block).

### G11. "Güncellendi" — a WhatsApp order changed after it was taken

Ünal: he wants to change everything of a WhatsApp order — name to address, pieces to notes. **That already
exists:** the drawer's pencil opens the whole order in the entry form (`/order-tracking/:id/edit`). What is
new: a **"Güncellendi"** switch **on each piece** in that form (the user: "ürüne konması lazım").

- Only a piece whose switch is on as the order is saved is marked **updated**; an edit saved with the
  switch off (a typo fixed) marks nothing. The history on the right records every edit as today, switch
  or not, and the marking as a step of its own ("Kolye → güncellendi").
- **The mark never goes** (the user: "hiç kalkmasın"): once saved, the piece's switch shows on and cannot be
  turned off. Stored as the moment it was marked (`TrackedOrderLine.MarkedUpdatedAt`), shown with its day
  ("Güncellendi · 22.10").
- WhatsApp orders only — a web order's pieces are ikas's and are not edited in the panel.
- The list shows the mark on the piece's row (a tag, both widths) and filters by it ("Güncellenenler" — a
  piece filter: it holds on the same piece as the kind, group and stage filters, like they do).

## Non-goals (this round)

- **Invoicing from Sipariş Takip** — the user: "fatura kısmı şimdilik kalsın".
- **DHL** (Excel, then API) — the user is researching DHL's API with Ünal separately. G4's `ReturnedAt` and
  G9's separate rows are what DHL will need; nothing else is pre-built for it.
- **Roles** — Ünal's staff use Yönetici for now; restricted roles come when he asks.
- A "Hediye / promosyon" order kind; the subscription price; a customer table (see G10); push notifications.

## Anti-goals (would fail even if it ran)

- A field filled wrongly by a guess (parser, customer fill-in): leave it empty and offer the candidates.
- Anything hidden at a narrow width that is shown on a desk (states, the payment state, the call-back icon,
  the "Güncellendi" mark).
- A dialog opened over the order drawer.
- A web order's ikas-owned fields becoming editable, or anything written to ikas.
- Shims for old test rows (no legacy data: e.g. existing `ResendAfterReturn` orders with no source, or typed
  orders stored with channel Web, stay as they are; no migration rewrites them).

## Constraints

- All of `ORDER-TRACKING.md`'s rules; the backend/frontend rules files; mobile-first at 375×667.
- New text in all six translation files.
- Migrations are additive (new columns, nothing dropped); the user applies them by restarting 5122. Never
  commit unless the user says so.

## Left to the builder

The command/endpoint shapes, the stage-batch cap if 200 proves wrong, the "WhatsApp müşterileri" query
(group by the folded phone + name over the tenant's WhatsApp orders), where the drawer puts the links and the
warning, the order of the work.

## Answered by the user (22.10.2026)

1. **G10:** the same customer is the same phone **and** the same name.
2. **G11:** the "Güncellendi" mark is on the **piece**, and it **never goes**.
