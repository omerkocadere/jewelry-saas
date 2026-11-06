import { Component, computed, input } from '@angular/core';
import type { DhlDoorGapDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { Tag } from 'primeng/tag';
import { CARRIER_TAG_PT } from './dhl-labels';
import { injectMoney } from './dhl-parcels/dhl-orders';

/**
 * What the orders a DHL parcel is tied to expected at the door, beside what DHL collected — drawn only while the two
 * differ (the server sends no gap otherwise, so it clears itself when the order is put right). It sits where a tied
 * parcel is read: the Kargolar list's tied rows and the order's drawer.
 *
 * <p>An amber tag, not a red one: it asks to be looked at, not acted on at once — the customer may have paid another way
 * and the order still says otherwise, or nobody collected it. Its hover says that in full, with the figures.</p>
 */
@Component({
  selector: 'app-dhl-door-gap',
  imports: [Tag],
  template: `
    <p-tag
      severity="warn"
      icon="pi pi-exclamation-triangle"
      [value]="text()"
      [pt]="tagPt"
      [attr.title]="hint()"
      [attr.aria-label]="hint()"
    />
  `,
})
export class DhlDoorGap {
  private readonly t = injectT();
  private readonly money = injectMoney();
  protected readonly tagPt = CARRIER_TAG_PT.wrap;

  readonly gap = input.required<DhlDoorGapDto>();

  private readonly figures = computed(() => ({
    ours: this.money(this.gap().orders),
    dhl: this.money(this.gap().dhl),
  }));
  protected readonly text = computed(() => this.t('orderTracking.dhl.gap.tag', this.figures()));
  protected readonly hint = computed(() => this.t('orderTracking.dhl.gap.hint', this.figures()));
}
