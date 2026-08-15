# KuyumSmart Design System

Data-dense, but it should feel like a high-end atelier, not a back-office CRUD app:

1. **A PrimeNG component before anything hand-built.**
2. **Gold is earned** — primary actions, brand marks, active states. Never decoration.
3. **Depth comes from shadow**, never from a coloured background.
4. **White space is the luxury.** Tables carry the density; let everything else breathe.

---

## PrimeNG first

**Every piece of UI starts as a PrimeNG component.** One we don't write is one we don't maintain —
colours, radius, focus ring, keyboard handling and dark mode track upstream for free. Search
`#primeng` first (105 components; assume one exists until the search says otherwise). **Cosmetic
differences never justify rejecting one** — radius and padding _are_ the design language.

**`pt` is the escape hatch, not the exit.** Classes passed through it merge with PrimeNG's own —
`[pt]="{ body: { class: 'min-h-0 flex-1' } }"` beside a plain `class` on the host.

**Hand-build only when the component genuinely doesn't fit, and comment why** — either nothing exists
for the job (page chrome, translucent surfaces), or `pt` would undo everything it contributes.

---

## Colour

Fifteen names cover the app, each a token carrying `light-dark()` — so they follow the colour scheme
themselves and **`dark:` never appears in a template**. Needing it means you reached for the wrong
name.

### Tier 1 — nine semantic names

| Intent                       | Class                                  |
| ---------------------------- | -------------------------------------- |
| Page background              | `bg-page`                              |
| Card / panel / sidebar       | `bg-content`                           |
| Hover or active surface      | `bg-emphasis`                          |
| Selected surface             | `bg-highlight`                         |
| Borders, dividers            | `border-surface`                       |
| Body text                    | `text-color`                           |
| Secondary text, placeholders | `text-muted-color`                     |
| Brand action                 | `bg-primary` + `text-primary-contrast` |
| Corner radius                | `rounded-border`                       |

Most come from `tailwindcss-primeui`; `bg-page` and `bg-content` are bridged in `styles.css` via
`@theme inline`.

`bg-emphasis` and `bg-highlight` are **pairs** — each sets a background _and_ the text colour on it,
so a `text-*` beside one has to out-specify it.

**One state class per element, never two competing.** A base `hover:bg-*` plus an active class that
must beat it is a coin toss — equal specificity, so the winner is whatever Tailwind emitted last.
Pick the whole set by state, the way `NAV_ROW_IDLE` / `NAV_ROW_ACTIVE` do.

### Tier 2 — six accent names

Brand gold and the five alert states, from the preset's `app.accent` block: `accent-primary`,
`accent-error`, `accent-warn`, `accent-info`, `accent-success`, `accent-help`.

They exist because **a number in the name means a fixed tone**: `amber-800` on `bg-emphasis` is
6.47:1 light but 2.10:1 dark, and `amber-400` is the reverse. The stops are picked once per scheme in
`kuyum-preset.ts` and `core/constants/alert-severity.constants.ts` — never in a feature template.
Same reason gold buttons carry near-black labels (`amber-950` as `primary.contrastColor`): white on
gold is 2.15:1. Don't "fix" it.

`surface-0 … surface-950` is the neutral ramp, and **only `surface-0` is fixed** (`#ffffff` in both
schemes). Every other stop swaps ramp with the scheme — light takes slate, dark takes zinc, so
`surface-900` measures `rgb(15,23,42)` light and `rgb(24,24,27)` dark. That is what you want for a
neutral surface: it stays dark (or light) in both, and picks up each scheme's own cast.

Use a number only where a semantic name doesn't fit — a translucent scrim under white text on top of a
photo, say — and comment it. If a surface must be **byte-identical** in both schemes, `surface-N` is
the wrong tool and `surface-0` is the only stop that qualifies; there is no neutral equivalent of
`stamp-{name}` yet, so add one to the preset rather than reaching for a raw `bg-slate-900`.

### Tinted panels — never a bare opacity suffix

**A tinted panel (alert box, dashboard card, table-row state, a hand-rolled badge) is
`bg-accent-{name}-surface` + `border-accent-{name}-surface-edge`, never `bg-accent-warn/10`.**

```html
<div class="bg-accent-warn-surface border border-accent-warn-surface-edge text-accent-warn">…</div>
```

`accentSurface` / `accentSurfaceEdge` in `kuyum-preset.ts` are the precomputed pair for each of the
six accents — light and dark **do not use the same opacity**, so a single `/NN` picked at the call
site is wrong by construction in at least one scheme. Verified against PrimeNG's own Message
component, which does exactly this split: light mode takes the palette's already-pale `.50` stop at
near-full opacity (never actually translucent), dark mode mixes the `.400` stop down to 16%. Twenty
call sites had each guessed their own fraction (`/4`, `/5`, `/10`, `/15`, `/30`, `/40`) before this
existed — that inconsistency, not opacity itself, was the bug.

A graphic marker with its own white label (a "SOLD" stamp over a product photo) is a different need —
solid, and the same in both schemes, like the WhatsApp brand mark. That's `bg-stamp-{name}` (`app.stamp`
in the preset), not `accentSurface`: a stamp is not a themed surface.

Six more hues with no severity meaning — for things that must look different from each other, not
"good/bad" (category chips, store tags) — are `category-{name}` /
`category-{name}-surface` / `category-{name}-surface-edge` (`teal`, `cyan`, `indigo`, `pink`,
`fuchsia`, `lime`), kept out of `accent` on purpose: mixing "this state is bad" red with "this is
just category #3" red would make every alert in the app suspect.

Opacity at the call site is still fine where there is no fixed set of colours to precompute against —
`stat-card.ts`'s `--accent` takes a **caller-chosen palette** (any of PrimeNG's ~22), so `bg-(--accent)/8`
is the one documented, consistent rule for every colour that component can receive, not a per-site
guess. That is the bar for a bare opacity suffix to survive review: one rule, applied everywhere the
pattern repeats, not picked fresh per call site.

---

## Type

**Outfit** everywhere (`font-sans`). Page titles `text-xl sm:text-2xl font-semibold`, body and table
cells `text-sm`, captions `text-xs`.

**Root 16px, body 14px** — deliberately different. PrimeNG and Tailwind size in `rem` against the
root, so moving it rescales the whole library, hit areas and border widths included; the 14px sits on
`body`, reaching unclassed text only.

Dense screens use the component's own `size="small"`. **Never rescale globally** — not the root, not
`--spacing`.

---

## Components

**Buttons are the `pButton` directive on a native `<button>`**, with the icon and label as _content_,
not inputs: `<button pButton severity="danger"><i class="pi pi-trash"></i>{{ t('common.delete') }}</button>`.
A busy button is `[disabled]` with its icon swapped for `pi pi-spin pi-spinner`.

**Never `[loading]`.** On the directive it is deprecated — _"Manage loading state with native
`disabled` and a child spinner; this input will be removed"_ — and it only adds the classes
`p-button-loading p-disabled`. `p-disabled` is `pointer-events: none`, which stops the mouse and
nothing else: the button keeps `disabled === false`, so it stays focusable, carries no
`aria-disabled`, and **Enter or Space still fires it**. Measured in the app: a focused
`p-disabled` button took two clicks from one Enter and one Space. It had grown to 23 call sites,
seven of which had no `[disabled]` at all and were double-submittable from the keyboard.

- **`<app-alert-body>`** — the accent line, icon, title and message of alert and confirm dialogs.
- **`<app-flag-select>`** — any picker whose options carry a flag (language, display currency). Bind
  `value` to `pending ?? theSavedValue`, never the saved value alone; its class doc says why.
- **`<app-user-name>`** — a person's name anywhere it is *reported* rather than acted on: audit
  columns, participant tags, the seller ranking, the user-filter dropdowns. Renders the name plus a
  muted `pi-trash` icon and a "Deleted user" tooltip once the account is gone. Never write
  `{{ x.createdByFullName || '—' }}` by hand; the dash is this component's `fallback`.
  Three states, and the third is the one that gets written wrong: a live name, a deleted name, and an
  ID that resolved to nothing. The last renders the fallback with **no** icon — a trash can with
  nothing beside it names nobody. It degrades to plain text when `deleted` is false, so it is safe on
  a shared row shape where only one dimension can carry a user.
  For `p-tag` project it as content (`[value]` is a string); for `p-select` / `p-autocomplete` put it
  in an `<ng-template #item>`.
- **`<app-summary-card>`** — the dashboard metric tile. **It prints its own unit**: `valueKind:
  'weight'` appends `common.gramUnit`, so no caller composes "1.149,74 gr" by hand and no two screens
  spell the unit differently. A `count` gets no suffix — the card's title already says what is being
  counted, and "151 adet satılan" reads as a stutter where "1.149,74 gr" reads as a measurement.
  **Three kinds, and `valueKind` picks precision as well as unit**: `count` is whole ("1.477", never
  "1.477,00"), `rate` allows two decimals, `weight` is grams at two. Anything divided by a window is
  a `rate` — `1.0-0` printed 0.67 pieces a day as a flat "1". Do not widen `count` to cover a rate:
  tried, and it re-precisioned an unrounded server average two cards away from a table printing the
  same quantity whole.
  A figure whose unit is not on screen is read in whatever unit the reader expects; on this dashboard
  a Turkish reader hears "en çok satan" and expects pieces, which is an order of magnitude away from
  the grams the card is actually showing.
  A metric tile carries **one** figure. `<app-sparkline>` — a bare trend line drawn across the foot
  of the card — was tried here and removed: a line with no axis and no scale cannot be read, only
  glanced at, and the glance it bought was not worth the width it took from the number. A trend that
  is worth showing is worth an axis, which is a `ChartCard`.
  **The title owns a full-width line of its own**, with the figure, badge and icon on the line below
  it. A title beside the icon has two thirds of the card to wrap in while the icon holds the rest
  empty, and these titles carry qualifiers — "Satılan has altın (Bu hafta)".
  **`badge` and `subtitle` both render, badge first.** They answer different questions — which way it
  moved, and over what it was measured — and a card reporting a rate needs both. They were an
  `@if`/`@else if` for as long as no card set both, and the day one did it lost its window caption
  silently: no error, no gap, just a figure that no longer said what it was measured over.
  **A figure derived by division states its window in that caption**, always. "Günlük hız 123 gr"
  two cards away from "Satılan has altın (Bugün) 0 gr" is read as a contradiction until the caption
  says the first came out of thirty days.
- **`[appCardGrid]="tiles.length"`** (`features/dashboard/card-grid.ts`) — the layout for **any row
  of metric tiles**. One line where they fit, an even split where they don't, and never one tile
  alone on a second line. Pass the count; the directive picks the column count per breakpoint. Do not
  hand-roll `grid-cols-3` or `flex-wrap` + `flex-1` here — both were tried and both produced the
  straggler, because every one of these rows drops tiles the tenant has no data for.
- **`<app-chart-card>`** — every chart in the app. **A chart fits its card; it does not scroll.** On a
  phone the card handles density itself: past 14 x positions the axis prints seven labels instead of
  all of them, and a line or area chart past six points stops printing its values (a floating label
  is ~55px against 307px of plot, and unlike a bar's it is anchored to nothing). Bars keep theirs.
  The one exception is a grid read cell by cell — set `minPointWidth` and the plot keeps that width
  and swipes sideways inside the card, which is what the sales calendar's 53 × 7 does and what
  GitHub's contribution graph does with the same shape. Do not add an `overflow-x-auto` of your own
  around a chart: a scroll container sizes its child against a width its own scrollbar then takes
  back, and ApexCharts measures its host exactly once — every card grew a permanent pair of
  scrollbars with nothing to scroll.
- **Colour marks what needs doing, not what differs.** A red or amber cell has to survive the
  reader's next question — "so what do I change?" — and a table that paints every below-average row
  amber teaches them to stop asking. The dashboard's ranking table is the worked example: it colours
  a stock share only after `stockAction` weighs it against how fast the row turns over, so a
  category held in depth *because* it sells fast comes out neutral while one nobody is buying comes
  out amber. Where a state is real but no action follows, use the muted tone and let the number
  speak. `accent-*` for a state that calls for something, `category-*` for one tile among many, and
  neither for a fact.
- **A verdict column names the state; the panel behind it lists the ways out.** The ranking table's
  `Durum` reads `Talep fazlası` / `Dengeli` / `Stok fazlası`, not `Stok artır` / `Alımı kıs`. Two
  reasons, both learned the hard way. An imperative and a diagnosis in one column do not read as one
  scale — `Stok artır` beside `Fazla stok` is a command beside a noun. And the remedy is rarely
  something the figures know: a line holding more of the case than its sales justify comes level by
  selling faster — price, display, a campaign — exactly as well as by buying less, and the dashboard
  sees none of those levers. State the imbalance in the cell, name both directions in the panel, and
  leave the choice with the reader.
- **An explanation panel quotes only figures that are in the row, and only claims they support.**
  Same table: figures under the column names the reader just looked at, then a reading of them, then
  one line of what to do. Never a cause. This panel once explained a slow-but-outselling row as
  "normal for heavy, expensive stock" — invented, and wrong: the row that triggered it averages 5 g
  a piece and is the cheapest line in the shop. Weight and price were not on screen and could not be
  inferred. Split the reading into one sentence per measurement, too, so a phrase that turns out to
  be false can only ever reach the one clause it belongs to.
- **A summary earns the top of a page only if it is specific, ranked, bounded and linked.** The
  dashboard's `TodoStrip` is the worked example, and it exists because the banner it replaced failed
  three of the four: "4 kategoride stok azalıyor" named no category, ranked nothing, and sat two
  screens above the table listing exactly those four. Name the row, order it by when it will hurt,
  group it by whether it carries a deadline, and make each line land on the card that explains it.
  Drop any one and you have a banner again — which is why that one got moved off the top of the page
  rather than fixed in place.
  - **One currency, or the summary contradicts the page.** Rank on a single measure that every item
    can be expressed in — months, here — and read it through the *same function* the detail card
    renders from. Mixing a scale-free measure (share of the case) with an absolute one (months of
    cover) is what let Bilezik read "balanced" in one card and "critical" in another.
  - **Say what was left out.** A silently truncated list reads as "that's everything" — which is
    why, once the card could collapse, the cap went rather than the disclosure: a glance costs one
    line at any length, so nothing was left for a cap to protect.
  - **Test the rule on your quietest tenant, not your busiest.** A threshold tuned on a shop with
    1,477 products and 1,574 sales silently inverts on one with 16 and 3: proportions that read as
    "a big pile" and "a long window" there are one item and a fortnight here. The `stalled` rule
    shipped two guards that both passed on that shop and declared all seven of its categories dead.
    What fixed it was asking whether a sale had ever been *likely* — expected count from the
    category's share of the case against everything sold — which self-calibrates on shop size,
    volume and window at once, and replaced both guards with one.
  - **Collapse it by default and put the count in the header.** The answer to "is there anything" is
    a number; the answer to "which ones" is a click. `p-panel` with `toggler="header"` gives the
    whole bar as the hit target. Three traps, all measured: a `#header` template renders *in addition
    to* the `header` string, so use one or the other and never both; `#headericons` renders *inside*
    the 36px toggle button, so a count put there is crammed against the chevron and belongs beside
    the title instead; and the toggle button's accessible name comes from
    `pt.pcToggleButton.root['aria-label']` — `toggleButtonProps: { ariaLabel }`, which PrimeNG's own
    accessibility page shows, does not compile in v22.
- **In-page jumps are a button and `scrollIntoView`, never `href="#id"`.** The fragment goes through
  the router, `withViewTransitions` re-renders on the way, and a target inside an `@if` is torn down
  while the browser is still looking for it — the URL gains a fragment and the page does not move.
  Give the target `scroll-mt-*` so the heading is not flush against the viewport edge, and honour
  `prefers-reduced-motion` when picking the behaviour.
- **`alert-dot`** (named utility in `styles.css`) — the "something is waiting for you" dot. Size and
  shape only; pair it with an `accent-*` background and your own positioning.
- **Overlays append to the body globally** (`overlayAppendTo`) — don't repeat `appendTo="body"`.

### Dialogs

**`<app-dialog>` is the only place `p-dialog` appears.** `<app-alert-dialog>` — the centred panel the
global message and confirm dialogs are made of — is a _layout_ on top of it, not a second dialog: it
passes `headerless` and owns the panel's inside, while everything about being a dialog stays in one
file. A `<p-dialog>` anywhere else is a bug, and it is how the last drift happened: PrimeNG defaults
`draggable` and `resizable` to **true** and `modal` to **false**, so a raw dialog has to opt out of
three things before it behaves, nothing errors when one is forgotten, and 5 of 23 dialogs had ended
up draggable and 11 resizable, none of them on purpose.

`AppDialog` fixes those, wires Back, and guards Escape. What a caller still chooses:

| Input                                                                          | Meaning                                                                                      |
| ------------------------------------------------------------------------------ | -------------------------------------------------------------------------------------------- |
| `title` · `subtitle` · `icon` · `editMode`                                     | the header — always `DialogHeader`, never PrimeNG's plain title bar                          |
| `width`                                                                        | a Tailwind `max-w-*` token, over the `w-full` the wrapper always applies                     |
| `busy`                                                                         | an operation is in flight — locks all four exits (X, Escape, Back, Cancel) until it finishes |
| `autofocus`                                                                    | `false` only where a keystroke is not typing (the transfer dialog reads a scanner)           |
| `submitFor` + `submitLabel` (`submitIcon`, `submitSeverity`, `submitDisabled`) | renders the standard Cancel + Submit footer for a form dialog                                |

**A form dialog does not write a footer.** Give `submitFor` the `<form>`'s `id` and `AppDialog`
renders the pair: Cancel, and a `type="submit"` button that `form=` associates back across PrimeNG's
content/footer boundary. The submit disables while `busy` and its icon swaps to a spinner — the
idiom that had been copied out sixteen times, already drifting (`[outlined]` vs
`variant="outlined"`, the wrapper `div` present in five of six).

`form=` is also what makes **Enter submit**. Five of the hand-written footers put the button
outside the `<form>` with `(click)="onSubmit()"` and no association, and a form with several fields
and no submit button inside it has no default button at all — measured: 0 submit events from Enter
in that shape, 1 in this one. Typing the last field and pressing Enter simply did nothing.

**Every dialog closes four ways, and `busy` locks all four.** The X, Escape, Back and the footer's
Cancel — idle they all work, in flight none of them do. There is no "this one cannot be dismissed"
input: ten of twenty-one dialogs used to set one with no rule saying which, and it bought nothing,
since the backdrop closes nothing anyway. It only removed the X and Escape, two deliberate gestures,
while Cancel stayed — and combined with `busy` it left no exit at all.

Locking all four is what stops a **duplicate**. A create closed before its response lands tells the
user nothing about whether it worked, and the obvious next move is to fill the form in again. Closing
would not even cancel the write: commands are `lastValueFrom` on `HttpClient` with no
`takeUntilDestroyed`, so the request outlives the dialog either way. (The lock narrows the window; it
does not close it — a page refresh mid-request still duplicates. Only server-side idempotency would.)

**The lock is safe only because every request ends.** `REQUEST_TIMEOUT_MS` (120s of silence, reset by
each emission so uploads reporting progress are never cut off) fails a stalled request as a status-0
`HttpErrorResponse`, which reports like any other failure. Verified end to end by choking the network
mid-save: X gone and both buttons locked, Escape and Back refused, then at the ceiling the error
surfaced and the dialog unlocked itself.

**That ceiling is measured, and the first attempt at it was wrong.** 30s was picked by convention,
which put it *underneath* a routine save: creating a product with the maximum five images (4.6 MB
each) takes **25–28s over loopback**, and every second of it is silent — the body has already
arrived, so upload progress cannot reset the clock while the server writes to S3. Neither IIS nor
Kestrel caps handler time (*"ASP.NET Core servers don't do this by default"*), and browsers ship no
default either, so this interceptor is the only timeout in the whole system. Re-measure before
changing the number.

**`busy` means in flight, and nothing else.** A validity or quota guard belongs in `submitDisabled`,
which reaches only the submit. Sharing one flag is what trapped the product form: its
`isFormDisabled` folded the plan's product-limit check in with saving and disabled **both** buttons,
so a tenant at its limit opened "New Product" with no way out but a page reload. Reproduced by
pinning the usage response to `productCount === productLimit`, and confirmed fixed.

Anything that is not that shape — a lone Close, a checkbox beside it, an action that is not a form
submit — supplies `<ng-template #dialogFooter>` instead. Not `#footer`, which a `p-table` in the body
would claim first.

**Width is a `max-w-*` token, never a pixel width** — a fixed pixel width is wider than a phone.
`w-full` under it is what makes the panel fill a 360px screen and stop growing at the cap.

**No dialog ever reaches the edge of the screen.** `.p-dialog-mask` carries `padding-inline: 1rem`
in `styles.css`, so every dialog keeps a 16px gutter no matter what width it asks for.

The gutter is on the mask rather than a `max-width` on the dialog on purpose. A global `max-width`
has to outrank each dialog's own `max-w-*` to apply at all, and then it _replaces_ that value
instead of capping it — measured: a `max-w-lg` dialog grew from 512px to 736px at a 768px viewport.
Padding the flex container leaves every dialog's own sizing intact and just gives it less room.

### Error & empty states

A fixed standard — never invent an alternative.

**Error:** `<p-message severity="error" class="w-full">{{ t('page.loadError') }}</p-message>`

```html
<!-- Empty -->
<div class="flex flex-col items-center justify-center py-12 gap-3">
  <i class="pi pi-inbox text-5xl text-muted-color"></i>
  <p class="text-muted-color font-medium text-sm">{{ t('page.empty') }}</p>
</div>
```

---

## Never do

| ❌                                              | ✅                                         |
| ----------------------------------------------- | ------------------------------------------ |
| A hand-built div where a PrimeNG component fits | the component                              |
| `bg-white`, `bg-slate-50`, `text-slate-800`     | a Tier 1 name                              |
| `bg-surface-0`, `text-surface-500`              | `bg-content`, `text-muted-color`           |
| `dark:` anywhere                                | the name alone — both tiers already flip   |
| `text-amber-700`, `bg-orange-50` in a template  | an `accent-*` name                         |
| `#hex` / `rgba()` in a template or component    | a built-in palette or `color-mix()`        |
| Raw palette colours on a button                 | the `severity` prop                        |
| A destructive action fired without confirmation | `severity="danger"` behind a confirm       |
| `[loading]` on a `pButton`                      | `[disabled]` + a `pi-spin pi-spinner` icon |
| `bg-accent-warn/10` (a guessed fraction)        | `bg-accent-warn-surface`                   |

Motion is restrained: 200–300ms for layout, 400ms+ only for deliberate moments like modals. Colour
alone never carries meaning — pair it with text or an icon.

Touch targets are **24×24 px** (WCAG 2.2 AA); PrimeNG's `small` icon button is 28px, so dense UI
needs nothing special. Never an invisible hit-area expander — its overlap fires the wrong button.
Crowding is the real defect: add gap when a row is tight, and give a destructive action extra room.

---

## Dark mode

**On, app-wide**, off one class: `ThemeManager` puts `.dark` on `<html>`, PrimeNG's
`darkModeSelector` turns that into `color-scheme: dark`, and every token is a native `light-dark()`
that reads it — components, all fifteen names and native form controls flip together.

The preference is `light | dark | system` in `localStorage` (`ks-theme`), defaulting to `system` and
tracking OS changes live. The control sits in the user menu; the kiosk carries its own, being outside
the app shell.

**No exceptions:** `dark:` appears in no template. For a one-off scheme-aware dimming (not a tinted
panel — that's `accent-*-surface`, above), take a token at an opacity — `text-(--p-text-color)/10` —
never a `black/10 dark:white/10` pair.
