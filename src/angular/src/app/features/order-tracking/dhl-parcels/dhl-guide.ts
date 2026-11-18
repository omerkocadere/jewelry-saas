import { formatDate } from '@angular/common';
import { Component, computed, inject, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { GuideDrawer } from '@shared/ui';
import { parseDay } from '@shared/utils/date-range';
import { OrderTrackingLookups } from '../order-tracking-lookups';

/** The rules, in the order a reader meets them: which rows are read, then how a parcel finds its order, then after. */
const SECTIONS = [
  'cutoff',
  'trackingNumberWins',
  'ikas',
  'whatsapp',
  'window',
  'onlyOpen',
  'onePerOrder',
  'sumIsSuggestion',
  'locked',
  'untied',
  'dismissed',
  'trendyol',
] as const;

/**
 * "Eşleştirme nasıl çalışır?" — every rule that decides whether a parcel ties itself, with its numbers. The cutoff day and
 * the window's days are the server's (the setup), never a second copy here, so the guide says what the server does; a
 * rule changed there changes its words here in the same commit.
 *
 * <p>The sections are projected rather than handed to the drawer by name: two of them carry a number, which a plain
 * section's text cannot take.</p>
 */
@Component({
  selector: 'app-dhl-guide',
  imports: [GuideDrawer],
  templateUrl: './dhl-guide.html',
})
export class DhlGuide {
  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);
  private readonly setup = inject(OrderTrackingLookups).setup;

  protected readonly sections = computed(() => {
    const dhl = this.setup()?.dhl;
    const params = {
      day: dhl?.lastRefusedShipDay
        ? formatDate(parseDay(dhl.lastRefusedShipDay), 'd MMMM y', this.locale)
        : '…',
      days: dhl?.matchWindowDays ?? '…',
    };
    return SECTIONS.map((section) => ({
      section,
      title: this.t(`orderTracking.dhl.guide.${section}Title`),
      body: this.t(`orderTracking.dhl.guide.${section}Body`, params),
    }));
  });
}
