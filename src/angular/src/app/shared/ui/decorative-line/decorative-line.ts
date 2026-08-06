import { Component, computed, input } from '@angular/core';
import { alertAppearance, type AlertSeverity } from '@core/constants';

/** Gradient accent line across the top of a card or dialog. Absolute — the parent must be relative. */
@Component({
  selector: 'app-decorative-line',
  template: `
    <div class="absolute top-0 left-0 w-full h-1 bg-linear-to-r" [class]="gradient()"></div>
  `,
})
export class DecorativeLine {
  /** Colour variant; omitted means the default gold accent. */
  readonly color = input<AlertSeverity>();

  protected readonly gradient = computed(() => alertAppearance(this.color()).gradient);
}
