# KuyumSmart Design System

Data-dense, but it should feel like a high-end atelier rather than a back-office CRUD app:

1. **Gold is earned.** Primary actions, brand marks, active states. Never decoration.
2. **Depth comes from shadow, never from a colored background.**
3. **White space is the luxury.** Tables already carry the density; let everything else breathe.

---

## Colour

Fifteen names cover the app. Every one of them resolves to a token carrying `light-dark()`, so they
follow the colour scheme on their own: **`dark:` never appears in a template.** Needing it means you
reached for the wrong name.

### Tier 1 — the nine semantic names

The structural vocabulary: surfaces, text, borders, radius.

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

This covers nearly the whole UI. Most come from the official `tailwindcss-primeui` plugin; `bg-page`
and `bg-content` are the two it doesn't expose, bridged in `styles.css` via `@theme inline`.

`bg-emphasis` and `bg-highlight` set a **background and its matching text colour** — they're pairs.
Any `text-*` you want to survive on top of one has to out-specify it, so on a hover state pair it
with the `hover:` variant too.

### Tier 2 — the six accent names

Brand gold and the five alert states, declared by us in the preset's `app.accent` block rather than
by PrimeNG.

| Name                    | Use for                          |
| ----------------------- | -------------------------------- |
| `accent-primary`        | gold text, icons, active markers  |
| `accent-error`          | danger                            |
| `accent-warn`           | warning                           |
| `accent-info`           | information                       |
| `accent-success`        | success                           |
| `accent-help`           | help                              |

```html
<i class="pi pi-exclamation-circle text-accent-warn"></i>

<!-- a tinted panel: surface, border and text all from the one accent -->
<div class="bg-accent-warn/10 border border-accent-warn/30 text-accent-warn">…</div>
```

They exist because **anything with a number in it is a fixed tone.** `primary-700`, `orange-50`,
`red-400` do not follow the scheme, so one stop can only ever suit one background:

| `text-*` on `bg-emphasis` | light  | dark   |
| ------------------------- | ------ | ------ |
| `amber-800`               | 6.47 ✓ | 2.10 ✗ |
| `amber-400`               | 1.52 ✗ | 8.92 ✓ |

The stops are picked once per scheme in `core/theme/kuyum-preset.ts` — `-600`/`-700` light, `-400`
dark — and bridged to Tailwind in `styles.css`.

**So a numbered stop in a feature template is the smell.** The value belongs in one of these:

| Where                            | Owns                                       |
| -------------------------------- | ------------------------------------------ |
| `core/theme/kuyum-preset.ts`     | the six accents, and `primary` (= `amber`)  |
| `shared/types/alert-severity.ts` | severity → colour, icon and gradient        |
| `shared/types/palette.ts`        | category accents for charts and stat cards  |
| `core/layout/menu-items.ts`      | the active nav item                         |

On a component that has a `severity` prop, use the prop and skip all of this.

### Rules that hold in both tiers

- **No raw hex, `rgb()` or `rgba()` in `src/`.** PrimeNG's 22 primitive palettes and Tailwind's
  defaults are the same colours (`{amber.500}` and `amber-500` are both `#f59e0b`), so one name works
  in a preset token and a utility class alike. For a tint of a token, mix it:
  `color-mix(in srgb, var(--p-primary-400) 22%, transparent)`.
- **`surface-0 … surface-950` is banned in templates.** It's a fixed palette, not a theme: PrimeNG
  defines `surface-0` as `#ffffff` in *both* schemes and the rest as `light-dark({slate.N},
  {zinc.N})` — same lightness either way. Use a Tier 1 name. Reach for a `surface-*` number only for
  a surface that must **not** follow the theme, and say so in a comment.
- **Gold buttons carry near-black labels** (`amber-950`), set once as `primary.contrastColor`. White
  on gold measures 2.15:1 light and 1.67:1 dark — both far under the bar. Don't "fix" it to white.

---

## Type

**Outfit** everywhere (`font-sans`). Page titles `text-xl sm:text-2xl font-semibold`, body and table
cells `text-sm`, captions `text-xs`.

**Root 16px, body 14px** — deliberately different. PrimeNG and every Tailwind utility size themselves
in `rem` against the root, so the root stays at the browser default; moving it rescales the whole
component library, hit areas and border widths included. The 14px sits on `body`, where it reaches
unclassed text and nothing else.

Dense screens use the component's own `size="small"`. A single element that reads too roomy drops a
stop on Tailwind's scale (`w-64` → `w-56`). Never rescale globally — not the root, not `--spacing`;
both move every screen to fix one.

---

## Components

**Buttons are the `pButton` directive on a native `<button>`.** Icon and label are content, not
inputs. A busy button is `[disabled]` with its icon swapped for `pi pi-spin pi-spinner`.

```html
<button pButton severity="danger" (click)="remove()">
  <i class="pi pi-trash"></i>
  {{ t('common.delete') }}
</button>

<button pButton iconOnly [attr.aria-label]="t('common.edit')" (click)="edit()">
  <i class="pi pi-pencil"></i>
</button>
```

**Panels use `<p-card>`.** Its background, radius and shadow come from theme tokens — don't rebuild a
card out of utility classes.

**Alert and confirm dialogs use `<app-alert-body>`** for the accent line, icon, title and message.

**Overlays append to the body globally** (`overlayAppendTo` in `providePrimeNG`). Don't repeat
`appendTo="body"` per component.

---

## Never do

| ❌                                              | ✅                                        |
| ----------------------------------------------- | ----------------------------------------- |
| `bg-white`, `bg-slate-50`, `text-slate-800`     | a Tier 1 name                             |
| `bg-surface-0`, `text-surface-500`              | `bg-content`, `text-muted-color`          |
| `dark:` anywhere                                | the name alone — both tiers already flip  |
| `text-amber-700`, `bg-orange-50` in a template  | an `accent-*` name                        |
| `#hex` / `rgba()` in a template or component    | a built-in palette or `color-mix()`       |
| Raw palette colours on a button                 | the `severity` prop                       |
| A destructive action fired without confirmation | `severity="danger"` behind a confirm      |

Motion is restrained: 200–300ms for layout transitions, 400ms+ only for deliberate moments like
modals. Colour alone never carries meaning — pair it with text or an icon.

Touch targets are **24×24 px** (WCAG 2.2 AA; 44px is AAA, not the bar here). PrimeNG's `small` icon
button is 28px, so dense UI needs nothing special — never an invisible hit-area expander, whose
overlap fires the wrong button. Crowding is the real defect, not smallness: when an icon row is
tight add gap, and give a destructive action more than the minimum.

### Named utilities

One rule has a name in `src/styles.css`. Use the name, never the classes it stands for.

| Utility     | Use it for                                                                        |
| ----------- | --------------------------------------------------------------------------------- |
| `alert-dot` | The "something is waiting for you" dot on an icon — pending transfers, unread events. Size and shape only; pair it with an `accent-*` background and your own positioning. |

---

## Error & empty states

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

## Dark mode

**On, app-wide.** One class drives everything:

`ThemeManager` (`core/theme/`) puts `.dark` on `<html>` → PrimeNG's `darkModeSelector` turns that
into `color-scheme: dark` → every theme token is a native CSS `light-dark()` that reads
`color-scheme`. PrimeNG's components, all fifteen names and the browser's own form controls and
scrollbars flip on that one signal.

The preference is `light | dark | system`, persisted in `localStorage` (`ks-theme`), defaulting to
`system` and tracking OS changes live. The control sits in the user menu; the kiosk carries its own
because it renders outside the app shell.

**Deliberate exceptions** — surfaces that must stay fixed regardless of scheme, each commented where
it appears: the auth page's photographic hero panel, the landing CTA band, and the dark scrims over
AI Studio imagery.
