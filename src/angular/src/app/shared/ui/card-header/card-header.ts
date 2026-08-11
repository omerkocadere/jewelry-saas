import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/**
 * The heading inside a `p-card`'s `#header` template: a title, and a subtitle when there is one.
 *
 * Extracted because five cards had rolled their own copy of the same six lines — the two purity and
 * distribution tables, the supply table, the stock-age panel and `ChartCard` — and `ChartCard`'s own
 * template carried a comment reminding the reader to keep its heading matching "this page's tables".
 * A note telling people to keep markup in sync by hand is the duplication saying so out loud.
 *
 * Deliberately not PrimeNG's `#title`/`#subtitle` templates: those render at page-heading size, which
 * shouts over the chart or table the heading is labelling.
 *
 * `ranking-table` keeps its own header — it hosts a help popover trigger beside the title and a
 * computed leader sentence under it, which is a different component, not this one with options.
 */
@Component({
  selector: 'app-card-header',
  templateUrl: './card-header.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CardHeader {
  readonly title = input.required<string>();
  readonly subtitle = input<string>();
}
