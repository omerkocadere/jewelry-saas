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
| Borders, dividers            | `border-surface`                       |
| Body text                    | `text-color`                           |
| Secondary text, placeholders | `text-muted-color`                     |
| Brand action                 | `bg-primary` + `text-primary-contrast` |
| Corner radius                | `rounded-border`                       |

- **`accent-{primary|error|warn|info|success|help}`** — a state that calls for action.
- **`category-{teal|cyan|indigo|pink|fuchsia|lime}`** — one of many, no severity meaning.
- **`stamp-{name}`** — a solid marker with its own white label ("SOLD" over a photo), same in both schemes.
- **Tinted panel** = `bg-accent-{name}-surface` + `border-accent-{name}-surface-edge`. Never
  `bg-accent-warn/10` — light and dark don't use the same opacity, so a call-site fraction is wrong in one
  scheme.
- **Never a numbered stop** (`amber-800`, `surface-500`) for a themed colour — a fixed tone can't pass
  contrast in both schemes. Stops are picked once in `kuyum-preset.ts` and `alert-severity.constants.ts`.
- `bg-emphasis` / `bg-highlight` set background **and** text, so a `text-*` beside one must out-specify it.
- One state class per element — a `hover:bg-*` plus a competing active class is a coin toss at equal
  specificity. Pick the whole set by state (`NAV_ROW_IDLE` / `NAV_ROW_ACTIVE`).

## Type

**Outfit** (`font-sans`). Titles `text-xl sm:text-2xl font-semibold` · body and cells `text-sm` ·
captions `text-xs`. Dense screens use the component's `size="small"`.

**Never rescale globally** — not the root, not `--spacing`. Root is 16px and body 14px deliberately:
PrimeNG and Tailwind size in `rem` against the root, so moving it rescales hit areas and borders too.

## Components

```html
<button pButton severity="danger"><i class="pi pi-trash"></i>{{ t('common.delete') }}</button>
```

Busy = `[disabled]` + `pi pi-spin pi-spinner`. **Never `[loading]`** — it only adds `p-disabled`
(`pointer-events: none`), so the button stays focusable and Enter still fires it.

| Component            | Use for                                                    |
| -------------------- | ---------------------------------------------------------- |
| `<app-alert-body>`   | Accent line, icon, title, message of alert/confirm dialogs |
| `<app-flag-select>`  | Any picker whose options carry a flag                      |
| `<app-user-name>`    | A person's name where it is *reported*, not acted on       |
| `<app-summary-card>` | A dashboard metric tile — one figure                       |
| `<app-chart-card>`   | Every chart in the app                                     |
| `[appCardGrid]`      | Any row of metric tiles — pass `tiles.length`              |
| `alert-dot`          | The "something is waiting" dot (`styles.css`)              |

- **`app-user-name`** — never `{{ x.name || '—' }}`; the dash is its `fallback`. An ID resolving to
  nothing renders the fallback with **no** trash icon.
- **`app-summary-card`** — owns unit and precision via `valueKind`: `count` whole/no unit · `rate` ≤2dp ·
  `weight` 2dp + gram unit. **Anything divided by a window is a `rate`**, and states its window in the
  subtitle. `badge` and `subtitle` both render.
- **`app-chart-card`** — a chart fits its card and does not scroll; `minPointWidth` is the one exception
  (a cell-by-cell grid swipes inside the card). **Never wrap a chart in your own `overflow-x-auto`** —
  ApexCharts measures its host once.
- **`p-panel` + `toggler="header"` traps** — a `#header` template renders *in addition to* the `header`
  string; `#headericons` renders *inside* the 36px toggle button; use
  `pt.pcToggleButton.root['aria-label']`, not `toggleButtonProps`.
- **In-page jumps are a button + `scrollIntoView`, never `href="#id"`** — the fragment routes,
  `withViewTransitions` re-renders, and a target inside an `@if` is gone before the browser finds it.

**Colour marks what needs doing, not what differs.** A verdict column names the state and the panel behind
it lists the ways out. An explanation panel quotes only figures in the row — never a cause.

## Dialogs

**`<app-dialog>` is the only place `p-dialog` appears.** PrimeNG defaults `draggable`/`resizable` **true**
and `modal` **false**, and nothing errors when an opt-out is forgotten.

| Input                                                  | Meaning                                                     |
| ------------------------------------------------------ | ----------------------------------------------------------- |
| `title` · `subtitle` · `icon` · `editMode`             | the header — always `DialogHeader`                          |
| `width`                                                | a Tailwind `max-w-*` token, never pixels                    |
| `busy`                                                 | in flight — locks all four exits (X, Escape, Back, Cancel)  |
| `autofocus`                                            | `false` only where a keystroke isn't typing (scanner input) |
| `submitFor` + `submitLabel` (+ icon/severity/disabled) | the standard Cancel + Submit footer                         |

- **A form dialog does not write a footer** — give `submitFor` the `<form>`'s `id`. That association is
  also what makes **Enter submit**.
- **`busy` means in flight and nothing else.** Validity and quota guards go in `submitDisabled`, which
  reaches only the submit; sharing one flag disables Cancel and traps the user.
- Anything not that shape uses `<ng-template #dialogFooter>` — not `#footer`, which a `p-table` claims.
- `REQUEST_TIMEOUT_MS` (120s of silence) is the **only timeout in the system**; neither IIS nor Kestrel
  caps handler time. Re-measure before changing it.

## Error & empty states

```html
<p-message severity="error" class="w-full">{{ t('page.loadError') }}</p-message>
```

Two empty shapes, never a third. **Does the user need a way out?**

**No** — a `p-table` `#emptymessage` cell, or a panel:

```html
<div class="flex flex-col items-center justify-center gap-3 py-12">
  <i class="pi pi-inbox text-muted-color text-5xl"></i>
  <p class="text-muted-color text-sm font-medium">{{ t('page.empty') }}</p>
</div>
```

**Yes** — a page that *is* one card grid needs a CTA and the shape above has nowhere to put it:
`p-card` › circle badge › message › button. Copy `ai-studio-library.html`.

Icon names what ran out (`pi-images`, `pi-star`); `pi-inbox` is the default. A slot that doesn't apply
*yet* is a placeholder, not empty — dashed border, neither shape.

## Never do

| ❌                                               | ✅                                    |
| ----------------------------------------------- | ------------------------------------ |
| A hand-built div where a PrimeNG component fits | the component                        |
| `bg-white`, `bg-slate-50`, `text-slate-800`     | a semantic name                      |
| `bg-surface-0`, `text-surface-500`              | `bg-content`, `text-muted-color`     |
| `dark:` anywhere                                | the name alone — tokens already flip |
| `text-amber-700`, `bg-orange-50` in a template  | an `accent-*` name                   |
| `#hex` / `rgba()` in a template or component    | a palette name or `color-mix()`      |
| Raw palette colours on a button                 | the `severity` prop                  |
| A destructive action without confirmation       | `severity="danger"` behind a confirm |
| `[loading]` on a `pButton`                      | `[disabled]` + `pi-spin pi-spinner`  |
| `bg-accent-warn/10`                             | `bg-accent-warn-surface`             |

Motion 200–300ms for layout, 400ms+ only for modals. Colour alone never carries meaning. Touch targets
24×24 px (WCAG 2.2 AA) — PrimeNG's `small` icon button is 28px.

## Dark mode

On app-wide: `ThemeManager` puts `.dark` on `<html>` and every token is a native `light-dark()`.
Preference is `light | dark | system` in `localStorage` (`ks-theme`), default `system`. For one-off
scheme-aware dimming take a token at an opacity — `text-(--p-text-color)/10`.
