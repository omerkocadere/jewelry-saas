# KuyumSmart Design System

Data-dense, but it should feel like a high-end atelier rather than a back-office CRUD app:

1. **A PrimeNG component before anything hand-built.**
2. **Gold is earned.** Primary actions, brand marks, active states. Never decoration.
3. **Depth comes from shadow, never from a colored background.**
4. **White space is the luxury.** Tables already carry the density; let everything else breathe.

---

## PrimeNG first

**Every piece of UI starts as a PrimeNG component**; hand-built markup is the fallback. A component
we don't write is one we don't maintain — colours, radius, spacing, focus ring, keyboard handling
and dark mode all track upstream for free.

Search `#primeng` before writing markup — it carries 105 components, so assume one exists until the
search says otherwise. **Cosmetic differences never justify rejecting one**: radius, padding and
border-vs-shadow are the component's design language, and matching it is the point.

**`pt` is the escape hatch, not the exit.** Classes passed through it merge with PrimeNG's own:

```html
<p-card class="lg:h-full lg:min-h-0"
        [pt]="{ body: { class: 'min-h-0 flex-1' }, content: { class: 'flex min-h-0 flex-1 flex-col' } }">
```

**Hand-build only when the component genuinely doesn't fit, and comment why.** Two cases qualify: no
component exists for the job (page chrome, translucent surfaces, tiles needing `hover:` states), or
`pt` would undo everything the component contributes.

---

## Colour

Fifteen names cover the app. Every one resolves to a token carrying `light-dark()`, so they follow
the colour scheme on their own: **`dark:` never appears in a template.** Needing it means you reached
for the wrong name.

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

Most come from the `tailwindcss-primeui` plugin; `bg-page` and `bg-content` are the two it doesn't
expose, bridged in `styles.css` via `@theme inline`.

`bg-emphasis` and `bg-highlight` are **pairs** — each sets a background *and* the text colour going on
it, so a `text-*` beside one has to out-specify it. `bg-highlight` is rarely yours anyway: selection
lives inside a PrimeNG component that already paints it.

**Give an element one state class, never two competing ones.** A base `hover:bg-*` plus an active
class that must beat it is a coin toss — equal specificity, so the winner is whatever Tailwind
emitted last (`hover:bg-yellow-100` silently loses to `hover:bg-emphasis`). Pick the whole set by
state instead, the way `NAV_ROW_IDLE`/`NAV_ROW_ACTIVE` do.

### Tier 2 — six accent names

Brand gold and the five alert states, from the preset's `app.accent` block: `accent-primary`,
`accent-error`, `accent-warn`, `accent-info`, `accent-success`, `accent-help`.

```html
<i class="pi pi-exclamation-circle text-accent-warn"></i>

<!-- a tinted panel: surface, border and text all from the one accent -->
<div class="bg-accent-warn/10 border border-accent-warn/30 text-accent-warn">…</div>
```

They exist because **a number in the name means a fixed tone** — `amber-800` on `bg-emphasis` is
6.47:1 light but 2.10:1 dark, and `amber-400` is the reverse. The stops are picked once per scheme in
`kuyum-preset.ts`.

**So a numbered stop in a feature template is the smell.** It belongs in `kuyum-preset.ts`,
`shared/types/alert-severity.ts` or `shared/types/palette.ts` — or, on a component with a `severity`
prop, in the prop.

### Both tiers

- **No raw hex, `rgb()` or `rgba()` in `src/`.** PrimeNG's primitive palettes and Tailwind's defaults
  are the same colours (`{amber.500}` ≡ `amber-500` ≡ `#f59e0b`). For a tint, mix the token:
  `color-mix(in srgb, var(--p-primary-400) 22%, transparent)`.
- **`surface-0 … surface-950` is banned in templates.** A fixed palette, not a theme: `surface-0` is
  `#ffffff` in *both* schemes and the rest is `light-dark({slate.N}, {zinc.N})` — same lightness
  either way. Use a number only for a surface that must **not** follow the theme, and comment it.
- **Gold buttons carry near-black labels** (`amber-950`, set as `primary.contrastColor`). White on
  gold is 2.15:1 light and 1.67:1 dark. Don't "fix" it to white.

---

## Type

**Outfit** everywhere (`font-sans`). Page titles `text-xl sm:text-2xl font-semibold`, body and table
cells `text-sm`, captions `text-xs`.

**Root 16px, body 14px** — deliberately different. PrimeNG and Tailwind size in `rem` against the
root, so moving it rescales the whole library, hit areas and border widths included; the 14px sits on
`body`, reaching unclassed text only.

Dense screens use the component's own `size="small"`; one roomy element drops a stop on Tailwind's
scale. **Never rescale globally** — not the root, not `--spacing`.

---

## Components

**Buttons are the `pButton` directive on a native `<button>`.** Icon and label are content, not
inputs. A busy button is `[disabled]` with its icon swapped for `pi pi-spin pi-spinner`.

```html
<button pButton severity="danger" (click)="remove()">
  <i class="pi pi-trash"></i>
  {{ t('common.delete') }}
</button>
```

**Alert and confirm dialogs use `<app-alert-body>`** for the accent line, icon, title and message.

**Overlays append to the body globally** (`overlayAppendTo` in `providePrimeNG`) — don't repeat
`appendTo="body"`.

**`alert-dot`** (named utility in `styles.css`) is the "something is waiting for you" dot on an icon.
Size and shape only — pair it with an `accent-*` background and your own positioning.

### Error & empty states

A fixed standard — never invent an alternative.

**Error:** `<p-message severity="error" class="w-full">{{ t('page.loadError') }}</p-message>`

**Empty:**

```html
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

Touch targets are **24×24 px** (WCAG 2.2 AA); PrimeNG's `small` icon button is 28px, so dense UI needs
nothing special. Never an invisible hit-area expander — its overlap fires the wrong button. Crowding
is the real defect: add gap when a row is tight, and give a destructive action extra room.

---

## Dark mode

**On, app-wide**, off one class: `ThemeManager` puts `.dark` on `<html>` → PrimeNG's
`darkModeSelector` turns that into `color-scheme: dark` → every token is a native `light-dark()` that
reads it. Components, all fifteen names, and the browser's own form controls flip together.

The preference is `light | dark | system` in `localStorage` (`ks-theme`), defaulting to `system` and
tracking OS changes live. The control sits in the user menu; the kiosk carries its own, being outside
the app shell.

**Deliberate exceptions**, each commented where it appears: the auth hero panel, the landing CTA band,
and the dark scrims over AI Studio imagery.
