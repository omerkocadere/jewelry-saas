// The whole folder, no exceptions to remember, so nothing outside has to know how it is laid out.
//
// `ChartCard` and `AlertDialog` were once held out to keep their libraries off the initial bundle.
// The measurement that brought them back compared the emitted `main` file, which is indeed identical
// either way — but not its *static closure*, which the browser must fetch and evaluate first. On the
// built output `main` had two static imports totalling 2.14 MB raw, and the chart library was in one
// of them, because `app.ts` (eager) imports this barrel. Membership here is therefore not free: an
// export whose module statically pulls something large puts it on every cold page load.
// `ChartCard` now loads its library with a dynamic `import()`, so it costs the barrel nothing.
// Keep it that way — measure the closure, not the file.
export { AlertDialog } from './alert-dialog/alert-dialog';
export { CardHeader } from './card-header/card-header';
export { ChartCard } from './chart-card/chart-card';
// `ChartSeries` stays unexported: nothing outside `chart-card.ts` names it, and `ChartCardConfig` is
// the union callers actually build. `SingleSeriesConfig` was in that company until `heatmap` joined
// the union — a helper that builds one shape can no longer be typed `ChartCardConfig['type']`
// without accepting a type it cannot produce. The NG3004 trap that makes deleting a barrel entry
// dangerous applies to component classes reached through the alias, not to types — verified with a
// production build, not a `tsc` pass.
export type {
  ChartCardConfig,
  ChartDataPoint,
  HeatmapConfig,
  MultiSeriesConfig,
  SingleSeriesConfig,
} from './chart-card/chart-card';
export { AppDialog } from './dialog/dialog';
export { DecorativeLine } from './decorative-line/decorative-line';
export { FilterPanel } from './filter-panel/filter-panel';
export { FlagSelect } from './flag-select/flag-select';
export { ImagePreview } from './image-preview/image-preview';
export { LanguageSelect } from './language-select/language-select';
export { PageHeader } from './page-header/page-header';
// Plain Angular and one inline SVG — no library behind it at all.
export { StatCard } from './stat-card/stat-card';
export { StatIcon } from './stat-card/stat-icon';
export type { StatAccent } from './stat-card/stat-accent';
export { deltaBadge, SummaryCard } from './summary-card/summary-card';
export type { SummaryCardData } from './summary-card/summary-card';
// Only pulls primeng/tooltip — a directive with no heavy closure, so it costs the barrel nothing.
export { UserName } from './user-name/user-name';
export { WhatsappButton } from './whatsapp-button/whatsapp-button';
