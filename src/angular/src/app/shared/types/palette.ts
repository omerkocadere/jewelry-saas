/**
 * The 22 built-in palette *names* carried by both PrimeNG and Tailwind.
 *
 * The names match; **the values do not**. PrimeNG's Aura primitives are still the Tailwind v3 hexes,
 * while Tailwind v4 rebuilt its ramps in OKLCH — `red-600` is `#dc2626` to PrimeNG and `#e7000b` to
 * Tailwind, and `orange-400` differs by more. So a name here is only meaningful together with the
 * system that resolves it: `var(--p-{name}-500)` reads PrimeNG's, `bg-{name}-500` reads Tailwind's.
 * Don't put the two side by side in one component and expect a match.
 */
export type PaletteColor =
  | 'slate'
  | 'gray'
  | 'zinc'
  | 'neutral'
  | 'stone'
  | 'red'
  | 'orange'
  | 'amber'
  | 'yellow'
  | 'lime'
  | 'green'
  | 'emerald'
  | 'teal'
  | 'cyan'
  | 'sky'
  | 'blue'
  | 'indigo'
  | 'violet'
  | 'purple'
  | 'fuchsia'
  | 'pink'
  | 'rose';
