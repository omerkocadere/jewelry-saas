import { Component, input } from '@angular/core';
import { StatAccent } from '../stat-card/stat-accent';
import { StatCard } from '../stat-card/stat-card';
import { StatIcon } from '../stat-card/stat-icon';

/**
 * The dashboard's metric tile: a muted title over whatever is projected, and an icon badge, on a
 * tinted ground.
 *
 * **Every tile has a colour, and the colour is a verdict.** The tint says what the reading did — the
 * caller decides — and the text stays in the page's own colour (`StatCard`'s `plainText`), so the
 * figure is still the brightest thing on the tile. The default is `info`: a reading with nothing to
 * conclude from it. Colour is never a way to tell two tiles apart; the title does that.
 *
 * The shell knows nothing of what it holds: {@link SummaryCard} projects a number into it, and that
 * is its one caller today — kept apart because the layout (a title on its own line, the icon beside
 * whatever is projected) is not a fact about numbers. A dashboard tile that is a
 * state rather than a reading — the platform's overdue and suspended subscription counts — still takes
 * this shell and colours only its ground, through `SummaryCardData.accent`. `StatCard` alone is for the
 * cards that colour their words as well, outside the dashboards: what a customer owes, the day
 * summary's count of fişler with no profit computed.
 */
@Component({
  selector: 'app-metric-tile',
  imports: [StatCard, StatIcon],
  template: `
    <app-stat-card #sc="statCard" [color]="accent()" plainText>
      <!-- The title owns its own full-width line, and everything else — figure, badge, icon — sits on
           the one below. Sharing a line with the icon, a long title ("Satılan has altın (Bu hafta)")
           wrapped to three lines inside two thirds of the card while the icon held the rest of the
           width empty beside it. -->
      <p class="text-sm font-medium text-muted-color mb-2">{{ title() }}</p>

      <!-- Top-aligned, deliberately: tiles in one row carry different amounts of text, and bottom
           alignment spent the difference as a hole between the short tile's title and its figure. -->
      <div class="flex items-center justify-between gap-2">
        <div class="min-w-0">
          <ng-content />
        </div>

        <app-stat-icon
          [icon]="icon()"
          [classes]="sc.classes()"
          class="w-9 h-9 sm:w-10 sm:h-10 shrink-0"
        />
      </div>
    </app-stat-card>
  `,
})
export class MetricTile {
  readonly title = input.required<string>();
  readonly icon = input.required<string>();
  readonly accent = input<StatAccent>('info');
}
