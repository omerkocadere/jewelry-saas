import { Component, computed, input } from '@angular/core';
import type { DhlSuggestionDto, NameAgreement } from '@core/api/models';
import { injectT } from '@core/i18n';
import { Tag } from 'primeng/tag';
import type { TagSeverity } from 'primeng/types/tag';
import { injectMoney } from './dhl-orders';

const NAME_SEVERITY = {
  Same: 'success',
  Partial: 'warn',
  Near: 'warn',
  Different: 'danger',
} as const satisfies Record<NameAgreement, TagSeverity>;

/**
 * What an offer shares with the parcel, one chip a rule the automatic match asks for — the name (✓ the same words, ~ some
 * of them or a near spelling, ✗ none), the province, and the amount. An amount that differs names both figures ("biz 0 ₺,
 * DHL 1.500 ₺"): the person deciding needs the gap, not a cross.
 */
@Component({
  selector: 'app-dhl-agreement',
  imports: [Tag],
  template: `
    <span class="flex flex-wrap gap-1">
      @for (chip of chips(); track chip.label) {
        <p-tag [value]="chip.label" [severity]="chip.severity" />
      }
    </span>
  `,
})
export class DhlAgreement {
  protected readonly t = injectT();
  private readonly money = injectMoney();

  readonly suggestion = input.required<DhlSuggestionDto>();
  /** What DHL collected at the door for the parcel. */
  readonly doorAmount = input.required<number>();

  protected readonly chips = computed(() => {
    const offer = this.suggestion();
    const amount = offer.amountAgrees
      ? offer.orders.length > 1
        ? this.t('orderTracking.dhl.agree.sumYes', { sum: this.money(offer.ordersAmount) })
        : this.t('orderTracking.dhl.agree.amountYes')
      : this.t('orderTracking.dhl.agree.amountNo', {
          ours: this.money(offer.ordersAmount),
          dhl: this.money(this.doorAmount()),
        });
    return [
      {
        label: this.t(`orderTracking.dhl.agree.name.${offer.name}`),
        severity: NAME_SEVERITY[offer.name],
      },
      {
        label: this.t(
          offer.cityAgrees ? 'orderTracking.dhl.agree.cityYes' : 'orderTracking.dhl.agree.cityNo',
        ),
        severity: offer.cityAgrees ? 'success' : 'danger',
      },
      { label: amount, severity: offer.amountAgrees ? 'success' : 'danger' },
    ] satisfies { label: string; severity: TagSeverity }[];
  });
}
