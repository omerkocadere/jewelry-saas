import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import type { SystemHealthDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { CardModule } from 'primeng/card';
import { TagModule } from 'primeng/tag';
import { healthStatusDisplay } from '../health-status-display';

/** The checks this card knows by name, and the i18n key each one's words live under. */
const KNOWN_CHECKS: Readonly<Record<string, string>> = {
  database: 'database',
  s3: 's3',
  'label-pdf': 'labelPdf',
  'rate-feed': 'rateFeed',
};

/**
 * The server's own health checks, one row each: what the check looks at, what it found, how long it
 * took — and, only when something is wrong, the check's own account of why.
 *
 * <p>The same checks `/healthz` answers in one word for monitors. A check this card does not know by
 * name still shows, under its registered name and without a purpose line.</p>
 */
@Component({
  selector: 'app-server-checks',
  imports: [CardModule, DatePipe, DecimalPipe, TagModule],
  templateUrl: './server-checks.html',
})
export class ServerChecks {
  readonly health = input.required<SystemHealthDto>();

  protected readonly t = injectT();

  protected readonly overall = computed(() => healthStatusDisplay(this.health().status, this.t));

  protected readonly rows = computed(() =>
    this.health().checks.map((check) => {
      const key = KNOWN_CHECKS[check.name];

      return {
        ...check,
        label: key ? this.t(`dashboard.serverChecks.${key}.name`) : check.name,
        purpose: key ? this.t(`dashboard.serverChecks.${key}.purpose`) : null,
        display: healthStatusDisplay(check.status, this.t),
        // A check's own words are technical and in English; a check that works has nothing to add.
        detail: check.status === 'Healthy' ? null : check.description,
      };
    }),
  );
}
