# Order tracking: DHL's shipment export brings every parcel's state to its order

**Status:** built on 2026-11-03 and verified end to end. **Panel:** Sipariş Takip
(`docs/order-tracking/ORDER-TRACKING.md`; DHL facts in `docs/order-tracking/DHL-API.md`). First tenant: Eli Star (6).

## Intent

Eli Star ships every order with DHL eCommerce and pulls DHL's portal report ("Gönderi Takip Raporu", an `.xls`) three
or four times a day. Today the staff read it by hand in Excel to learn which parcels were delivered, which could not be
delivered and which are coming back, so they can call the customer the same day. WhatsApp orders hold no tracking number
at all, so the panel cannot tell whether one has left; an order that left but looks open gets produced and shipped twice.

The tenant uploads the report; KuyumSmart does the rest: it ties each parcel to its order, writes the parcel and DHL's
own status onto the order, and lists every parcel it could not tie so a person ties it by hand, helped by suggestions.

## What the owner decided (their words, in substance)

- **The tenant uploads DHL's Excel; KuyumSmart does the rest.** No DHL API in this phase (`DHL-API.md`: no public
  customer-integration API, and the free tracking API cannot find a parcel by customer).
- **Both channels.** Web (ikas) orders take their parcel from the export too, and **what the export wrote is never
  overwritten by the ikas sync.**
- **WhatsApp orders are matched by name and surname, city and amount.**
- **Kalan tahsilat.** A bank-transfer order gets a field for what DHL collects at the door: 0 when the customer
  transferred everything, the remainder when they transferred part ("1.500 ₺ ürün, 750 ₺ havale → 750"). It must equal
  the export's `KAPIDA TAHSILAT BEDELI` for the order to match.
- **Use DHL's language.** DHL's own sentence ("Alıcı Adresine Yönlendirildi", "Teslim Edilemedi", "Geri Geliyor") shows
  on the order and is filterable; nobody types it.
- **The cutoff.** Never process a shipment whose `GONDERI TARIHI` is on or before **2026-11-03** — not after release,
  not when such a file is uploaded; warn instead. In the test environments the cutoff is **2026-10-15** (the latest
  real export ends 2026-11-02).
- **Never write to the production database** while building or testing this.
- **Unmatched parcels** get their own page, filterable, where a person ties each to existing orders through an easy
  screen with **suggestions**. Orders are never pre-marked "shipped" to make matching work.
- **No "Bizim değil" button**: the export is the tenant's own; every parcel in it belongs to some order.
- **Trendyol parcels get no special rule.** They may be entered as WhatsApp orders; they go through the same matching.
  If they pile up unmatched in the first week, revisit.
- **DHL-written parcel data is locked against hand edits.** The only action on it is "Eşleşmeyi kaldır" (undo a wrong
  match: the parcel goes back to the unmatched list). Orders with no DHL parcel keep today's manual "Kargo bilgisi".
- A separate page for this is a good idea ("Kargolar").
- **DHL is the only authority** (2026-11-03, after the test run: Eli Star's staff had marked 174 WhatsApp orders
  Kargoda/Teslim edildi by hand with no tracking number, so their parcels waited). Such an order ties itself like an
  open one, and DHL's data replaces what was typed. "Eşleşmeyi kaldır" leaves it Hazırlanıyor. Confirmed 2026-11-04
  for both edge cases: a hand-typed other carrier (PTT) with no tracking number does not keep an order out of tying,
  and an ikas refund does not turn a parcel DHL delivered into İade.
- **The Kargolar page is a table** (`p-table`, like Siparişler) on the desk, with the order list's phone rows on a
  phone — not cards.
- **The summary states where the file's parcels stand**: how many are tied to their orders, how many wait, how many
  rows were before the cutoff — not only what this upload changed.

## Non-goals

- The DHL API (Unified Tracking, Push) — later, per tenant, see `DHL-API.md`.
- Creating barcodes or shipments at DHL.
- Carriers other than DHL eCommerce Türkiye, and any other export format.
- A warning for days the tenant forgot to export (Eli Star exports several times a day; the owner dropped it).

## Anti-goals

- **A parcel that left must never look unsent.** An unmatched parcel stays visible until a person ties it.
- **No silent wrong match.** Automatic matching only when exactly one order fits every rule; anything looser is a
  suggestion a person confirms.
- **No row on or before the cutoff touches an order**, whatever the file holds.
- **ikas never rewrites what DHL wrote.**

## The export, as it is (three real files, 2026-11-02)

Binary `.xls` (BIFF8, OLE header `D0 CF 11 E0`), one sheet. Row 1 is a title ("1.10.2026 ile 2.11.2026 Arası Gönderi
Takip Raporu"), row 2 the headers, data from row 3. 37 named columns (the sheet is 62 wide; the rest are empty). Up to
~1,800 rows per month for Eli Star. The columns that matter:

| Col | Header | Use |
| --- | --- | --- |
| A | `GONDERI TARIHI` | dd.MM.yyyy — the day it left; the cutoff reads this |
| B | `GONDERI NO` | tracking number, 12 digits, unique per parcel — the parcel's key |
| E | `REFERANS NO` | `IK-680901-2822-1` = ikas store 680901, ikas order **2822**, package 1. `RF…` = typed at DHL. Trendyol: `72…` |
| H | `ALICI ADI` | recipient, name and surname in one cell, upper case |
| I | `ALICI ADRES` | masked by DHL (`Z**** M**`) — useless |
| L | `VARIS IL` | province, DHL's spelling (`AFYON`, not `Afyonkarahisar`) |
| U | `KAPIDA TAHSILAT BEDELI` | amount collected at the door; empty or 0 when nothing is |
| V | `MAL BEDELLI` | `MAL BEDELLI` / `MAL BEDELLI DEGIL` (cash-on-delivery or not) |
| AA | `IADE DONUS TARIHI` | day it turned back, `-` when none |
| AB | `IADE TESLIM TARIHI` | day the return reached the sender, `-` when none |
| AE | `TESLIM TARIHI` | delivery day |
| AG | `GONDERI DURUM ACIKLAMA` | DHL's sentence — shown to the user |
| AH | `GONDERI KISA ACIKLAMA` | DHL's short word |
| AI | `GONDERI VERI KAYNAGI` | `SUBE.NET`, `SUBE.NET-TRENDYOL_MP` |

No phone column. Statuses seen (October, 1,800 rows): Teslim Edildi / Teslim 1,490 · Geri Geliyor / İade 220 (211 with
`IADE TESLIM TARIHI`, 9 still travelling back) · Alıcı Adresine Yönlendirildi / Kuryede 41 · Teslim Edilemedi / Devir 39 ·
Varış Birimine Ulaştı / Şubede 7 · Transfer Aşamasında / Yolda 3.

**Dry run against the test DB (read-only):** of 762 `IK-` rows, all 723 whose tracking number already sits on a web order
carry that order's ikas number; 19 more find their web order by ikas number only (no tracking number in the panel yet);
19 are ikas orders older than the panel. Of 379 non-ikas rows shipped after the WhatsApp panel went live (~2026-10-21),
160 find a WhatsApp order by exact name; across the month, name + city + amount picks exactly one order for 155 rows.
Amount misses seen: two orders in one parcel (1.500 + 1.500 = 3.000), bank-transfer orders DHL collected 1.500 on (what
Kalan tahsilat fixes), orders typed with total 0, 3.000 vs 3.100. City: `AFYON` vs `Afyonkarahisar`; one order's city
typed as "DHL".

## Behaviour

### Upload ("Kargolar" page)

1. The user picks the `.xls` (also accept `.xlsx`, should DHL change format). The file is checked to be DHL's report by
   its header row; anything else is refused with a plain message.
2. Every row is read. A row whose `GONDERI TARIHI` is on or before the cutoff is **not processed**; the summary says
   "N satır 3 Kasım ve öncesi gönderilmiş — işlenmedi". A file of only such rows changes nothing and says so.
3. Each remaining row is kept as the tenant's **parcel**, keyed by tracking number. A later upload carrying the same
   number updates that parcel (overlapping exports are the normal case, several a day).
4. Each parcel is tied (below), its data written to its order(s), and the summary shows: rows read · matched · waiting
   (unmatched) · skipped by the cutoff · time and who uploaded.

### Tying a parcel to its order

In this order, first hit wins:

1. **Already tied** (an earlier upload or a person tied it): update its order(s) from the new row.
2. **The same tracking number already on an order** (typed in "Kargo bilgisi" or written by ikas): that order.
3. **ikas parcel** (`REFERANS NO` = `IK-<store>-<n>-<k>`): the web order whose ikas order number is `<n>`. No name, city or
   amount check. If that order already holds a *different* tracking number, the parcel waits for a person.
4. **WhatsApp order, automatic**, only when **exactly one** order passes all of:
   - WhatsApp channel; **Open**, or Kargoda / Teslim edildi entered by hand with **no tracking number** (DHL is the
     only authority — its data replaces what was typed); never İptal or İade; holds no parcel;
     ordered on or before the parcel's `GONDERI TARIHI` and at most 60 days before it (a repeat customer's old,
     never-closed order must not catch her new parcel);
   - **name**: the same words as `ALICI ADI` after folding case and Turkish marks, order of words ignored;
   - **city**: the same province, DHL's spellings mapped to the panel's 81 provinces (`AFYON` = Afyonkarahisar);
   - **amount**: the order's expected door amount equals `KAPIDA TAHSILAT BEDELI` (empty = 0):
     Kapıda nakit / Kapıda kart → the order's `Total` (lines + shipping fee) · Havale/EFT → Kalan tahsilat ·
     Kredi kartı → 0 · no payment method or "Diğer" → never automatic.
5. Otherwise the parcel **waits**.

**One parcel per order.** An order holds at most one DHL parcel (every `IK-` reference in October ends `-1`). A second
parcel for an order that has one waits, with the note "#2822'nin zaten bir kargosu var"; if split shipments appear in
practice, revisit the model.

**A parcel on a cancelled order** (ikas cancelled it after the parcel was tied, or a person tied it by hand): the order
stays İptal, the DHL fields and sentence are written, and it shows in the existing **Çakışma** flag, red. Today that
flag covers only web orders whose ikas status disagrees (`TrackedOrder.InChannelConflict`); it gains "cancelled and
holds a DHL parcel", for both channels.

### The waiting list and suggestions

The Kargolar page lists the waiting parcels (name, city, amount, ship day, DHL's sentence, last 4 digits of the tracking
number), filterable by DHL status and ship day, newest first. Each card shows its best suggestion with what agrees —
name ✓ / ~ / ✗, city ✓ / ✗, amount ✓ / ✗ (both figures) — and **Eşleştir**. "Başka sipariş" opens a sheet with the ranked
suggestions, a search (number, name, phone) over all the tenant's orders, and multi-select: **one parcel may be tied to
several orders** (the customer's two orders sent in one box); the sheet shows the selected orders' sum against DHL's.

Suggestions rank orders without a DHL parcel, not cancelled, ordered on or before the ship day and at most 120 days
before it (`DhlSuggestions.WindowDays`, twice the automatic window): name similarity (all
words, a subset of words, a near spelling), city, amount, and a same-customer set of orders whose sum equals the amount.
A web order is suggested too (an ikas parcel whose order lacked a number, or a WhatsApp piece sent in a web order's box).

When a person ties a parcel whose amount differs, the sheet offers to set the order's Kalan tahsilat to DHL's figure
(off by default).

The mockups the owner saw: `unmatched-parcels-v2.html` (list + sheet, without "Bizim değil").

### What a tied parcel writes on its order(s)

| Export says | Order status | Parcel fields |
| --- | --- | --- |
| any row | at least **Kargoda** | carrier "DHL eCommerce", tracking number, shipped = `GONDERI TARIHI` |
| `Teslim Edildi` | **Teslim edildi** | delivered = `TESLIM TARIHI` |
| `Geri Geliyor` with `IADE TESLIM TARIHI` | **İade** | returned = `IADE TESLIM TARIHI` |
| `Geri Geliyor` without it | Kargoda | — |
| Yolda / Şubede / Kuryede / Teslim Edilemedi | Kargoda | — |

Always: **DHL's sentence** (`GONDERI DURUM ACIKLAMA`) and the day it was read are stored on the order and shown beside
its status, in the list and in the drawer, as "DHL: Teslim Edilemedi · 29 Eki". Each change of status or sentence is an
event in the order's history.

### The order list

The existing status filter splits **Kargoda** into DHL's steps — Yolda / Şubede · Kuryede · Teslim Edilemedi · Geri
Geliyor — so "who do I call today" is one filter, both channels. No new filter box (the panel stays small). Mockup:
`dhl-status-in-list.html` (its "DHL'de henüz yok" option is dropped: no order is shipped by hand).

### The guide on the Kargolar page

Every rule that decides whether a parcel ties itself goes into the page's guide (the shared `GuideDrawer`, a labelled
trigger such as "Eşleştirme nasıl çalışır?"), with its numbers: the cutoff day (read from the server, never a second
copy), WhatsApp orders that are open or were marked shipped/delivered by hand without a tracking number, name / city / amount and which amount each payment method means (Kalan tahsilat for
Havale/EFT), the 60-day window, one parcel per order, a two-order sum is only a suggestion, ikas parcels by ikas order
number, an already typed tracking number wins, DHL data locked and "Eşleşmeyi kaldır", Trendyol under the same rules.
A rule added or changed later changes the guide in the same commit.

### The switch

A tenant setting **"DHL Excel'i"** in the order-tracking settings, off by default, set by the tenant's owner. Off: no
Kargolar page or menu entry, its endpoints refuse, no DHL steps in the status filter, no Kalan tahsilat field. Eli Star
turns it on. Turning it off later hides the screens and keeps the data.

### Locks

- **Against ikas:** once the export wrote an order's parcel, the ikas sync no longer writes its parcel fields or a
  parcel-derived status. It keeps owning the rest of the order — customer, lines, prices, cancellation. This is
  narrower than "Güncellendi" (`MarkedUpdatedAt`), which hands the whole order over; tying a parcel must not set it.
- **Against hand edits:** the "Kargo bilgisi" dialog shows a DHL parcel read-only ("DHL'den geldi · 2 Kas 17:28
  yüklemesi") with one action, **Eşleşmeyi kaldır**: the parcel leaves the order(s), each goes back to where it stood
  before the parcel (today's "Kargo bilgisini kaldır" semantics), and the parcel returns to the waiting list. A web
  order's tracking number and link are cleared with the parcel; ikas writes them again only when ikas next changes that
  order.
- **Ikas cancel** still cancels a web order that has a DHL parcel (cancellation is not parcel data).

### Kalan tahsilat

On a WhatsApp order whose payment method is **Havale/EFT**: a money field "Kalan tahsilat", default 0, required, never
negative, never above the order's total. Hidden for every other method and not shown in the list. It holds at every
layer: form, validator, domain and a table `CHECK` (present exactly when the method is bank transfer); the migration
backfills existing bank-transfer orders with 0. A web order does not have it (ikas parcels match by number).

## Constraints

- Tenant isolation: the tenant comes from the claims; parcels and uploads are tenant rows (`ITenantEntity`, the
  `(TenantId, …)` key pairs). Module `OrderTracking`.
- Who: upload and tie — the same roles that record a shipment today (`AnyTenantRolePolicy` on the order-tracking
  group).
- The cutoff is configuration per environment (Production 2026-11-03; Development and Staging 2026-10-15), never a
  value the client sends.
- Mobile-first: the Kargolar page, the sheet and the filter work at 375 px.
- Never touch PROD's database while building or testing; migrations reach PROD only through `Manage-KuyumSmart.ps1`.
- Localization in all six files.

## Left to the builder

- Reading `.xls` in .NET (ClosedXML reads only `.xlsx`; ExcelDataReader reads both) — pick and justify the package.
- The parcel and upload entities, their columns and indexes; whether the raw row is kept; the event kinds (today 1–16).
- The name-similarity measure for suggestions, the DHL → province spelling map (from all 81 provinces, not only the
  ones seen), and the suggestion ranking weights.
- How an older export uploaded after a newer one is kept from moving a parcel backwards (e.g. never leave Teslim
  edildi / İade for an earlier state).
- Upload size limit and how long processing may take inline vs. as a job (a 1,800-row file is small).
- The "Kargolar" route. (Settled while planning: a "Kargolar" button in the order list's header, shown while the
  switch is on. Built since: the side menu has a Kargolar row too (Task 11b). The status filter stays a single select;
  DHL's steps are options grouped under Kargoda. "Eşleşmeyi kaldır" leaves a WhatsApp order Open and a web order at
  ikas's own status; its tracking number and link are cleared, and ikas writes them again only when ikas next changes
  that order.)

## Calls made in this document (not the owner's words)

- Automatic match only on exactly one candidate; a two-order sum is a suggestion, not automatic.
- One-tap "Eşleştir" on a waiting parcel only when its best suggestion agrees on the name; otherwise only "Başka
  sipariş" (203 of 404 best suggestions in the test run agreed on city and amount alone).
- A parcel a person untied is never tied again by a later upload, and the guide says so.
- Automatic candidates: WhatsApp orders that are Open, or Kargoda/Teslim edildi by hand with no tracking number,
  ordered within 60 days before the ship day. A tracking number
  already on an order wins over every other rule; a different one makes the parcel wait.
- One DHL parcel per order; a second one waits with a note.
- A parcel on a cancelled order keeps the order İptal and raises the existing Çakışma flag.
- Kalan tahsilat is hidden while the DHL switch is off.
- Kredi kartı → expected door amount 0; no method / "Diğer" → never automatic.
- `Geri Geliyor` without a return-received day keeps the order Kargoda.
- One parcel may tie to several orders; an order holds at most one DHL parcel.
- Two orders of one customer that fit a parcel alike (Monday's and Tuesday's, one amount) tie to neither by
  themselves and wait; their offers carry `Rivals`, and the list's one-tap Eşleştir is not offered for an offer that has a
  rival (the person picks through "Başka sipariş").
- A cancelled or returned order is never matched by name, city and amount (it can be picked by hand); the same tracking
  number or the ikas order number ties it all the same, because the parcel did leave — a cancelled one then shows the
  red Çakışma, which tells the tenant to stop it.
- A file mixing rows before and after the cutoff: the later rows are processed, the earlier ones skipped and counted.
- ikas's refund on a DHL-locked web order no longer changes its status (the parcel's status is DHL's); ikas's cancel
  still does.
