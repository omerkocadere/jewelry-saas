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
differences never justify rejecting one** — radius and padding *are* the design language.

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

`bg-emphasis` and `bg-highlight` are **pairs** — each sets a background *and* the text colour on it,
so a `text-*` beside one has to out-specify it.

**One state class per element, never two competing.** A base `hover:bg-*` plus an active class that
must beat it is a coin toss — equal specificity, so the winner is whatever Tailwind emitted last.
Pick the whole set by state, the way `NAV_ROW_IDLE` / `NAV_ROW_ACTIVE` do.

### Tier 2 — six accent names

Brand gold and the five alert states, from the preset's `app.accent` block: `accent-primary`,
`accent-error`, `accent-warn`, `accent-info`, `accent-success`, `accent-help`.

```html
<!-- a tinted panel: surface, border and text all from the one accent -->
<div class="bg-accent-warn/10 border border-accent-warn/30 text-accent-warn">…</div>
```

They exist because **a number in the name means a fixed tone**: `amber-800` on `bg-emphasis` is
6.47:1 light but 2.10:1 dark, and `amber-400` is the reverse. The stops are picked once per scheme in
`kuyum-preset.ts` and `core/constants/alert-severity.constants.ts` — never in a feature template.
Same reason gold buttons carry near-black labels (`amber-950` as `primary.contrastColor`): white on
gold is 2.15:1. Don't "fix" it.

`surface-0 … surface-950` is a fixed palette, not a theme — `surface-0` is `#ffffff` in *both*
schemes. Use a number only for a surface that must **not** follow the theme, and comment it.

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

**Buttons are the `pButton` directive on a native `<button>`**, with the icon and label as *content*,
not inputs: `<button pButton severity="danger"><i class="pi pi-trash"></i>{{ t('common.delete') }}</button>`.
A busy button is `[disabled]` with its icon swapped for `pi pi-spin pi-spinner`.

- **`<app-alert-body>`** — the accent line, icon, title and message of alert and confirm dialogs.
- **`<app-flag-select>`** — any picker whose options carry a flag (language, display currency). Bind
  `value` to `pending ?? theSavedValue`, never the saved value alone; its class doc says why.
- **`alert-dot`** (named utility in `styles.css`) — the "something is waiting for you" dot. Size and
  shape only; pair it with an `accent-*` background and your own positioning.
- **Overlays append to the body globally** (`overlayAppendTo`) — don't repeat `appendTo="body"`.
- **Dialogs size themselves with `styleClass="w-full max-w-lg"`**, not `[style]="{ width: '500px' }"`
  — a fixed pixel width is wider than a phone. Nine dialogs still carry one; convert on touch.

**No dialog ever reaches the edge of the screen.** `.p-dialog-mask` carries `padding-inline: 1rem`
in `styles.css`, so every dialog keeps a 16px gutter no matter what width it asks for. This is not
cosmetic: a modal that fills a phone reads as a *new page*, and the reflex on a new page is Back —
which does not close a dialog, it leaves the screen and takes whatever was typed with it. Only the
product detail modal wires `injectModalHistorySync` (`core/utils/modal-history.utils.ts`); for the
other 22, Back is a one-way exit.

The gutter is on the mask rather than a `max-width` on the dialog on purpose. A global `max-width`
has to outrank each dialog's own `max-w-*` to apply at all, and then it *replaces* that value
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

| ❌                                              | ✅                                       |
| ----------------------------------------------- | ---------------------------------------- |
| A hand-built div where a PrimeNG component fits | the component                            |
| `bg-white`, `bg-slate-50`, `text-slate-800`     | a Tier 1 name                            |
| `bg-surface-0`, `text-surface-500`              | `bg-content`, `text-muted-color`         |
| `dark:` anywhere                                | the name alone — both tiers already flip |
| `text-amber-700`, `bg-orange-50` in a template  | an `accent-*` name                       |
| `#hex` / `rgba()` in a template or component    | a built-in palette or `color-mix()`      |
| Raw palette colours on a button                 | the `severity` prop                      |
| A destructive action fired without confirmation | `severity="danger"` behind a confirm     |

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

**No exceptions:** `dark:` appears in no template. For a tint that must follow the scheme, take a
token at an opacity — `text-(--p-text-color)/10`, `bg-accent-warn/10` — never a
`black/10 dark:white/10` pair.
