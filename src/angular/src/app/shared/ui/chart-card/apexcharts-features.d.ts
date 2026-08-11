/**
 * ApexCharts ships no type declarations for its `features/*` entries — `package.json` gives every
 * chart-type entry (`./line`, `./bar`, `./pie`) a `types` field and omits it on `./features/*`.
 *
 * A bare `import 'apexcharts/features/legend'` did not care, but the `import()` expression that
 * `chart-card.ts` now uses to keep the library out of the eager bundle does: without this it fails
 * to compile with TS7016. The shorthand form is right here — these entries export nothing, they
 * register a feature onto the core class as a side effect.
 */
declare module 'apexcharts/features/legend';
declare module 'apexcharts/features/toolbar';
declare module 'apexcharts/features/exports';
