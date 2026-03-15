# KuyumSmart Design System

**Version 2.0 · Codename: "Atelier"**

---

## 1. Philosophy

KuyumSmart is a **premium B2B SaaS** serving professional jewelry merchants. The design language balances two seemingly opposing needs:

- **Data-dense efficiency** — tables, filters, dashboards, bulk operations
- **Elevated brand presence** — every touchpoint should feel like working inside a high-end atelier, not a generic back-office tool

The guiding metaphor is the **jeweler's workshop**: precise, curated, lit with warm gold-tinted light against a clean white surface. No ornamentation for its own sake — but no bare utilities either.

**Core principles:**

1. **Gold is earned** — Use primary (gold) sparingly: primary actions, brand marks, active states only. Never decorate with it.
2. **Depth through shadow, not color** — Cards float above the surface via shadow, not via colored backgrounds.
3. **Serif for moments, sans for data** — Playfair Display is reserved for brand headlines and luxury accent text only. Outfit handles all UI copy.
4. **White space is luxury** — Do not compress layouts. Dense tables already provide maximum information; all other UI should breathe.

---

## 2. Color Tokens

All color references in code **must** use the design-token names below — never raw Tailwind palette names (e.g. `text-slate-700`, `bg-yellow-500`).

### Primary — Luminous Gold

The brand color. Applied to interactive elements, active states, and brand accents.
Source palette: "Gold Jewelry" — warm amber-gold jewelry identity.

| Token         | Hex       | Usage                                            |
| ------------- | --------- | ------------------------------------------------ |
| `primary-50`  | `#fef8f0` | Subtle icon container background                 |
| `primary-100` | `#fdefd9` | Icon container border, hover tints               |
| `primary-200` | `#F2E3D5` | Soft warm bej tints (swatch 4)                   |
| `primary-300` | `#D9B391` | Secondary highlight, table row active (swatch 3) |
| `primary-400` | `#F8D08A` | Gradient lighter stop, subtle fills              |
| `primary-500` | `#F2B749` | **Base primary** — buttons, active nav, links    |
| `primary-600` | `#D99D55` | Link hover, text accents (swatch 2, darker)      |
| `primary-700` | `#BF8A3A` | Button hover/pressed, gradient endpoints         |
| `primary-800` | `#8C634A` | Dark amber-brown — deep accent (swatch 5)        |
| `primary-900` | `#5f3e2e` | **Button label text** — contrast color on gold   |
| `primary-950` | `#321f18` | Near-black brown, rarely used                    |

> **Button contrast:** `primary-900` (`#5f3e2e`) is used as `contrastColor` on all primary buttons because `#F2B749` yields only 1.80:1 against white. Dark text achieves ≈5.3:1.

### Surface — Cool Slate

All layouts, cards, and text are built from this scale.

| Token         | Hex       | Usage                                               |
| ------------- | --------- | --------------------------------------------------- |
| `surface-0`   | `#ffffff` | Cards, sidebar, modal backgrounds, form right-panel |
| `surface-50`  | `#f8fafc` | Page background, auth mobile background             |
| `surface-100` | `#f1f5f9` | Hover backgrounds, subtle dividers                  |
| `surface-200` | `#e2e8f0` | Borders, card borders, dividers                     |
| `surface-300` | `#cbd5e1` | Disabled state borders, scrollbar thumb             |
| `surface-400` | `#94a3b8` | Placeholder text, muted icons                       |
| `surface-500` | `#64748b` | Secondary text, subtitles                           |
| `surface-600` | `#475569` | Body text, table cell secondary                     |
| `surface-700` | `#334155` | Labels, captions                                    |
| `surface-800` | `#1e293b` | Primary text, headings in components                |
| `surface-900` | `#0f172a` | Display text, page titles                           |

### Semantic States

| Role    | Token family | Base hex  | When to use                                      |
| ------- | ------------ | --------- | ------------------------------------------------ |
| Success | `green-*`    | `#1d8f68` | Confirmations, published states, positive trends |
| Warning | `orange-*`   | `#cc8518` | Pending, approaching limits, caution alerts      |
| Danger  | `red-*`      | `#d94848` | Errors, destructive actions, overdue states      |
| Info    | `blue-*`     | `#3a7ab8` | Neutral info, help text callouts                 |

### Dark Luxury Panel (Auth Left Panel only)

| Role           | Value                                                  |
| -------------- | ------------------------------------------------------ |
| Background     | `#05060e` (brand dark — swatch 1)                      |
| Overlay fade   | `from-[#05060e] via-[#05060e]/10 to-[#05060e]/10`      |
| Heading text   | `text-white/85`                                        |
| Subtext        | `text-slate-400`                                       |
| Muted features | `text-slate-500`                                       |
| Gold bullet    | `rgba(242,183,73,0.50)` — `primary-500` at 50% opacity |
| Ring borders   | `rgba(242,183,73, 0.04–0.25)` — innermost is strongest |

> **Rule:** This dark palette is **only for auth pages**. The app shell always uses the cool-white surface scale.

---

## 3. Typography

### Fonts

| Font                                           | Variable                      | When                                                          |
| ---------------------------------------------- | ----------------------------- | ------------------------------------------------------------- |
| **Outfit** (weights 300–600)                   | `--font-sans` / `font-sans`   | **All UI copy** — labels, inputs, buttons, tables, paragraphs |
| **Playfair Display** (weights 400–600, italic) | `--font-serif` / `font-serif` | Brand headlines in dark panels, luxury accent text **only**   |

### Type Scale

| Role                          | Tailwind                                   | Pixels (desktop 14px) | Font                   |
| ----------------------------- | ------------------------------------------ | --------------------- | ---------------------- |
| Display / Auth panel headline | `clamp(1.85rem, 2.5vw, 2.35rem)`           | 26–33px               | **Serif, light (300)** |
| Page title                    | `text-2xl font-semibold`                   | 24px                  | Sans, 600              |
| Section heading               | `text-xl font-semibold`                    | 20px                  | Sans, 600              |
| Card title / Dialog title     | `text-lg font-semibold`                    | 18px                  | Sans, 600              |
| Body / Table cell             | `text-sm` (default)                        | 14px                  | Sans, 400              |
| Caption / Helper text         | `text-xs`                                  | 12px                  | Sans, 400              |
| Micro / Decorative labels     | `text-[0.67rem] tracking-widest uppercase` | 9–10px                | Sans, 400              |

### Letter Spacing Rules

- **All-caps micro labels**: `tracking-widest` (0.2em+)
- **Display serif headlines**: `tracking-[-0.01em]` (tight, editorial)
- **Page titles and headings**: Default (`tracking-normal`)
- **Never**: Uppercase body text or uppercase sans-serif data

---

## 4. Spacing & Layout

### Page Layout

The app shell creates three layout zones:

```
┌──────────┬──────────────────────────────────────┐
│          │  TOPBAR: h-16, glass effect          │
│ SIDEBAR  ├──────────────────────────────────────┤
│  w-64    │  CONTENT AREA                        │
│ (w-16    │  Padding: px-6 py-4                  │
│ collapsed│  Max width: max-w-9xl (110rem)       │
│          │  ml-64 (or ml-16 collapsed)          │
└──────────┴──────────────────────────────────────┘
```

### Container Width

| Context                  | Class                    |
| ------------------------ | ------------------------ |
| Standard page content    | `max-w-9xl mx-auto`      |
| Auth forms (right panel) | `max-w-md`               |
| Narrow dialogs / panels  | `max-w-sm` or `max-w-md` |
| Full-bleed sections      | `max-w-7xl mx-auto`      |

### Spacing Scale (use Tailwind spacing)

| Gap                        | Space             | When                         |
| -------------------------- | ----------------- | ---------------------------- |
| Between page sections      | `gap-6` or `mb-8` | Major sections               |
| Between cards in a grid    | `gap-4`           | Card grids                   |
| Inside a card              | `p-5`             | Standard card padding        |
| Inside a dense card        | `p-4`             | Summary cards, compact lists |
| Between form fields        | `gap-4`           | Login, register, any form    |
| Between button group items | `gap-2`           | Toolbar, action groups       |

---

## 5. Component Design Language

### Cards

```html
<!-- Standard page card -->
<div class="bg-surface-0 border border-surface-200 rounded-xl shadow-sm p-5">
  <!-- Hover-interactive card (e.g. quick actions) -->
  <div
    class="bg-surface-0 border border-surface-200 rounded-xl p-5
            hover:shadow-md hover:border-primary-300 transition-all"
  >
    <!-- Summary metrics card (see summary-card component) -->
    <div
      class="bg-surface-0 border border-surface-200 rounded-xl shadow-sm p-4 sm:p-5
            hover:shadow-md transition-shadow"
    ></div>
  </div>
</div>
```

**Rules:**

- Cards are always `bg-surface-0` (never `bg-white` directly)
- Border: `border border-surface-200`
- Radius: `rounded-xl` for general cards, `rounded-2xl` for dialogs/prominent panels
- Shadows: `shadow-sm` default, `shadow-md` on hover, `shadow-xl` only for modals/auth cards

### Icon Containers (inside cards)

```html
<!-- Primary gold icon container -->
<div class="w-11 h-11 rounded-lg bg-primary-100 flex items-center justify-center">
  <i class="pi pi-gem text-primary text-xl"></i>
</div>

<!-- Auth form icon container (slightly larger) -->
<div
  class="w-14 h-14 bg-primary-50 border border-primary-100 rounded-2xl
            flex items-center justify-center shadow-sm"
>
  <i class="pi pi-sign-in text-[22px] text-primary-500"></i>
</div>
```

### Buttons

Use PrimeNG `<p-button>` with severity:

| Severity            | When                       | Example                                         |
| ------------------- | -------------------------- | ----------------------------------------------- |
| _(default primary)_ | Primary action per page    | "Save", "Create", "Submit" — one per view       |
| `secondary`         | Secondary / neutral action | "Cancel", "Back", filter buttons                |
| `danger`            | Destructive action         | "Delete", "Remove" — always behind confirmation |
| `text`              | Subtle control             | Toolbar items, list item actions                |

**Golden rules:**

- Maximum **one primary button** visible at a time in a view
- Destructive buttons `severity="danger"` — never style them manually
- Never use raw Tailwind color classes in `styleClass` instead of severity

### Tables

All data tables use `<p-table>` with:

```html
<p-table [value]="data()" [rowHover]="true" [loading]="loading()"></p-table>
```

Standard columns follow this pattern:

- Primary identifier (code, name): `font-medium text-surface-800`
- Secondary data: `text-surface-600`
- Status badges: `<p-tag>` with appropriate severity
- Actions: `text` buttons in the last column, icon-only on mobile

### Badges / Status Tags

```html
<!-- Use p-tag severity to convey status -->
<p-tag severity="success" value="Aktif" />
<p-tag severity="warning" value="Askıda" />
<p-tag severity="danger" value="Pasif" />
<p-tag severity="info" value="Taslak" />
```

---

## 6. Auth Pages

Auth pages (`/login`, `/register`) use the **split-screen Atelier layout** which differs completely from all other pages.

### Desktop Layout (lg breakpoint and above)

```
┌──────────────────────────┬──────────────────────────────────┐
│ DARK LUXURY PANEL (42%)  │ FORM PANEL (58%)                 │
│ bg: deep navy gradient   │ bg-surface-0 (pure white)        │
│                          │                                  │
│ · Logo top-left          │ · Centered form, max-w-md        │
│ · Serif headline center  │ · Icon + heading                 │
│ · Feature bullets        │ · Form fields (ng-content)       │
│ · Copyright bottom       │ · Language switcher              │
│                          │                                  │
│ Decorative elements:     │                                  │
│ · 2 gold radial glows    │                                  │
│ · Dot-grid texture       │                                  │
│ · 5 concentric rings     │                                  │
└──────────────────────────┴──────────────────────────────────┘
```

### Mobile / Tablet Layout (below lg)

- Full-screen light background (`bg-surface-50`)
- Subtle radial gold glow at top (5–7% opacity)
- Brand logo centered above the card
- Standard white card (`shadow-xl border-surface-200/75 rounded-3xl`)
- Decorative gradient line at card top (via `<app-decorative-line />`)

### Typography in Auth Left Panel

- **Headline**: Playfair Display, `font-light`, white/85, tight tracking
- **Gold text**: inline gradient or Tailwind color tokens from the primary scale
- **Subtext**: Outfit, `font-light`, `text-slate-400`
- **Features**: `text-slate-500`, `text-[0.73rem]`, bullet dot `rgba(226,186,107,0.50)`
- **Copyright**: `text-slate-700`, `tracking-widest`, `uppercase`, micro size

---

## 7. Global Utilities

These CSS utilities are defined in `styles.css` and are available globally:

| Class        | Effect                                                          |
| ------------ | --------------------------------------------------------------- |
| `font-serif` | Applies Playfair Display. Use only for luxury headline accents. |

### Scrollbar

All scrollbars are styled globally:

- Width: `5px` (vertical), `5px` (horizontal)
- Thumb: `surface-300` → `surface-400` on hover
- Track: transparent
- This gives a refined, barely-visible scrollbar that doesn't compete with content.

---

## 8. Motion

KuyumSmart uses **restrained motion** — transitions signal state changes, not decorations.

| Element                | Transition                                              |
| ---------------------- | ------------------------------------------------------- |
| Sidebar width collapse | `transition-[width] duration-300`                       |
| Topbar left offset     | `transition-[left] duration-300`                        |
| Card hover shadow      | `transition-shadow` (no duration class = 150ms default) |
| Card hover border      | `transition-all` — shadow + border color together       |
| Nav item expand        | PrimeNG default `transition-all`                        |
| Button press           | PrimeNG ripple handles this                             |

**Rules:**

- Duration 200–300ms for layout transitions
- No page-entry animations on data pages (tables, forms) — let data load instantly
- Only use longer animations (400ms+) for deliberate UI moments like modals opening

---

## 9. Page Header Component

Every content page starts with `<app-page-header>`. It creates a consistent entry point:

```html
<app-page-header [title]="t('productList.title')" [subtitle]="t('productList.subtitle')">
  <ng-template #actions>
    <p-button label="Yeni Ürün" icon="pi pi-plus" (onClick)="openCreate()" />
  </ng-template>
</app-page-header>
```

- Title: `text-2xl font-semibold text-surface-900`
- Subtitle: `text-sm text-surface-500 mt-1`
- Actions slot: right-aligned on `sm:` and above, full-width below

---

## 10. Responsive Breakpoints

| Breakpoint       | Width   | Notes                                      |
| ---------------- | ------- | ------------------------------------------ |
| Default (mobile) | < 640px | Single column, full-width components       |
| `sm`             | 640px+  | Side-by-side buttons, wider inputs         |
| `md`             | 768px+  | Font-size switches to 14px, tablet layout  |
| `lg`             | 1024px+ | Auth split-screen activates, sidebar fixed |
| `xl`             | 1280px+ | Wider auth panel padding (`p-16`)          |

---

## 11. Accessibility

- All interactive elements must have `aria-label` when icon-only
- Color alone never conveys meaning — always pair with text label or icon
- Focus visible: PrimeNG components handle `:focus-visible` via the Aura theme
- Minimum touch target: `44px` on mobile (ensure `p-button size="large"` for auth pages)
- Contrast: Never use `primary-300` or lighter text on white backgrounds — minimum `primary-600` for readable gold text

---

## 12. Anti-patterns (What NOT to do)

| ❌ Do not                                                                           | ✅ Instead                                 |
| ----------------------------------------------------------------------------------- | ------------------------------------------ |
| Use `bg-white`                                                                      | Use `bg-surface-0`                         |
| Use `text-slate-*` or `text-stone-*`                                                | Use `text-surface-*`                       |
| Use `from-yellow-*` for primary gradient                                            | Use `from-primary-*`                       |
| Add `styleClass` with raw color Tailwind classes to PrimeNG buttons                 | Use `severity` prop                        |
| Apply `font-serif` to body text or UI labels                                        | Serif is for brand/display only            |
| Use `shadow-xl` on data cards inside the app                                        | `shadow-sm` default, `shadow-md` hover max |
| Build a luxury or marketing section without reference to the Dark Luxury Panel spec | Use the auth panel token set               |
| Hard-code gradient values like `rgba(226,186,107,...)` outside the auth panel       | Use primary token variants                 |
