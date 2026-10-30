import { Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';
import { Message } from 'primeng/message';
import { HIGH_LABOR_SHARE, isHighLaborShare, type LaborShareRange } from '../labor-share';

/**
 * The line under a workmanship share's box when the share looks like a typo: allowed, but high enough
 * that the VAT on the invoice is the tenant's to pay out of its own pocket if it is wrong.
 *
 * <p>One component for the tenant's own share and for a fiş's, so the two boxes cannot disagree about
 * where "high" starts. Only a warning — a share over the bound is the form's error and is told by it,
 * so this draws nothing there.</p>
 */
@Component({
  selector: 'app-labor-share-warning',
  imports: [Message],
  template: `
    @if (high()) {
      <p-message severity="warn" size="small" data-testid="labor-share-high">
        {{ t('invoicing.rule.laborShareHigh', { limit }) }}
      </p-message>
    }
  `,
})
export class LaborShareWarning {
  protected readonly t = injectT();

  /** The share as typed in the box right now; null while it is empty. */
  readonly share = input.required<number | null>();

  /** The box's range, where it is not a fiş's or the tenant's — so a share its form takes is warned about. */
  readonly range = input<LaborShareRange>();

  protected readonly limit = HIGH_LABOR_SHARE;
  protected readonly high = computed(() => isHighLaborShare(this.share(), this.range()));
}
