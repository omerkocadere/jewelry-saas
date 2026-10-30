# KuyumSmart Design System

## PrimeNG first

Search `#primeng` before writing markup — assume a component exists. Cosmetic differences never justify
rejecting one. `pt` is the escape hatch and merges with PrimeNG's own classes:
`[pt]="{ body: { class: 'min-h-0 flex-1' } }"`. Hand-build only when nothing fits, and comment why.

Overlays append to body globally (`overlayAppendTo`) — don't repeat `appendTo="body"`.

## Colour

Every colour is a token carrying `light-dark()`. **`dark:` never appears in a template** — needing it
means the wrong name.

| Intent                       | Class                                  |
| ---------------------------- | -------------------------------------- |
| Page background              | `bg-page`                              |
| Card / panel / sidebar       | `bg-content`                           |
| Hover or active surface      | `bg-emphasis`                          |
| Selected surface             | `bg-highlight`                         |
| Borders, dividers            | `border-surface` · `divide-surface`    |
| Body text                    | `text-color`                           |
| Secondary text, placeholders | `text-muted-color`                     |
| Brand action                 | `bg-primary` + `text-primary-contrast` |
| Corner radius                | `rounded-border`                       |

- **`accent-{primary|error|warn|info|success|help}`** — a state that calls for action.
- **`category-{teal|cyan|indigo|pink|fuchsia|lime}`** — one of many, no severity meaning.
- **A row's actions cell: `info` for the edit pencil, `danger` for the destructive one.** Both are
  `text` icon-only buttons; the pair reads as "change this" and "remove this", and a third colour in
  the cell means a third kind of thing. The pencil had drifted across `info` and `secondary` about
  evenly — eight one way, seven the other — which is the only reason it is written down. **A row that
  opens something needs no "view" column, but it does need a real control.** The pointer may click
  anywhere on the row (`cursor-pointer` + `(click)` on the `tr`); the keyboard and the screen reader get
  a `<button type="button">` in the first cell — or a link, where the row opens a route — wrapping that
  cell's own text plus an `sr-only` `common.viewDetails`, with `$event.stopPropagation()` on its click
  so the row does not open it twice. Never `tabindex="0"` + Enter on the `tr`: a focusable row has no
  role or name to announce and Space does nothing (WCAG 4.1.2). Never `role="button"` on it either — that
  takes the row out of the table a screen reader walks. `transfers/transfer-list` is the reference, and
  every other action in the row still wants `$event.stopPropagation()` or editing also opens.
- **`tender-{gold|silver|cash|card|transfer}`** — what a POS line is made of, never how it is going.
  Its green and blue are deliberately not `accent-success` / `accent-info`; a banknote is not a success.
  It is the only thing separating "Gram Altın" from "Gram Gümüş", which share a glyph on purpose.
- **`stamp-{name}`** — a solid marker with its own white label ("SOLD" over a photo), same in both schemes.
- **Tinted panel** = `bg-accent-{name}-surface` + `border-accent-{name}-surface-edge`. Never
  `bg-accent-warn/10` — light and dark don't use the same opacity, so a call-site fraction is wrong in one
  scheme.
- **A `p-card` brings its own edge — never hand-roll a `border` onto one.** Aura gives `.p-card` no
  border property at all and separates it from the page with a black drop shadow, which is nothing on
  our near-black dark ground (page #09090b vs card #18181b is 1.13:1). `kuyum-preset.ts` →
  `components.card` rides a 1px `{content.border.color}` ring on the shadow instead: an edge in both
  schemes, the same tone as every `border-surface` divider, at no layout cost. A card that wants a
  heavier border of its own (`credit-packages`) opts out with `shadow-none` rather than stack two edges.
- **Never a numbered stop** (`amber-800`, `surface-500`) for a themed colour — a fixed tone can't pass
  contrast in both schemes. Stops are picked once in `kuyum-preset.ts` and `alert-severity.constants.ts`.
- **A class name is always whole, never a fragment to assemble.** Tailwind's scanner extracts literal
  strings from source, so `'text-' + tone + '-500'` generates nothing — and fails in the production
  stylesheet, not the dev server. Map state to complete names.
- **A colour utility that doesn't exist yet is bridged in `styles.css` → `@theme inline`, never reached
  with a raw `var()` at the call site.** PrimeNG's own utilities (`border-surface`, `text-muted-color`)
  are hardcoded declarations, not theme colours; their `bg-*`/`divide-*`/`ring-*` siblings exist only
  once bridged, and asking for an unbridged one silently paints `currentColor`.
- **Gallery is the one PrimeNG component Aura does not theme per scheme** — its tokens carry no
  colour-scheme split and point straight at `{surface.950}` / `{surface.800}`, which are near-black in
  *both* schemes (the surface ramp isn't inverted; scheme-following components reach it through
  `{content.background}` instead). `kuyum-preset.ts` → `components.gallery` is what puts it back on
  `light-dark()`. Don't delete that block assuming the preset handles it — it doesn't.
- `bg-emphasis` / `bg-highlight` set background **and** text, so a `text-*` beside one must out-specify it.
- One state class per element — a `hover:bg-*` plus a competing active class is a coin toss at equal
  specificity. Pick the whole set by state (`NAV_ROW_IDLE` / `NAV_ROW_ACTIVE`).

## Type

**Outfit** (`font-sans`). Titles `text-xl sm:text-2xl font-semibold` · body, cells and captions
`text-sm`. Dense screens use the component's `size="small"`.

**Kasa Hareketleri's desk table is the deliberate exception — the default size, not `small`.** Its
leading cells (when, who, which transaction, its kind) merge into a block spanning every leg of one
transaction (`rowspan`), so a block with three or four lines already stacks several rows of text; `small`'s tighter padding crowds that stack rather
than reading as dense.

**`text-sm` is the floor for anything read.** `text-xs` is for icon glyphs only — a `pi` sitting one
step under its own line. Body is 14px, so a caption at `text-xs` reads below the page's own baseline.

**Never `text-xs sm:text-sm`.** It looks like "compact on small screens" and does the opposite of
what it promises: the smallest type lands on the smallest screen, held at arm's length in a tenant.
Sizes that move with the viewport move **up** (`text-sm sm:text-base`), never down.

**Never rescale globally** — not the root, not `--spacing`. Root is 16px and body 14px deliberately:
PrimeNG and Tailwind size in `rem` against the root, so moving it rescales hit areas and borders too.

## Components

```html
<button pButton severity="danger"><i class="pi pi-trash"></i>{{ t('common.delete') }}</button>
```

Busy = `[disabled]` + the button's own icon turning into the spinner:
`<i [class]="saving() ? 'pi pi-spin pi-spinner' : 'pi pi-check'">` — one element, never an `@if` that
adds a second. **Never `[loading]`** — on `pButton` it only adds `p-disabled` (`pointer-events: none`),
so the button stays focusable, Enter still fires it, and no spinner is drawn. PrimeNG 22 has no
built-in to reach for instead: that input is deprecated and so is the whole `<p-button>` component.

**A page header's action row has two dresses and no third.** The one thing the screen is for is
`success` when it creates a record ("New product", "Add customer"), `primary` otherwise, and filled
while it carries a label. Once it is icon-only it is a `text` button too, and only its colour marks it
(a green "+"). A filled square among bare glyphs was the one box left in a phone header.
Everything else, the "?" included, is `secondary` + `text`: a bare icon, no border and no fill, the
way ChatGPT and Claude draw their corner icons. Outlined boxes beside the filled one made a phone
header read as a row of tiles. A toggle shows "on" as a `warn` outline. Icon-only actions sit on the
title's row (`stackUntil="never"`), and a fixed subtitle is marked `tagline` so a phone drops it. Leaving is
`backTo`, never an arrow button among the actions. Choosing between views is a `p-selectbutton`,
never a `p-buttongroup` of two filled buttons. `danger` stays for a destructive action and a brand
(`whatsapp`) for its own link.

**A button that drops its label on small screens uses `[iconOnly]`, never `hidden lg:inline`.**
PrimeNG reads `p-button-icon-only` off its own inputs and never off computed style, so a label that
is merely `display: none` leaves the button believing it still has one: no square width, and its
height collapses to whatever the bare icon dictates. `display: none` also removes the label from the
accessibility tree, so the button announces nothing. Bind `[iconOnly]` to a `mediaQuerySignal`, put
the label behind the same `@if` so it actually leaves the DOM, and give the button an `aria-label`
carrying the same words — never a hand-written `min-h-*`/`min-w-*` to fake the missing square.

The **icon** is the opposite case and `hidden lg:inline` is right for it: the button keeps its label,
so it never wanted `p-button-icon-only`, and a decorative glyph has no accessible name to lose.

| Component            | Use for                                                    |
| -------------------- | ---------------------------------------------------------- |
| `<app-alert-dialog>` | The two global dialogs — message and confirm — as one layout |
| `<app-flag-select>`  | Any picker whose options carry a flag                      |
| `<app-user-name>`    | A person's name where it is *reported*, not acted on       |
| `<app-summary-card>` | A dashboard metric tile — one figure                       |
| `<app-delta-badge>`  | A change drawn as arrow, figure and verdict — never by hand |
| `<app-chart-card>`   | Every chart in the app                                     |
| `[appCardGrid]`      | Any row of metric tiles — pass `tiles.length`              |
| `alert-dot`          | The "something is waiting" dot (`styles.css`)              |

- **`app-user-name`** — never `{{ x.name || '—' }}`; the dash is its `fallback`. An ID resolving to
  nothing renders the fallback with **no** trash icon.
- **`app-summary-card`** — owns unit and precision via `valueKind`: `count` whole/no unit · `rate` ≤2dp ·
  `weight` 2dp + gram unit. **Anything divided by a window is a `rate`**, and states its window in the
  subtitle. `badge` and `subtitle` both render.
- **Every reading tile has a colour, and the colour is a verdict** — green when its change moved up, red
  when down, blue when it did not move past the band in `DASHBOARD-THRESHOLDS.md` #15 or has nothing to
  move against — and never red on a period still running (same #15). Never grey, and never a hue to tell
  two tiles apart: the title does that. `accent` is for
  a tile that *is* a state (a suspended subscription) and overrides the verdict. The shell is
  `app-metric-tile`; `app-stat-card` alone colours the words too.
- **`app-chart-card`** — a chart fits its card and does not scroll; `minPointWidth` is the one exception
  (a cell-by-cell grid swipes inside the card). **Never wrap a chart in your own `overflow-x-auto`** —
  ApexCharts measures its host once.
- **`p-panel` + `toggler="header"` traps** — a `#header` template renders *in addition to* the `header`
  string; `#headericons` renders *inside* the 36px toggle button; use
  `pt.pcToggleButton.root['aria-label']`, not `toggleButtonProps`.
- **In-page jumps are a button + `scrollIntoView`, never `href="#id"`** — the fragment routes, the
  route re-renders, and a target inside an `@if` is gone before the browser finds it.
- **A Tailwind utility reaches a `pi` only because `styles.css` imports PrimeIcons into a `primeicons`
  layer declared ahead of everything else.** Imported bare, `.pi` is unlayered and silently beats
  `display`, `line-height`, `font-style`, `font-weight` and `text-transform` from any utility.
- **PrimeIcons is the icon set; a glyph it genuinely lacks goes in `styles/valuable-icons.css` as a
  `.ki-*` mask class, inside `@layer components`** — same trap one line up, and the file says which
  glyphs earned their place. Never a second icon family: a grid mixing two reads worse than a bad glyph.

**Colour marks what needs doing, not what differs.** A verdict column names the state and the panel behind
it lists the ways out. An explanation panel quotes only figures in the row — never a cause.

**A phone list row is two lines, one box for the list.** Who and how much on the first; when and the one
state that wants doing on the second — pick that state, never stack tags onto a third line (`ikas-orders`).
Rows divide with `divide-surface` inside one bordered box. A desk table below `xl` has a tablet's width
beside the open sidebar, so it merges its tag columns the same way rather than let a tag wrap.

## Dialogs

**`<app-dialog>` is the only place `p-dialog` appears.** PrimeNG defaults `draggable`/`resizable` **true**
and `modal` **false**, and nothing errors when an opt-out is forgotten.

| Input                                                  | Meaning                                                     |
| ------------------------------------------------------ | ----------------------------------------------------------- |
| `title` · `subtitle` · `icon` · `editMode`             | the header — always `DialogHeader`                          |
| `width`                                                | a Tailwind `max-w-*` token, never pixels                    |
| `height`                                               | a Tailwind `h-*` token, only for a dialog of tabs — it keeps one height on every tab and scrolls inside |
| `busy`                                                 | in flight — locks all four exits (X, Escape, Back, Cancel)  |
| `autofocus`                                            | `false` only where a keystroke isn't typing (scanner input) |
| `submitFor` + `submitLabel` (+ icon/severity/disabled) | the standard Cancel + Submit footer; `cancelLabel` words the leave button "Vazgeç" when the submit is itself a cancel |

- **A form dialog does not write a footer** — give `submitFor` the `<form>`'s `id`. That association is
  also what makes **Enter submit**.
- **`busy` means in flight and nothing else.** Validity and quota guards go in `submitDisabled`, which
  reaches only the submit; sharing one flag disables Cancel and traps the user.
- Anything not that shape uses `<ng-template #dialogFooter>` — not `#footer`, which a `p-table` claims.
- **Content between the `<app-dialog>` tags is built with its owner, open or not.** A child that holds
  state — an entry panel with its open tray and half-typed box — keeps it across openings and shows it
  again instead of what is saved. Wrap it in `@if (visible())` so each opening builds it fresh.
- **Help is `<app-guide-drawer>` for a screen and `<app-explain>` for a figure — never `pTooltip`.**
  A tooltip opens on hover, and the jeweler this app is built for is holding a phone, so the
  explanation never appears on the screen that needs it most. The drawer answers "what is this screen
  for" from the page header; the popover answers "what is this number" beside the number. Both take
  their text from i18n keys, never from the call site, so a screen cannot ship a sentence one language
  will never see.
- **Help text names what is on screen, never where it sits.** “The top basket”, “the left side”,
  “the figures under it” each pick one breakpoint and are wrong at the others — the two baskets are
  one at a time behind a toggle on a phone, and stacked or side by side on a desk as the width allows,
  with the fiş in a column of its own. Quote the label the reader sees
  (“Kasanın Verdiği”, “Eşleşme %”); it reads the same at every width.
- **Every `p-drawer` takes `[blockScroll]="true"` and `appScrollBlocker`.** PrimeNG defaults
  `blockScroll` to **false**, so a drawer that omits it lets the page scroll under the open panel and
  nothing errors. The directive is not optional either: Dialog decides whether it may release the body
  lock by counting `data-p-scrollblocker-active` markers, and Drawer sets none — so a dialog closing
  inside a drawer takes the drawer's lock with it. `AppShell` locks its own off-canvas navigation
  panel the same way, by hand, because PrimeNG's `Sidebar` has no `blockScroll` input at all.
- **`<body>` is the app's scroller, and every scroll lock in the app depends on that.** The whole of
  PrimeNG's lock is `.p-overflow-hidden { overflow: hidden; padding-right: … }` on `<body>`
  (`blockBodyScroll`, `@primeuix/utils`). Bounding the shell to the viewport and scrolling inside it
  instead — `h-svh overflow-hidden` on the layout, `overflow-y-auto` on the content — silently turns
  that into a no-op for **every** modal and drawer in the app, and leaves the compensating
  `padding-right` shifting a layout with no scrollbar to compensate for. It also pins a phone's
  browser toolbar open for good, since only a scrolling document collapses it. The sidebar is kept on
  screen by pinning the panel (`fixed h-dvh` on `p-sidebar-aside`), never by bounding the page — see
  `AppShell`'s class docblock.
- `REQUEST_TIMEOUT_MS` (120s of silence) is the **only timeout in the system**; neither IIS nor Kestrel
  caps handler time. Re-measure before changing it.

## Error & empty states

**Two components own these shapes — never hand-roll them.** Both are in `@shared/ui`.

```html
<app-load-error [message]="t('page.loadError')" (retry)="table.refresh()" />

<app-empty-state [message]="t('page.empty')" />           <!-- inline: table cell, under a list -->
<app-empty-state framed [title]="…" [message]="…">        <!-- the page IS this panel -->
  <button pButton (click)="create()">…</button>           <!-- optional CTA, projected -->
</app-empty-state>
```

`framed` is the doc's old question — **does the user need a way out?** Off is the quiet block; on is
the card with room for a CTA. Icon names what ran out (`pi-images`, `pi-star`); `pi-inbox` is the
default. A slot that doesn't apply *yet* is a placeholder, not empty — dashed border, neither shape.

**`retry` on `LoadError` is required**, and that is the point: a caller with nothing to retry has a
message, not a load error, and `p-message` already draws those.

Every screen now draws both shapes through these components — the last hand-rolled copy is gone,
so a new one is a regression, not a leftover. A one-line caption inside a card section ("no
tenders yet") is not an empty state and does not want the icon block; neither does the dashed
"not applicable yet" placeholder above.

**Empty ≠ failed ≠ still loading — three states, never two.** `!isLoading() && list.length === 0`
reads "empty" while the request is still in flight, so the screen paints itself in full and then
swaps to a refusal. Gate on `resource.hasValue()` and give loading its own skeleton.

**Never `resource.value() ?? []`.** In Angular 22 `value()` **throws** `ResourceValueError` while the
resource is in an error state — `??` never runs, the throw aborts change detection, and the screen
freezes mid-render instead of showing the error panel. Always
`r.hasValue() ? r.value() : fallback`.

## Never do

Only what no section above already states — the rest of this doc is the rule, not a checklist.

| ❌                                            | ✅                                   |
| -------------------------------------------- | ----------------------------------- |
| `#hex` / `rgba()` in a template or component | a palette name or `color-mix()`     |
| Raw palette colours on a button              | the `severity` prop                 |
| A destructive action without confirmation    | `severity="danger"` behind a confirm |

**A table that holds more than one item per page-row pages with a standalone `p-paginator`, never
`[paginator]`.** With `[paginator]` on, `p-table` cuts `value` to `rows` items even when `[lazy]` — one
page-row is taken to be one item. Kasa Hareketleri lists one item per *leg* of a transaction while the
server pages by transaction, so the table's own paginator silently dropped the last transactions of a
page. Bind `[(first)]` / `[(rows)]` on the `p-paginator`, as the table would have.

**No per-field workaround for `p-inputnumber`'s number mask.** Taking out the leading digit of
`3.000,00` leaves `000,00`, which the mask reads as 0 — PrimeNG's own behaviour, the same in every box,
and no input changes it. Fixing it in one box would make that box differ from the rest; if it is ever
fixed, it is fixed once for all of them.

Motion 200–300ms for layout, 400ms+ only for modals. Colour alone never carries meaning.

**A target is never smaller than 24×24 px** (WCAG 2.2 AA, SC 2.5.8) — that floor holds for a mouse
and a pen too, so it is the one size rule no media query gets to answer. PrimeNG's `small` icon
button is 28px and clears it; anything hand-built has to be measured against it.

**A phone gets the desktop's control sizes: nothing is scaled up for a finger.** A button or select
is 35px, the scale ChatGPT and Claude use on a phone. A 44–52px touch tier used to sit on top and
turned every screen into a stack of slabs. **Never hand a control a bigger `size` for mobile.**
`src/styles/touch.css`, all under `(pointer: coarse)`, now holds only what a finger needs and the eye
cannot see: 16px field text so iOS Safari does not zoom on focus, a 44×44 hit area on checkbox,
radio and switch from an overflowing input (WCAG 2.5.5 measures the target, not the ink), and a
paginator that drops its page links when the row does not fit.

**A component that writes inline styles is out of the stylesheet's reach**, and Toast is the one in
this app — it binds `position`/`top`/`right` to its host, so `touch.css` cannot touch it and its own
`[breakpoints]` input (which emits `!important`) is the only way in. Check the host bindings before
assuming a rule landed.

For the rare thing the tokens can't reach — an icon standing in for a label, say — use Tailwind's
`pointer-coarse:` variant at the call site (`theme-switcher.html`). It compiles to the same media
query, so it cannot leak to the desktop either.

## Dark mode

On app-wide: `ThemeManager` puts `.dark` on `<html>` and every token is a native `light-dark()`.
Preference is `light | dark | system` in `localStorage` (`ks-theme`), default `system`. For one-off
scheme-aware dimming take a token at an opacity — `text-(--p-text-color)/10`.
