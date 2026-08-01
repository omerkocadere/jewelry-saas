# KuyumSmart Design System

Data-dense, but it should feel like a high-end atelier rather than a back-office CRUD app:

1. **Gold is earned.** Primary actions, brand marks, active states. Never decoration.
2. **Depth comes from shadow, never from a colored background.**
3. **White space is the luxury.** Tables already carry the density; let everything else breathe.

---

## Which token

Colors are defined once in `KuyumPreset` (`app.config.ts`, extending PrimeNG Aura) and reach Tailwind
through the `tailwindcss-primeui` bridge. **Always write the token name, never a raw palette class.**

**Gold — `primary-*`**, anchored on `#F2B749`.

| Token                | Use for                                            |
| -------------------- | -------------------------------------------------- |
| `primary-500`        | The base — buttons, active nav, links              |
| `primary-600`        | Link hover, gold text (**the readable floor**)     |
| `primary-700`        | Button hover/pressed                               |
| `primary-800`        | Active nav text                                    |
| `primary-900`        | **Button label text** — the contrast color on gold |
| `primary-50/100/200` | Subtle backgrounds, hover tints, selection         |

> Gold on white is only 1.80:1, so button labels use dark `primary-900` (≈5.3:1). Don't "fix" this to
> white text. Same reason nothing lighter than `primary-600` may be gold text on a light surface.

**Neutrals — `surface-*`.** The number _is_ the decision:

| Token         | Use for                                      |
| ------------- | -------------------------------------------- |
| `surface-0`   | Cards, sidebar, modals, form panels          |
| `surface-50`  | Page background, input background            |
| `surface-100` | Hover background, active nav, subtle divider |
| `surface-200` | Borders                                      |
| `surface-300` | Disabled borders, empty-state icons          |
| `surface-400` | Placeholder text, muted icons                |
| `surface-500` | Secondary text, subtitles                    |
| `surface-600` | Body text                                    |
| `surface-700` | Labels, captions                             |
| `surface-800` | Primary text, headings, values               |
| `surface-900` | Page titles                                  |

**State colors** — `green` success · `orange` warning · `red` danger · `blue` info. Use the matching
PrimeNG `severity`, not the color class.

**Type** — **Outfit** for everything (`font-sans`). Playfair Display is loaded but applied nowhere.
Base size is responsive: 16px on mobile, **14px at ≥768px** for desktop data density. Page titles
`text-xl sm:text-2xl font-semibold`, body and table cells `text-sm`, captions `text-xs`.

---

## Never do

| ❌                                                 | ✅                                        |
| -------------------------------------------------- | ----------------------------------------- |
| `bg-white`                                         | `bg-surface-0`                            |
| `text-slate-*`, `text-stone-*`, `text-gray-*`      | `text-surface-*`                          |
| Raw Tailwind colors in a `<p-button>` `styleClass` | the `severity` prop                       |
| A destructive action fired without confirmation    | `severity="danger"` behind a confirm      |

Motion is restrained: 200–300ms for layout transitions, 400ms+ only for deliberate moments like
modals. Minimum touch target 44px on mobile. Color alone never carries meaning — pair it with text or
an icon.

---

## Error & empty states

A fixed standard — never invent an alternative.

**Error:** `<p-message severity="error" styleClass="w-full">{{ t('page.loadError') }}</p-message>`

**Empty:**

```html
<div class="flex flex-col items-center justify-center py-12 gap-3">
  <i class="pi pi-inbox text-5xl text-surface-300"></i>
  <p class="text-surface-500 font-medium text-sm">{{ t('page.empty') }}</p>
</div>
```

---

## Dark surfaces

**Dark mode is not on.** `ThemeService` and `.dark` toggling work and the product detail page uses
`dark:` utilities, but PrimeNG's `darkModeSelector` is `'none'` — `dark:` classes do nothing
elsewhere.

**The auth left panel is the only dark surface** (`#05060e` with gold ambient glows). Its palette
applies nowhere else; the app shell is always the cool-white surface scale.
