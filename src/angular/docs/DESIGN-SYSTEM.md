# KuyumSmart Design System: "Modern Luxury SaaS"

## 1. Brand Identity & Philosophy

KuyumSmart is a premium SaaS platform for the luxury jewelry industry. The design language is inspired by top-tier brands like Cartier and Tiffany. It completely avoids generic software aesthetics, while still being a **functional, data-dense B2B SaaS** — not a jewelry showcase website.

**Keywords:** Elegant, Clean, Breathable, Trusted, Premium.

## 2. Typography

- **Body & UI (Buttons, Menus, Data):** `Outfit` (Sans-Serif) — clean, geometric, perfectly legible at small sizes.
- **Special Accents (optional, selective use):** `Playfair Display` (Serif) — reserved for brand moments only, via `font-serif` class. Not applied globally to headings.

## 3. Color Palette

### Primary — Luminous Gold

Warm, bright gold used for primary actions, active states, and brand accents. Not dark/muted — it should glow on screen.

| Stop  | Value     | Role             |
| ----- | --------- | ---------------- |
| `50`  | `#fefdfa` | Faintest tint    |
| `300` | `#f4e4c2` | Subtle highlight |
| `500` | `#e2ba6b` | **Base accent**  |
| `700` | `#be812b` | Hover / pressed  |
| `900` | `#825324` | Deep gold        |

### Surface & Neutral — Slate (Cool White)

Clean, crisp blue-gray scale that makes gold and semantic colors pop. Feels like a lit gallery display case.

| Stop  | Value     | Role                              |
| ----- | --------- | --------------------------------- |
| `0`   | `#ffffff` | Cards, sidebar, modal backgrounds |
| `50`  | `#f8fafc` | Page background                   |
| `200` | `#e2e8f0` | Borders, dividers                 |
| `500` | `#64748b` | Muted / secondary text            |
| `900` | `#0f172a` | Main text                         |

### Layout Separation

- **Sidebar:** solid `surface-0` (`#ffffff`) with `border-r border-surface-200` — no glassmorphism opacity bleeding.
- **Page background:** `surface-50` (`#f8fafc`) — clean, neutral, slightly cool.

## 4. Spacing & Composition

- _Shadow:_ Default surfaces use `shadow-sm` — luxury through space, not decoration. Larger shadows (e.g. `shadow-md`–`shadow-xl`) are reserved for high-emphasis surfaces only, such as auth/hero cards.
- _Border Radius:_ `0.75rem` for cards/panels, `0.375rem` for small elements.
- _Padding:_ Generous. Data should rest, not crowd.

## 5. System Colors (Semantic States)

Visible and clear without being alarming. Desaturated enough to respect the gold primary, yet readable as status indicators at a glance.

| Semantic    | Name         | Base (`500`) | Notes                          |
| ----------- | ------------ | ------------ | ------------------------------ |
| **Info**    | Medium Blue  | `#3a7ab8`    | Clear, professional steel blue |
| **Success** | Forest Green | `#1d8f68`    | Natural, readable, not neon    |
| **Warn**    | Amber        | `#cc8518`    | Warm, readable, not harsh      |
| **Danger**  | Muted Ruby   | `#d94848`    | Clear danger, not alarming     |
