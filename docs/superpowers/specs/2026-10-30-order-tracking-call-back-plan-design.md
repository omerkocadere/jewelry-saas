# Order tracking: the call-back is one plan, the calls are a log

**Status:** built 2026-10-30, on the owner's word to decide by best practice and implement ("brainstorming yap, ona göre
implemente et"); no separate reviewer round. **Panel:** Sipariş Takip (`docs/order-tracking/ORDER-TRACKING.md`, which holds the
rules that outlive this design).

## Intent

The tenant's staff call customers about their orders and often say "I'll call you again on the 30th". Two things
must then be true, and today neither is:

1. On the 30th they can **see** which orders are to be called — in the list, filtered ("Aranacaklar"), soonest first —
   and once they have called, the order is gone from it.
2. Inside an order they can read **what was said and when** on every call, without typing a day on every call.

Today every call record carries its own call-back day and the latest call decides the order's. The drawer prints
every old day in blue as if it were still to come, so staff cannot tell which one counts, what was cancelled and what
was done; and a day can only be changed by logging another call. This design replaces that shape; it does not patch it.

## What the owner decided (their words, in substance)

- Write it properly, from the base, wherever the old shape is in the way. No patches.
- An order has **one** call-back day, or none. It is updated in place; only that one is updated.
- A call to be made on the 30th is **seen** in the list and **filterable**; after the call it need not be seen.
- Opening an order shows the calls made. Staff must not have to type a day on every call.
- When the order already has a call-back day, the call window's pre-selected choice is **"Aynı kalsın"** (the day
  stays, only a note is added).

## Vocabulary

- **Tekrar arama** — the plan: one optional day on the order (`TrackedOrder.CallBackOn`).
- **Arama kaydı** — one call the tenant made: when, who, what was said (`TrackedOrderCall`). History only.

## Behaviour

**The plan's life.** None → *set* (a day, today or later, in the tenant's day — Europe/Istanbul) → *changed* (another day,
in place) → *closed* (called, done) or *cancelled* ("Kaldır"). Exactly one day at a time.

**"+ Arama kaydı" window.** A note, then "Sonrası":

| Order has a day? | Choices | Pre-selected |
| --- | --- | --- |
| No | "Aradım, iş bitti" · "Tekrar ara: [gün] + Yarın / 3 gün / 7 gün" | "Aradım, iş bitti" |
| Yes | "Aradım, iş bitti" (closes the day) · "Aynı kalsın: {day}" (note only) · "Başka güne al: [gün] + presets" | "Aynı kalsın" |

"Aradım, iş bitti" needs no day and no note. A call must either say something or change the plan, so "Aynı kalsın"
with no note is refused. Two calls = two log rows, each with its own note.

**The drawer's call section**, top to bottom: the plan ("Tekrar arama: 30.10.2026 · yarın  [Değiştir] [Kaldır]", or
"Yok  [+ Gün koy]" — the day lit when due, as in the list), then "Müşteri aramaları" (newest first: time · who · note,
**no days**), then the timeline ("Sipariş geçmişi"). Değiştir / + Gün koy set the day **without logging a call**.

**Timeline.** The plan's changes are steps: "Tekrar arama {day} için ayarlandı" (set or changed — the detail is the new
day) and "Tekrar arama kaldırıldı". A call is the existing "Müşteri arandı: {note}". Closing the plan by a call
writes no extra step.

**List, filter, sort, Excel.** One filter, `CallBack`: `Any` ("Aranacaklar" — every order holding a day) or `Due` (the day
has come, today or gone, on the tenant's day). The row carries the day and `CallBackInDays` (0 today, negative overdue —
counted by the server on the tenant's day, replacing the old `CallBackDue` flag): red once overdue ("2 gün gecikti"), blue
today, quiet while ahead ("yarın", "3 gün sonra"). Over the list sits a line like the possible duplicates': "N arama günü
geldi", the due ones over the whole tenant; pressed it shows only them and stays pressed (with a ✕) until pressed again. It
is counted again on arrivals and changes, when the tab is looked at again, and at the tenant's midnight. With either form
on and no column clicked the list and its Excel run soonest first (`callBackOn asc`). The desk table cannot cancel a
header's sort (PrimeNG 22 has no `removableSort`); the phone has no sort.

> **Amended the same day:** the filter became one "Arama" dropdown, `CallFilter` (was `CallBackFilter`), with one more
> choice, `Called`; the line over the list stays as its shortcut to `Due`. The plan also took an optional note
> (`CallBackNote`), written with the day in the drawer's day box and gone with it. `docs/order-tracking/ORDER-TRACKING.md`
> holds the rules as built.

## Data and API

- `TrackedOrderCall.CallBackOn` is **dropped** (migration). Nothing but the drawer's log reads it; the list, filter,
  sort, report and Excel read the order's own field. The step loses the per-call days of past calls from the screen;
  nothing is backfilled into the timeline. *(My call — the migration is a data-losing step and must be flagged as one.)*
- Domain: `TrackedOrder.RecordCall(note, after, day)` (after ∈ close / keep / set), `SetCallBack(day, now)`,
  `CancelCallBack(now)` — each records its timeline step; one that changes nothing records nothing.
- Endpoints, all `AnyTenantRolePolicy` like the calls today, tenant-scoped commands: `POST orders/{id}/calls` (note,
  after, day when set), `PUT orders/{id}/call-back` (day), `DELETE orders/{id}/call-back`. Validators are authoritative:
  day not in the past, day present when "set", note ≤ 1000.
- Detail DTO: the plan comes from `Order.CallBackOn` / `Order.CallBackDue`; `TrackedOrderCallDto` loses `CallBackOn`.
- New timeline kinds: `CallBackSet` (detail: the day as `yyyy-MM-dd`), `CallBackCancelled` (not stored as a conversion: the
  column is an int). The call window sends `after` ∈ `Done` / `Keep` / `Set` (`CallBackChoice`) with the day only for `Set`;
  "Aynı kalsın" with no day on the order closes nothing and changes nothing.
- i18n: frontend `tr-TR`/`en-US`/`de-DE` and backend `AppTranslations.{tr,en,de}.json` for the new validation errors.
- Docs: `ORDER-TRACKING.md` (the plan/log rule; replaces the lines that say a call decides the day), and a one-line
  correction note in `docs/superpowers/specs/2026-10-22-order-tracking-round-2-design.md` §G7.

## Goals / non-goals / anti-goals

- **Goals:** one unambiguous plan per order; nothing in the drawer that looks live and is not; no day typed on a call
  that does not change the plan; works at 375 px with one hand (primary action reachable).
- **Non-goals:** several call-backs per order; reminders or notifications; editing a logged call (deleting one is built —
  `ORDER-TRACKING.md`); sorting
  controls for the phone list; closing or hiding the plan when an order is shipped, delivered, returned or cancelled
  (it behaves as today); a call-back "time of day".
- **Anti-goals (failure even if it works):** a call-back silently lost because the pre-selected choice closed it; any
  old day shown in blue that is not the order's current one; a day typed twice for one decision.

## Constraints

Repo rules apply (`.claude/CLAUDE.md`, `backend.md`, `frontend.md`): tenant isolation unchanged (the order is read
through the tenant-filtered context); regenerate the Orval client, never edit `core/api/`; verify at 375×667; PROD gets
the migration only through `Manage-KuyumSmart.ps1` choice 4/6; no legacy shims — the old call body (note + day) is
replaced, not kept beside the new one.

## Replaces work in the tree (uncommitted)

Discard: `TrackedOrder.CallBackStates()`, the `CallBackState` enum, `TrackedOrderCallDto.CallBackState`, their test,
the `orderTracking.call.cancelled` key and the drawer's state labels. Keep and build on: the filter rename
(`WithCallBack`), the row's day, the default sort and its tests, `CancelCallBack`, the "Tekrar aramayı kaldır"
button's endpoint (`DELETE …/call-back`), the `CallBackCancelled` event.

## Left to the builder

Enum member names and numbers; exact Turkish/English/German wording beyond the labels above; Değiştir as a popover or
a dialog; whether "Aynı kalsın" sent with no day on the order is a 400 or treated as "iş bitti"; the migration's name.

## My calls, to check while reading

1. Drop the per-call day column; no backfill. 2. "Aradım, iş bitti" needs no note. 3. A call must say something or
change the plan. 4. Orders that are shipped/closed keep their plan as today. 5. No time of day, no reminders.
