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
    },
  },
});
