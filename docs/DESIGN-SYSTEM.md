# KuyumSmart Design System

> Accurate reference for the current codebase. Describes what exists today, not aspirations.

---

## 1. Philosophy

KuyumSmart is a **premium B2B SaaS** serving professional jewelry merchants. The design language balances two needs:

- **Data-dense efficiency** — tables, filters, dashboards, bulk operations
- **Elevated brand presence** — every touchpoint should feel like working inside a high-end atelier, not a generic back-office tool

The guiding metaphor is the **jeweler's workshop**: precise, curated, lit with warm gold-tinted light against a clean white surface.

**Core principles:**

1. **Gold is earned** — Use primary (gold) sparingly: primary actions, brand marks, active states only. Never decorate with it.
2. **Depth through shadow, not color** — Cards float above the surface via shadow, not via colored backgrounds.
3. **Serif for moments, sans for data** — Playfair Display is defined for brand/luxury accent text. Currently unused; Outfit handles all UI copy including auth pages.
4. **White space is luxury** — Do not compress layouts. Dense tables already provide maximum information; all other UI should breathe.

---

## 2. Color System

Colors are defined in two places and must stay in sync:

- **PrimeNG tokens** — `KuyumPreset` in `app.config.ts` (extends Aura from `@primeuix/themes`)
- **Tailwind tokens** — consumed automatically via `tailwindcss-primeui` bridge

All color references in code **must** use design-token names — never raw Tailwind palette names (e.g. `text-slate-700`, `bg-yellow-500`).

> **Known exceptions:** The `DecorativeLine` component's default gold gradient uses raw `amber-*`/`yellow-*` stops (close to the brand gold), and its semantic variants use the state color families (`red-*`, `green-*`, `blue-*`, `purple-*`). These are intentional — gradient stops for decorative elements are an accepted exception to the token rule.

### Primary — Monotonic Gold

Anchored on brand color `#F2B749` (H38°, S86%, L61%). 50–400 are tints; 500 is the base; 600–950 are shades.

| Token         | Hex       | Usage                                          |
| ------------- | --------- | ---------------------------------------------- |
| `primary-50`  | `#fffbf2` | Subtle backgrounds                             |
| `primary-100` | `#fef2d6` | Hover tints                                    |
| `primary-200` | `#fde1a3` | Selection highlight, `::selection` bg          |
| `primary-300` | `#faca6a` | Subtle fills                                   |
| `primary-400` | `#f7bd50` | Gradient lighter stop                          |
| `primary-500` | `#F2B749` | **Base primary** — buttons, active nav, links  |
| `primary-600` | `#d9961e` | Link hover, text accents, auth icon color      |
| `primary-700` | `#b87710` | Button hover/pressed, gradient endpoints       |
| `primary-800` | `#8c590a` | Active nav text (`text-primary-800`)           |
| `primary-900` | `#5e3a06` | **Button label text** — contrast color on gold |
| `primary-950` | `#301d03` | Near-black, rarely used                        |

> **Button contrast:** `primary-900` is set as `contrastColor` in KuyumPreset because `#F2B749` vs white yields only 1.80:1. Dark label text achieves ≈5.3:1.

### Surface — Cool Slate (Aura defaults)

All layouts, cards, and text use the PrimeNG Aura surface scale. Key stops:

| Token         | Approximate hex | Usage                                              |
| ------------- | --------------- | -------------------------------------------------- |
| `surface-0`   | `#ffffff`       | Cards, sidebar, modal backgrounds, form panels     |
| `surface-50`  | `#f8fafc`       | Page background, auth mobile background, input bg  |
| `surface-100` | `#f1f5f9`       | Hover backgrounds, subtle dividers, active nav bg  |
| `surface-200` | `#e2e8f0`       | Borders, card borders, dividers, secondary btn bg  |
| `surface-300` | `#cbd5e1`       | Disabled borders, secondary btn hover, avatar grad |
| `surface-400` | `#94a3b8`       | Placeholder text, muted icons, subtle captions     |
| `surface-500` | `#64748b`       | Secondary text, subtitles, user last name          |
| `surface-600` | `#475569`       | Body text, table secondary, secondary btn text     |
| `surface-700` | `#334155`       | Labels, captions, secondary btn hover text         |
| `surface-800` | `#1e293b`       | Primary text, headings, bold values                |
| `surface-900` | `#0f172a`       | Display text, page titles                          |
| `surface-950` | `#020617`       | Deep dark bg (product-detail dark mode)            |

> **Token rule:** Always use `surface-*` for all neutral/gray UI. Never use raw Tailwind `neutral-*`, `slate-*`, or `gray-*` directly — they bypass the token system and cannot be globally updated.
>
> **Accepted exception:** Absolute black (`bg-black/20`) or white (`text-white`) for transparent overlays and high-contrast dark-mode text on images are allowed since these express meaning (pure contrast), not surface tone.

### Semantic States

Defined as full 50–950 scales in `KuyumPreset.primitive`:

| Role    | Token family | Base (500) | When to use                                      |
| ------- | ------------ | ---------- | ------------------------------------------------ |
| Success | `green-*`    | `#1d8f68`  | Confirmations, published states, positive trends |
| Warning | `orange-*`   | `#cc8518`  | Pending, approaching limits, caution alerts      |
| Danger  | `red-*`      | `#d94848`  | Errors, destructive actions, overdue states      |
| Info    | `blue-*`     | `#3a7ab8`  | Neutral info, help text callouts                 |

### Secondary Button Override

`KuyumPreset.components.button` overrides the default Aura secondary button to use surface tones:

| State   | Background    | Border        | Text          |
| ------- | ------------- | ------------- | ------------- |
| Default | `surface-200` | `surface-300` | `surface-700` |
| Hover   | `surface-300` | `surface-400` | `surface-800` |

Similarly customized for `outlined.secondary` and `text.secondary` variants.

### Dark Luxury Panel (Auth Left Panel only)

| Role             | Value                                                            |
| ---------------- | ---------------------------------------------------------------- |
| Background       | `#05060e` (brand dark)                                           |
| Overlay gradient | `bg-linear-to-b from-[#05060e] via-[#05060e]/10 to-[#05060e]/10` |
| Ambient glows    | 3 radial gradients with `rgba(242,183,73, 0.08–0.22)`            |
| Heading text     | `text-surface-0` (white)                                         |
| Subtext          | `text-surface-400`                                               |
| Feature bullets  | `text-surface-300`, dot: `bg-primary-500/50`                     |
| Copyright        | `text-surface-100`, `tracking-widest uppercase`                  |

> **Rule:** This dark palette is **only for auth pages**. The app shell always uses the cool-white surface scale.

---

## 3. Typography

### Fonts

Loaded via Google Fonts in `index.html`:

| Font                                           | CSS Variable   | Tailwind Class | When                                                                |
| ---------------------------------------------- | -------------- | -------------- | ------------------------------------------------------------------- |
| **Outfit** (weights 300–600)                   | `--font-sans`  | `font-sans`    | **All UI copy** — labels, inputs, buttons, tables                   |
| **Playfair Display** (weights 400–600, italic) | `--font-serif` | `font-serif`   | Brand/luxury accent (**currently unused** — defined for future use) |

### Base Font Size (Responsive)

Defined in `styles.css` `@layer base`:

| Viewport | `html` font-size  | Effect                          |
| -------- | ----------------- | ------------------------------- |
| < 768px  | `1rem` (16px)     | Better readability on mobile    |
| ≥ 768px  | `0.875rem` (14px) | Higher density for desktop data |

Body uses `font-family: var(--font-sans)` and `color: var(--color-stone-900)` (`#1e1e24`).

### Type Scale

| Role                      | Tailwind classes                               | Font          |
| ------------------------- | ---------------------------------------------- | ------------- |
| Page title                | `text-xl sm:text-2xl font-semibold`            | Sans, 600     |
| Section heading           | `text-xl font-semibold`                        | Sans, 600     |
| Card title / Dialog title | `text-lg font-semibold` or `text-xl font-bold` | Sans, 600/700 |
| Body / Table cell         | `text-sm` (default)                            | Sans, 400     |
| Caption / Helper text     | `text-xs`                                      | Sans, 400     |
| Auth left panel headline  | `text-xl font-semibold`                        | Sans, 600     |
| Auth card title (right)   | `text-xl lg:text-2xl font-bold`                | Sans, 700     |
| Micro / Decorative labels | `text-xs tracking-widest uppercase`            | Sans, 400     |

### Letter Spacing Rules

- **All-caps micro labels** (auth copyright, dividers): `tracking-widest`
- **Dialog titles**: `tracking-tight`
- **Page titles and headings**: Default (`tracking-normal`)
- **Never**: Uppercase body text or uppercase sans-serif data

---

## 4. Global Styles

Defined in `styles.css`:

### Imports

```css
@import "tailwindcss";
@import "tailwindcss-primeui";
@import "primeicons/primeicons.css";
```

### Dark Mode

```css
@custom-variant dark (&:where(.dark, .dark *));
```

Class-based dark variant is wired up via `ThemeService` (`core/services/theme.service.ts`), which toggles `.dark` on `<html>` and persists preference to `localStorage` (`ks-theme`). PrimeNG is configured with `darkModeSelector: 'none'` — PrimeNG component tokens do **not** switch automatically. However, Tailwind `dark:` utilities respond to `.dark` class and are actively used in the **product detail page** (the only page with a dark mode toggle).

### Custom Theme Tokens

```css
@theme {
  --container-9xl: 110rem;
  --font-sans: "Outfit", ui-sans-serif, system-ui, sans-serif;
  --font-serif: "Playfair Display", ui-serif, Georgia, Cambria, "Times New Roman", Times, serif;
  --color-stone-900: #1e1e24;
}
```

### Luxury Form Inputs

The `.child-input-luxury` utility class is used on auth form `<p-floatlabel>` wrappers to style nested PrimeNG inputs:

```css
.child-input-luxury .p-inputtext,
.child-input-luxury input {
  @apply px-4 py-3.5 rounded-xl border-surface-200
         hover:border-primary-300 focus:border-primary-500
         transition-all shadow-none
         bg-surface-50/50 focus:bg-surface-0
         font-medium placeholder:font-normal;
}
```

### Text Selection

Brand-tinted selection using `::selection { background-color: var(--p-primary-200); }`.

---

## 5. PrimeNG Theme Configuration

In `app.config.ts`:

```typescript
providePrimeNG({
  ripple: true,
  theme: {
    preset: KuyumPreset, // extends Aura
    options: {
      darkModeSelector: "none",
      cssLayer: {
        name: "primeng",
        order: "theme, base, primeng",
      },
    },
  },
});
```

**CSS Layer Order** ensures Tailwind utilities can override PrimeNG styles when needed: `theme` → `base` → `primeng`.

---

## 6. App Shell Layout

The authenticated app uses `AppShellComponent` (`core/layout/app-shell.*`). State is managed by `NavigationStore` (signal-based, root-provided).

### Layout Modes

The shell supports two modes controlled by `topbarHidden` (persisted to `localStorage` as `ks-layout-compact`):

#### Standard Mode (`topbarHidden = false`)

```
┌──────────┬──────────────────────────────────────┐
│          │  TOPBAR: h-16, glass effect          │
│ SIDEBAR  ├──────────────────────────────────────┤
│  w-64    │  CONTENT AREA                        │
│ (w-16    │  Padding: px-6, pt-20               │
│ collapsed│  ml-64 (or ml-16 collapsed)          │
│          │                                      │
└──────────┴──────────────────────────────────────┘
```

- Topbar: fixed, `h-16`, glass effect (`bg-surface-0/80 backdrop-blur-xl`), `z-50`
- Topbar shows: impersonation banner (if active), subscription notifications, user avatar + dropdown
- Sidebar footer: logout button only

#### Compact Mode (`topbarHidden = true`, default)

```
┌──────────┬──────────────────────────────────────┐
│ SIDEBAR  │  CONTENT AREA                        │
│  w-64    │  No topbar — full vertical space     │
│ (w-16    │  Padding: px-6, p-4                  │
│ collapsed│  ml-64 (or ml-16 collapsed)          │
│          │                                      │
│ ──────── │                                      │
│ FOOTER:  │                                      │
│ Avatar + │                                      │
│ Notifs + │                                      │
│ Logout   │                                      │
└──────────┴──────────────────────────────────────┘
```

- No topbar — reclaims vertical space
- Sidebar footer shows: impersonation warning (if active), user avatar + menu, notifications, logout
- User dropdown opens via popup `p-menu`

### Sidebar (Desktop)

| State     | Width  | Icons | Labels | Children |
| --------- | ------ | ----- | ------ | -------- |
| Expanded  | `w-64` | ✓     | ✓      | ✓        |
| Collapsed | `w-16` | ✓     | ✗      | ✗        |

- Background: `bg-surface-0`, right border `border-surface-200`
- Header: `h-16`, brand logo (full or icon-only), collapse toggle button positioned at `-right-4`
- Toggle button: `bg-surface-0/80 backdrop-blur border border-surface-200/50 shadow-sm`
- Navigation: `flex flex-col gap-1.5 p-3 overflow-y-auto`
- Transition: `transition-[width] duration-300`

### Active Nav Item

```css
bg-surface-100 text-primary-800 font-bold
/* + left accent bar via pseudo-element: */
after:absolute after:inset-y-1.5 after:left-0 after:w-1 after:bg-primary-600 after:rounded-r-md
```

### Mobile Sidebar (< 1024px)

- Uses PrimeNG `<p-drawer>` component instead of the fixed sidebar
- Triggered by a hamburger button in the topbar
- Same nav item structure, closes on navigation

### User Avatar

```html
<p-avatar
  [label]="initials"
  shape="circle"
  class="bg-linear-to-br from-surface-100 to-surface-300
         border border-surface-200/50 text-surface-800
         font-semibold shadow-sm"
/>
```

### Content Area

```html
<main class="min-h-dvh px-6 p-4 transition-[margin,padding-top] duration-300"></main>
```

- `pt-20` when topbar is visible (clears fixed topbar)
- `ml-64` or `ml-16` depending on sidebar state
- No margin on mobile

---

## 7. Auth Pages

Auth pages (`/login`, `/register`) bypass the app shell entirely. They use `AuthCard` component as their layout wrapper.

### Desktop Layout (≥ 1024px)

```
┌───────────────────────────┬──────────────────────────────────┐
│ DARK PANEL (42%)          │ FORM PANEL (58%)                 │
│ bg: #05060e + home.webp   │ bg-surface-50/50                 │
│                           │                                  │
│ · Logo top-left (inverted)│ · White card, max-w-lg           │
│ · Sans headline center    │ · rounded-3xl shadow-xl          │
│ · Feature bullets (3)     │ · Decorative line at top         │
│ · Copyright bottom        │ · Icon + title + subtitle        │
│                           │ · Form fields (ng-content)       │
│ Decorative elements:      │ · Language switcher at bottom    │
│ · Background image        │                                  │
│ · 3 gold radial glows     │                                  │
└───────────────────────────┴──────────────────────────────────┘
```

**Left Panel Details:**

- Background image `home.webp` at `opacity-50`, overlaid with gradient fade
- 3 ambient radial gradients using `rgba(242, 183, 73, ...)` at varying opacities
- Logo: `brightness-0 invert opacity-80` (white silhouette)
- Headline: `text-xl font-semibold text-surface-0 tracking-tight` (Outfit sans-serif, not Playfair)
- Subtitle: `text-surface-400 text-sm`
- Feature bullets: `text-surface-300 text-sm`, gold dot `bg-primary-500/50`
- Copyright: `text-surface-100 tracking-widest uppercase`

### Mobile / Tablet Layout (< 1024px)

- Full-screen `bg-surface-50`
- No left panel — goes straight to form
- White card: `rounded-3xl shadow-xl border border-surface-200`
- Card max width: `max-w-[90%] sm:max-w-md lg:max-w-lg`

### Auth Form Card

```html
<div class="bg-surface-0 rounded-3xl shadow-xl border border-surface-200 relative overflow-hidden">
  <app-decorative-line />
  <div class="p-6 pt-8">
    <!-- Icon Container -->
    <div
      class="w-12 h-12 lg:w-14 lg:h-14 bg-surface-50 border border-surface-200
                rounded-2xl mx-auto mb-2 lg:mb-3 flex items-center justify-center shadow-xs"
    >
      <i class="pi pi-{{ icon }} text-2xl lg:text-3xl text-primary-600"></i>
    </div>
    <!-- Title + Subtitle -->
    <!-- Form (ng-content) -->
    <!-- Language Switcher -->
  </div>
</div>
```

> **Note:** The auth icon container uses `bg-surface-50 border-surface-200` (neutral), not primary tints.

### Auth Form Inputs

All auth inputs are wrapped in `<p-floatlabel variant="on" class="child-input-luxury">` which applies the luxury input style (see Section 4).

### Language Switcher

Bottom of auth card. Uses `<p-button>` with `severity="primary"` for active language and `severity="secondary" variant="text"` for others. Each button shows a flag image + native language label.

---

## 8. Component Library

### Page Header — `<app-page-header>`

Every content page starts with this component. Located in `shared/ui/page-header/`.

```html
<app-page-header [title]="t('page.title')" [subtitle]="t('page.subtitle')">
  <ng-template #actions>
    <p-button label="Yeni Ürün" icon="pi pi-plus" (onClick)="openCreate()" />
  </ng-template>
</app-page-header>
```

- Title: `text-xl sm:text-2xl font-semibold text-surface-900`
- Subtitle: `text-surface-500 text-sm mt-1`
- Actions: right-aligned on `sm:`, full-width below
- Layout: `flex flex-col sm:flex-row items-start sm:items-center justify-between gap-3`

### Dialog Header — `<app-dialog-header>`

Used inside PrimeNG dialogs. Located in `shared/ui/dialog-header/`.

```html
<app-dialog-header [title]="'Ürün Ekle'" [subtitle]="'Yeni ürün oluşturun'" [editMode]="false" />
```

- Icon: gradient container `bg-linear-to-tr from-primary-600 to-primary-400` with `shadow-lg shadow-primary-500/20 ring-1 ring-white/40`
- Icon auto-selects: `pi-plus` for create, `pi-pencil` for edit (via `editMode` input)
- Title: `text-xl font-bold text-slate-900 tracking-tight` ⚠️ Known deviation: uses raw `slate` instead of `text-surface-900` (see [Future Considerations](#17-future-considerations))
- Subtitle: `text-sm font-medium text-slate-500` ⚠️ Known deviation: uses raw `slate` instead of `text-surface-500` (see [Future Considerations](#17-future-considerations))

### Summary Card — `<app-summary-card>`

Metric cards for dashboards. Located in `shared/ui/summary-card/`.

```html
<app-summary-card [data]="{ title: 'Toplam Ürün', value: 142, icon: 'pi-box', iconColor: 'blue' }" />
```

- Container: `bg-surface-0 rounded-xl shadow-sm border border-surface-200 p-4 sm:p-5 hover:shadow-md transition-shadow`
- Title: `text-surface-500 text-xs sm:text-sm font-medium`
- Value: `text-2xl sm:text-3xl font-bold text-surface-800`
- Icon container: `w-10 h-10 sm:w-12 sm:h-12 rounded-xl` with Tailwind color from `TAILWIND_COLOR_CLASSES` map
- Optional badge (trend indicator) or subtitle

### Chart Card — `<app-chart-card>`

Wraps PrimeNG `<p-chart>` with consistent styling. Located in `shared/ui/chart-card/`.

- Supports line, bar, doughnut, pie chart types
- Container: `bg-white rounded-xl shadow-sm border border-slate-200` ⚠️ Known deviation: uses raw `white`/`slate` instead of `bg-surface-0 border-surface-200` (see [Future Considerations](#17-future-considerations))
- Title: `text-base sm:text-lg font-semibold text-slate-800` ⚠️ Known deviation: uses raw `slate` instead of `text-surface-800` (see [Future Considerations](#17-future-considerations))
- Subtitle: `text-slate-500 text-xs sm:text-sm` ⚠️ Known deviation: uses raw `slate` instead of `text-surface-500` (see [Future Considerations](#17-future-considerations))
- Chart area: `h-64 sm:h-80 p-3 sm:p-4`

### Decorative Line — `<app-decorative-line>`

Thin gradient line at top of cards. Located in `shared/components/decorative-line/`.

```html
<app-decorative-line />
<!-- Default: amber/gold -->
<app-decorative-line color="error" />
<!-- Red -->
<app-decorative-line color="success" />
<!-- Green -->
```

| Color       | Gradient                                       |
| ----------- | ---------------------------------------------- |
| _(default)_ | `from-amber-600 via-yellow-400 to-amber-600`   |
| `error`     | `from-red-600 via-red-400 to-red-600`          |
| `warn`      | `from-yellow-600 via-yellow-400 to-yellow-600` |
| `info`      | `from-blue-600 via-blue-400 to-blue-600`       |
| `success`   | `from-green-600 via-green-400 to-green-600`    |
| `help`      | `from-purple-600 via-purple-400 to-purple-600` |

Positioned `absolute top-0 left-0 w-full h-1`. Parent must have `relative overflow-hidden`.

### Exchange Rate Bar — `<app-exchange-rate-bar>`

Displays live rate pills (Gold, Silver, Fiat). Located in `shared/components/exchange-rate-bar/`.

- Container: `bg-surface-50 border border-surface-100 rounded-xl px-3 py-2`
- Each pill: `px-2.5 py-1 rounded-lg border` with color-coded dot (green=healthy, amber=fallback, red=invalid)
- Skeleton loading state via `<p-skeleton>`
- Timestamp: `text-xs text-surface-400 ml-auto tabular-nums`

### Field Errors — `<app-field-errors>`

Inline validation message for form fields. Located in `shared/components/field-errors/`.

```html
<app-field-errors for="email" [label]="t('emailLabel')" />
```

Uses PrimeNG `<p-message severity="error" size="small" variant="simple">`.

### Cards

```html
<!-- Standard page card -->
<div class="bg-surface-0 border border-surface-200 rounded-xl shadow-sm p-5">
  <!-- Hover-interactive card -->
  <div
    class="bg-surface-0 border border-surface-200 rounded-xl p-5
            hover:shadow-md hover:border-primary-300 transition-all"
  >
    <!-- Auth card (prominent) -->
    <div class="bg-surface-0 rounded-3xl shadow-xl border border-surface-200 relative overflow-hidden"></div>
  </div>
</div>
```

**Rules:**

- Cards are always `bg-surface-0` (never `bg-white`)
- Border: `border border-surface-200`
- Radius: `rounded-xl` for data cards, `rounded-3xl` for auth/prominent panels
- Shadows: `shadow-sm` default, `shadow-md` on hover, `shadow-xl` only for auth cards

### Buttons

Use PrimeNG `<p-button>` with severity:

| Severity    | When                       | Example                                         |
| ----------- | -------------------------- | ----------------------------------------------- |
| _(primary)_ | Primary action per page    | "Save", "Create", "Submit" — one per view       |
| `secondary` | Secondary / neutral action | "Cancel", "Back", filter buttons                |
| `danger`    | Destructive action         | "Delete", "Remove" — always behind confirmation |
| `warn`      | Caution action             | Exit impersonation                              |

For subtle/text-only controls (toolbar items, list item actions), use `variant="text"` — not a severity.

**Rules:**

- Maximum **one primary button** visible at a time per view
- Destructive buttons use `severity="danger"` — never style manually
- Never use raw Tailwind color classes in `styleClass` instead of severity

### Tables

All data tables use PrimeNG `<p-table>`:

```html
<p-table [value]="data()" [rowHover]="true" [loading]="loading()"></p-table>
```

Column patterns:

- Primary identifier: `font-medium text-surface-800`
- Secondary data: `text-surface-600`
- Status: `<p-tag>` with appropriate severity
- Actions: `text` severity buttons, icon-only on mobile

### Status Tags

```html
<p-tag severity="success" value="Aktif" />
<p-tag severity="warn" value="Askıda" />
<p-tag severity="danger" value="Pasif" />
<p-tag severity="info" value="Taslak" />
```

---

## 9. Helper Services

### ToastHelper

Injectable service (`core/services/toast.helper.ts`) wrapping PrimeNG `MessageService`:

```typescript
const toast = inject(ToastHelper);

toast.success("Ürün oluşturuldu");
toast.error("Bir hata oluştu");
toast.info("Bilgilendirme mesajı");
toast.warn("Dikkat");
toast.custom("contrast", "Özel mesaj");
toast.clear();
```

Default summaries are localized via `injectT()`.

### ConfirmDialogHelper

Signal-based confirmation dialog service (`core/services/confirm-dialog.helper.ts`):

```typescript
const confirm = inject(ConfirmDialogHelper);

confirm.confirmDelete(() => this.api.deleteProduct(id), {
  onSuccess: () => this.reload(),
  confirmPhrase: "SİL", // optional type-to-confirm
});

confirm.confirmRemove(() => this.api.removeItem(id));
confirm.confirmUpdate(() => this.api.updateItem(id));
confirm.confirmCreate(() => this.api.createItem(data));
confirm.confirmAction(() => this.api.doSomething(), {
  /* custom config */
});
```

| Method          | Severity | Icon       | Use case           |
| --------------- | -------- | ---------- | ------------------ |
| `confirmDelete` | `error`  | `pi-trash` | Permanent deletes  |
| `confirmRemove` | `error`  | `pi-minus` | Unlink / remove    |
| `confirmUpdate` | `warn`   | `pi-check` | Risky updates      |
| `confirmCreate` | `info`   | `pi-plus`  | Create with review |
| `confirmAction` | custom   | custom     | Anything else      |

**Signals:** `visible`, `loading`, `config`, `canAccept` (computed from `confirmPhrase` match).

Features:

- Dialog stays open on error for retry
- Auto-shows success toast on completion
- `confirmPhrase` support on `confirmDelete` and `confirmRemove` — user must type the exact phrase to enable the accept button

---

## 10. Impersonation Banner

When a SuperAdmin impersonates a tenant, a warning banner appears:

- **Standard mode**: in the topbar center — `bg-orange-50 border-orange-200 rounded-xl`
- **Compact mode**: in the sidebar footer — same styling, compact layout
- Icon: `pi-eye text-orange-600`
- Text: `text-orange-900` (tenant name) + `text-orange-600` (impersonator name)
- Exit button: `severity="warn" variant="text" rounded`

---

## 11. Subscription Notifications

### Subscription Banner (`<app-subscription-banner>`)

Full-width `<p-message>` at top of content area with severity based on subscription state. Contains a payment button.

### Merged Notification Bell (`<app-notification-bell>`)

One bell icon/badge/popover for the whole app shell — folds together the subscription status alert and the transfer-request feed (formerly two separate bell icons, `SubscriptionNotifications` + `NotificationBell`). The badge combines both sources (`unreadCount() > 0 || subscriptionActive()`, so an active subscription warning is never hidden by zero unread transfers); the dot color escalates to the subscription severity when that section is showing. The popover renders the subscription `<p-message>` section on top (TenantAdmin only, gated on `SubscriptionStore.showNotification()`) and the scrollable transfer-notification list below it.

---

## 12. Spacing & Layout

### Container Width

| Context                  | Class                                 |
| ------------------------ | ------------------------------------- |
| Custom max width         | `max-w-9xl` (110rem)                  |
| Auth forms (right panel) | `max-w-[90%] sm:max-w-md lg:max-w-lg` |
| Narrow dialogs / panels  | `max-w-sm` or `max-w-md`              |

### Spacing Scale

| Gap                        | Space              | When                         |
| -------------------------- | ------------------ | ---------------------------- |
| Between page sections      | `gap-6` or `mb-8`  | Major sections               |
| Between cards in a grid    | `gap-4`            | Card grids                   |
| Inside a card              | `p-5`              | Standard card padding        |
| Inside a dense card        | `p-4`              | Summary cards, compact lists |
| Between form fields        | `gap-2` to `gap-3` | Auth forms (responsive)      |
| Between button group items | `gap-2`            | Toolbar, action groups       |
| Nav items                  | `gap-1.5`          | Sidebar menu                 |

---

## 13. Motion

KuyumSmart uses **restrained motion** — transitions signal state changes, not decorations.

| Element                | Transition                                        |
| ---------------------- | ------------------------------------------------- |
| Sidebar width collapse | `transition-[width] duration-300`                 |
| Topbar left offset     | `transition-[left] duration-300`                  |
| Main content margin    | `transition-[margin,padding-top] duration-300`    |
| Card hover shadow      | `transition-shadow` (150ms default)               |
| Card hover border      | `transition-all` — shadow + border color together |
| Nav item chevron       | `transition-transform duration-200`               |
| Sidebar toggle rotate  | `transition-all duration-1000`                    |
| Button press           | PrimeNG ripple (`ripple: true`)                   |

**Rules:**

- Duration 200–300ms for layout transitions
- No page-entry animations on data pages — let data load instantly
- Only use longer animations (400ms+) for deliberate UI moments like modals

---

## 14. Responsive Breakpoints

| Breakpoint       | Width    | Notes                                              |
| ---------------- | -------- | -------------------------------------------------- |
| Default (mobile) | < 640px  | Single column, full-width components               |
| `sm`             | ≥ 640px  | Side-by-side buttons, wider inputs                 |
| `md`             | ≥ 768px  | Base font drops to 14px, tablet layout             |
| `lg`             | ≥ 1024px | Auth split-screen, fixed sidebar, `isMobile=false` |
| `xl`             | ≥ 1280px | Wider padding available                            |

The `lg` breakpoint is the primary layout switch point: `NavigationStore.isMobile` signal tracks `matchMedia('(max-width: 1023px)')`.

---

## 15. Accessibility

- All interactive elements must have `aria-label` when icon-only
- Color alone never conveys meaning — always pair with text label or icon
- Focus: PrimeNG Aura theme handles `:focus-visible` ring
- Minimum touch target: `44px` on mobile
- Contrast: Never use `primary-300` or lighter text on white backgrounds — minimum `primary-600` for readable gold text
- Navigation `<nav>` elements use `aria-label="Ana navigasyon"`
- Auth form inputs use `autocomplete` attributes for browser autofill

---

## 16. Anti-patterns

| ❌ Do not                                                     | ✅ Instead                                 |
| ------------------------------------------------------------- | ------------------------------------------ |
| Use `bg-white`                                                | Use `bg-surface-0`                         |
| Use `text-slate-*` or `text-stone-*`                          | Use `text-surface-*`                       |
| Use `from-yellow-*` for primary gradients                     | Use `from-primary-*`                       |
| Add raw Tailwind color classes to PrimeNG button `styleClass` | Use `severity` prop                        |
| Apply `font-serif` to anything except auth left panel         | Serif is only for that one panel           |
| Use `shadow-xl` on data cards inside the app                  | `shadow-sm` default, `shadow-md` hover     |
| Hard-code gradient RGBA values outside the auth panel         | Use primary token variants                 |
| Create custom scrollbar styles                                | Browser defaults (no custom scrollbar CSS) |
| Use raw `MessageService` or `ConfirmationService`             | Use `ToastHelper` / `ConfirmDialogHelper`  |
| Use `constructor` injection in components                     | Use `inject()` function                    |

---

## 17. Error & Empty State Patterns

**Error:** `<p-message severity="error" styleClass="w-full">{{ t('page.loadError') }}</p-message>` — never raw colored divs.

**Empty state:**

```html
<div class="flex flex-col items-center justify-center py-12 gap-3">
  <i class="pi pi-inbox text-5xl text-surface-300"></i>
  <p class="text-surface-500 font-medium text-sm">{{ t('page.empty') }}</p>
</div>
```

Tokens: `text-surface-300` / `text-surface-500` — never `text-slate-*`.

---

## 18. Future Considerations

- **Dark mode expansion**: `ThemeService` and `.dark` class toggling are functional. Product detail page already uses `dark:` utilities with a live toggle. Expanding to the full app would require PrimeNG `darkModeSelector` activation (currently `'none'`) and auditing all custom CSS for dark token support.
- **Chart card token alignment**: `ChartCard` currently uses `bg-white` and `text-slate-*` instead of design tokens. Should migrate to `bg-surface-0` and `text-surface-*`.
- **Dialog header token alignment**: `DialogHeader` uses `text-slate-900` and `text-slate-500`. Should migrate to `text-surface-900` and `text-surface-500`.
- **Playfair Display usage**: Currently loaded via Google Fonts but not applied to any element in the codebase (`font-serif` class is never used). Could be introduced for a future marketing/landing page or removed to reduce font payload (~40KB).
- **Custom scrollbar**: No custom scrollbar styles exist. Could be added globally if the default browser scrollbar feels too prominent against the refined UI.
