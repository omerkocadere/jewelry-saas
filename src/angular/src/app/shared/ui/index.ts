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
// A directive and two column rules — no library behind it.
export { CardGrid } from './card-grid/card-grid';
// Shared by the product and order lists. `primeng/select` and `primeng/checkbox` are already in the barrel's closure;
// the component itself is what it adds. Measured on the production build against importing it by file: initial total
// 367.14 kB → 367.67 kB transfer, `main` unchanged.
export { ColumnPicker } from './column-picker/column-picker';
export { injectColumnChoice } from './column-picker/column-choice';
export type { ColumnChoice, ColumnOption } from './column-picker/column-choice';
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
// A change drawn as arrow, figure and verdict — plain Angular, shared by the metric tile and the
// owner's panel so one screen never rounds or colours a change two ways.
export { DeltaBadge } from './delta-badge/delta-badge';
export { deltaReading } from './delta-badge/delta';
export type { DeltaReading } from './delta-badge/delta';
export { AppDialog } from './dialog/dialog';
// The two states every screen ends up drawing. `primeng/card` was already in the closure via
// FilterPanel; `primeng/message` is what LoadError adds to it. Measured on the production build
// before and after: `main` 97.40 kB either way, initial total 343.39 kB → 345.34 kB transfer.
// Two kilobytes for a shape every screen needs is the right trade — but it is not free, so do not
// add a third export whose module pulls a library without measuring again.
// The two help shapes. Neither adds anything to the barrel's static closure: `primeng/popover`
// already arrives with ChartCard and `primeng/drawer` with `@core/ui`'s scroll blocker, both of
// which are eager today. Measured as required by the note above, not assumed.
export { Explain } from './explain/explain';
export { closePopoverOnEscape } from './explain/popover-escape';
export { GuideDrawer } from './guide-drawer/guide-drawer';
export { EmptyState } from './empty-state/empty-state';
export { LoadError } from './load-error/load-error';
// Only pulls primeng/button, already in the barrel's closure.
export { ExportButton, timestampedFileName } from './export-button/export-button';
export { DecorativeLine } from './decorative-line/decorative-line';
// The SuperAdmin/multi-tenant filter set. Moved here from `features/products/` once the AI Studio
// library became a second feature needing them — two consumers is what earns `shared/`.
// These add `primeng/autocomplete` and `primeng/select` to the barrel's static closure, which lands
// on every cold page load (app.ts is eager and imports this barrel). Measured on the production
// build before and after the move: `main` 108.29 kB → 96.67 kB, initial total 200.46 kB → 188.84 kB
// — no cost, because only lazy features reference them and the bundler keeps them out of the entry.
// Measure again before adding a third.
export { EntityAutocomplete } from './entity-autocomplete/entity-autocomplete';
export { idBackedSelection } from './entity-autocomplete/entity-autocomplete';
export type { EntityOption, IdBackedSelection } from './entity-autocomplete/entity-autocomplete';
export { TenantAutocomplete } from './tenant-autocomplete/tenant-autocomplete';
export { UserAutocomplete } from './user-autocomplete/user-autocomplete';
export { UserFilter } from './user-filter/user-filter';
// `injectTenantUsers` travels with UserFilter rather than into a second shared folder: it exists to
// decide which of that component's two widgets to show, and one function is not worth a new folder.
export { injectTenantUsers } from './user-filter/tenant-users';
export type { TenantUsers } from './user-filter/tenant-users';
export { FilterPanel } from './filter-panel/filter-panel';
export { FlagSelect } from './flag-select/flag-select';
export { ImagePreview } from './image-preview/image-preview';
// `primeng/card` and `StatIcon` only — both already in the barrel's closure.
export { MetricTile } from './metric-tile/metric-tile';
// Only pulls primeng/button, already in the barrel's closure.
export { InfiniteScrollFooter } from './infinite-scroll-footer/infinite-scroll-footer';
export type { InfiniteScrollFooterState } from './infinite-scroll-footer/infinite-scroll-footer';
export { LanguageSelect } from './language-select/language-select';
export { PageHeader } from './page-header/page-header';
// A fiş's profit, read and printed one way wherever it appears — the fiş list and a drawer's history.
// Plain Angular over `@shared/money`, which the barrel's closure already holds (SummaryCard). Measured
// on the production build before and after: `main` 98.05 kB → 98.03 kB, initial total 350.52 kB →
// 350.80 kB transfer.
export { ProfitAmounts } from './profit-amounts/profit-amounts';
export { readDocumentEarning, readEarning } from './profit-amounts/earning';
export type { ShownEarning } from './profit-amounts/earning';
// Plain Angular and one inline SVG — no library behind it at all.
export { StatCard } from './stat-card/stat-card';
export { StatIcon } from './stat-card/stat-icon';
export type { StatAccent } from './stat-card/stat-accent';
export { deltaBadge, SummaryCard } from './summary-card/summary-card';
export type { SummaryCardData } from './summary-card/summary-card';
// Only pulls primeng/tooltip — a directive with no heavy closure, so it costs the barrel nothing.
export { UserName } from './user-name/user-name';
export { WhatsappButton } from './whatsapp-button/whatsapp-button';
export {
  SUPPORT_WHATSAPP_NUMBER,
  whatsappSupportUrl,
  whatsappUrl,
} from './whatsapp-button/whatsapp-support';
