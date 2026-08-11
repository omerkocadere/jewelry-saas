import { Component, computed, input } from '@angular/core';
import type { SalesReportDto, TenantReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { AlertFact, detectAlerts } from '../alert-rules';

/** One icon per rule. Colour is shared — none of the three is an error, all three are "look here". */
const RULE_ICONS: Record<AlertFact['rule'], string> = {
  lowStock: 'pi pi-arrow-down',
  deadStock: 'pi pi-box',
  slowdown: 'pi pi-chart-line',
};

/** The section each rule points at, so the strip doubles as a table of contents for what is wrong. */
const RULE_ANCHORS: Record<AlertFact['rule'], string> = {
  lowStock: 'stock-health',
  deadStock: 'stock-health',
  slowdown: 'sales-section',
};

/**
 * Zero to three lines at the top of the dashboard, each naming something worth looking at.
 *
 * The thresholds are not here — {@link detectAlerts} owns them and is unit-tested. This component
 * only turns a fired rule into a sentence, an icon and a link.
 */
@Component({
  selector: 'app-alert-strip',
  imports: [],
  templateUrl: './alert-strip.html',
})
export class AlertStrip {
  readonly inventory = input.required<TenantReportDto | null>();
  readonly sales = input.required<SalesReportDto | null>();

  protected readonly t = injectT();

  protected readonly alerts = computed(() =>
    detectAlerts(this.inventory(), this.sales()).map((fact) => ({
      rule: fact.rule,
      icon: RULE_ICONS[fact.rule],
      anchor: RULE_ANCHORS[fact.rule],
      message: this.t(`reports.alert.${fact.rule}`, fact.params),
    })),
  );
}
