import { definePreset } from '@primeuix/themes';
import Aura from '@primeuix/themes/aura';

/**
 * The KuyumSmart theme.
 *
 * Deliberately tiny. Aura defines every token as `light-dark(lightValue, darkValue)`, so anything we
 * don't override is already correct in both colour schemes. An override is a token that stops
 * tracking upstream, so each one below has to earn its place by fixing something measurably wrong.
 *
 * **Built-in palettes only — no raw hex lives here or anywhere else in the app.** PrimeNG's 22
 * primitive palettes carry the same values as Tailwind's defaults, so `{amber.500}` and Tailwind's
 * `amber-500` are the same colour. One palette, two syntaxes.
 */
export const KuyumPreset = definePreset(Aura, {
  semantic: {
    /**
     * Gold is the brand; `amber` is the built-in that carries it (Aura's own default is `emerald`).
     * Mapping the whole ramp rather than a single stop keeps `primary.color`, `hoverColor` and
     * `activeColor` tracking Aura's scheme-aware defaults instead of freezing them here.
     */
    primary: {
      50: '{amber.50}',
      100: '{amber.100}',
      200: '{amber.200}',
      300: '{amber.300}',
      400: '{amber.400}',
      500: '{amber.500}',
      600: '{amber.600}',
      700: '{amber.700}',
      800: '{amber.800}',
      900: '{amber.900}',
      950: '{amber.950}',

      /**
       * The one override we can't avoid. Aura ships `light-dark(#ffffff, {surface.900})`, and white
       * on gold is unreadable in *both* schemes — measured 2.15:1 on `amber.500` (light) and 1.67:1
       * on `amber.400` (dark), against a 4.5:1 bar.
       *
       * `amber.950` clears it in both without needing a `light-dark()` split: 6.97:1 and 8.97:1.
       * So gold buttons carry near-black labels. That is intentional — don't "fix" it to white.
       */
      contrastColor: '{amber.950}',
    },
  },

  /**
   * App-level tokens PrimeNG has no opinion on. Each reaches Tailwind as a utility through the
   * `@theme inline` bridge in `styles.css`, and each is `light-dark()` so it follows the scheme the
   * same way every built-in token does.
   */
  extend: {
    app: {
      /** The surface behind panels. PrimeNG has `content.background` but nothing for the page. */
      page: {
        background: 'light-dark({surface.50}, {surface.950})',
      },

      /**
       * Accent colours for text, icons and tints — the brand and the five alert states.
       *
       * These exist because a numbered palette stop is a *fixed tone*: `primary.700` reads well on a
       * light surface and disappears on a dark one (6.47:1 vs 2.10:1 on `content.hoverBackground`),
       * while `primary.400` does the reverse. Writing the pair inline as `text-primary-700
       * dark:text-primary-400` works, but then every call site names two stops and the app carries a
       * second mechanism for something `light-dark()` already solves. One token per intent instead:
       * the stops are chosen once, here, and `text-accent-warn` is the only thing a template says.
       *
       * `-600`/`-700` light and `-400` dark; every pair clears AA on both page and panel surfaces.
       */
      accent: {
        primary: 'light-dark({primary.700}, {primary.400})',
        error: 'light-dark({red.600}, {red.400})',
        warn: 'light-dark({orange.600}, {orange.400})',
        info: 'light-dark({blue.600}, {blue.400})',
        success: 'light-dark({green.600}, {green.400})',
        help: 'light-dark({purple.600}, {purple.400})',
      },

      /**
       * The tinted-panel background that goes behind an `accent-*` text/icon (a table row's state,
       * a dashboard alert, a badge) — never a bare opacity suffix at the call site (`bg-accent-warn/10`).
       * That leaves the percentage to whoever writes the next call site, and light and dark need
       * different math to read the same weight, not one flat number: verified against PrimeNG's own
       * Message component, which does exactly this split — light mode takes the palette's already-pale
       * `.50` stop at near-full opacity (never actually translucent), dark mode mixes the `.400` stop
       * down to 16%. `accentSurface` is that pair, precomputed once per colour instead of guessed at
       * each of the app's 20-odd tinted panels.
       */
      accentSurface: {
        primary:
          'light-dark(color-mix(in srgb, {primary.50}, transparent 5%), color-mix(in srgb, {primary.400}, transparent 84%))',
        error:
          'light-dark(color-mix(in srgb, {red.50}, transparent 5%), color-mix(in srgb, {red.400}, transparent 84%))',
        /**
         * Yellow, not orange. PrimeNG's own severity system isn't one hue per state — Button, Tag
         * and Badge all render `warn` in orange (`aura-compat/button`: `background:
         * light-dark({orange.500}, {orange.400})`), but Message — the tinted-*panel* reference this
         * whole family is modeled on — renders `warn` in yellow (`aura-compat/message`: `background:
         * light-dark(color-mix(in srgb,{yellow.50}, transparent 5%), color-mix(in srgb,
         * {yellow.500}, transparent 84%))`). Orange at 16% over a near-black dark panel
         * (`{surface.900}`) composites to a muddy coffee-brown (#3c2c20) — there's too little light
         * left in the mix for the hue to read as a warning colour at all. Yellow at the same 16%
         * still lands dark (16%-over-near-black always will), but reads as a warm olive/mustard
         * instead of brown (#3a3118) — the same distinction PrimeNG draws between a solid warn chip
         * and a warn banner. `accent.warn` stays orange: every standalone use (icons, dots, table
         * cells) matches Button/Tag/Badge, and orange text still clears AA on this bg (5.68:1 dark,
         * measured against `{orange.400}`).
         */
        warn: 'light-dark(color-mix(in srgb, {yellow.50}, transparent 5%), color-mix(in srgb, {yellow.400}, transparent 84%))',
        info: 'light-dark(color-mix(in srgb, {blue.50}, transparent 5%), color-mix(in srgb, {blue.400}, transparent 84%))',
        success:
          'light-dark(color-mix(in srgb, {green.50}, transparent 5%), color-mix(in srgb, {green.400}, transparent 84%))',
        help: 'light-dark(color-mix(in srgb, {purple.50}, transparent 5%), color-mix(in srgb, {purple.400}, transparent 84%))',
      },

      /**
       * The border that pairs with `accentSurface` — a distinct stop (not a fraction of the same
       * background) so it reads as an edge instead of blending into the tint, same two-stop split
       * PrimeNG's Message uses for its own border.
       */
      accentSurfaceEdge: {
        primary: 'light-dark({primary.200}, color-mix(in srgb, {primary.700}, transparent 64%))',
        error: 'light-dark({red.200}, color-mix(in srgb, {red.700}, transparent 64%))',
        /** Follows `accentSurface.warn` to yellow — an edge has to stay in its own surface's hue. */
        warn: 'light-dark({yellow.200}, color-mix(in srgb, {yellow.700}, transparent 64%))',
        info: 'light-dark({blue.200}, color-mix(in srgb, {blue.700}, transparent 64%))',
        success: 'light-dark({green.200}, color-mix(in srgb, {green.700}, transparent 64%))',
        help: 'light-dark({purple.200}, color-mix(in srgb, {purple.700}, transparent 64%))',
      },

      /**
       * Categorical colours — six more hues for things that need to look *different from each
       * other* (category chips, store tags) but carry no success/warn/error meaning. Kept out of
       * `accent` on purpose: mixing "this state is bad" red with "this is just category #3" red
       * would make every alert in the app suspect. Stops picked the same way as `accent` — each
       * verified at 4.5:1 (WCAG AA) against both `bg-page` and `bg-content` in light, and against
       * both in dark at `.400`; `indigo`/`pink`/`fuchsia`/`teal`/`cyan`/`lime` needed `.700` in
       * light (`.600` fell short on at least one surface — e.g. pink.600 is 4.39:1 on `bg-page`,
       * under the 4.5 bar), `indigo.600` was the one exception that already cleared both.
       */
      category: {
        teal: 'light-dark({teal.700}, {teal.400})',
        cyan: 'light-dark({cyan.700}, {cyan.400})',
        indigo: 'light-dark({indigo.600}, {indigo.400})',
        pink: 'light-dark({pink.700}, {pink.400})',
        fuchsia: 'light-dark({fuchsia.700}, {fuchsia.400})',
        lime: 'light-dark({lime.700}, {lime.400})',
      },

      /** Same tinted-panel pair as `accentSurface`/`accentSurfaceEdge`, for the `category` colours. */
      categorySurface: {
        teal: 'light-dark(color-mix(in srgb, {teal.50}, transparent 5%), color-mix(in srgb, {teal.400}, transparent 84%))',
        cyan: 'light-dark(color-mix(in srgb, {cyan.50}, transparent 5%), color-mix(in srgb, {cyan.400}, transparent 84%))',
        indigo:
          'light-dark(color-mix(in srgb, {indigo.50}, transparent 5%), color-mix(in srgb, {indigo.400}, transparent 84%))',
        pink: 'light-dark(color-mix(in srgb, {pink.50}, transparent 5%), color-mix(in srgb, {pink.400}, transparent 84%))',
        fuchsia:
          'light-dark(color-mix(in srgb, {fuchsia.50}, transparent 5%), color-mix(in srgb, {fuchsia.400}, transparent 84%))',
        lime: 'light-dark(color-mix(in srgb, {lime.50}, transparent 5%), color-mix(in srgb, {lime.400}, transparent 84%))',
      },

      categorySurfaceEdge: {
        teal: 'light-dark({teal.200}, color-mix(in srgb, {teal.700}, transparent 64%))',
        cyan: 'light-dark({cyan.200}, color-mix(in srgb, {cyan.700}, transparent 64%))',
        indigo: 'light-dark({indigo.200}, color-mix(in srgb, {indigo.700}, transparent 64%))',
        pink: 'light-dark({pink.200}, color-mix(in srgb, {pink.700}, transparent 64%))',
        fuchsia: 'light-dark({fuchsia.200}, color-mix(in srgb, {fuchsia.700}, transparent 64%))',
        lime: 'light-dark({lime.200}, color-mix(in srgb, {lime.700}, transparent 64%))',
      },

      /**
       * A solid, full-strength background for a graphic marker that carries its own white label —
       * the "SOLD" / "RESERVED" stamp on a product photo. Deliberately **not** `light-dark()`: like
       * `--color-whatsapp`, a stamp is a fixed graphic, not a themed surface, so it must not shift
       * tone between schemes. The stop is chosen for white text specifically — `red.600` (the
       * `accent.error` stop) is only 4.83:1 with white, and `orange.600` (`accent.warn`) fails
       * outright at 3.56:1; `.700` clears white AA on both with real margin (6.47:1 / 5.18:1).
       */
      stamp: {
        error: '{red.700}',
        warn: '{orange.700}',
        /** `green.600` is only 3.30:1 with white — `.700` is the first stop that clears AA (5.02:1). */
        success: '{green.700}',
        /** The "TRASHED" stamp — neutral, so it borrows the fixed surface ramp rather than a hue. */
        secondary: '{surface.700}',
      },
    },
  },
});
