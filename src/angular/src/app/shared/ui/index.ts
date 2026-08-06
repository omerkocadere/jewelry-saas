// The whole folder, no exceptions to remember, so nothing outside has to know how it is laid out.
// `ChartCard` and `AlertDialog` were held out to keep chart.js and PrimeNG off the initial bundle;
// measured, a barrel moves nothing — the login page downloads the same 3 MB either way.
export { AlertDialog } from './alert-dialog/alert-dialog';
export { ChartCard } from './chart-card/chart-card';
export type { ChartCardConfig, ChartDataPoint } from './chart-card/chart-card';
export { DecorativeLine } from './decorative-line/decorative-line';
export { DialogHeader } from './dialog-header/dialog-header';
export { FilterPanel } from './filter-panel/filter-panel';
export { FlagSelect } from './flag-select/flag-select';
export { ImagePreview } from './image-preview/image-preview';
export { PageHeader } from './page-header/page-header';
export { StatCard } from './stat-card/stat-card';
export { SummaryCard } from './summary-card/summary-card';
export type { SummaryCardData } from './summary-card/summary-card';
export { WhatsappButton } from './whatsapp-button/whatsapp-button';
