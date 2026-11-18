import { DatePipe } from '@angular/common';
import { Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';
import { whatsappUrl } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Tag } from 'primeng/tag';

/** A fortnight — enough notice to order something in, short enough that the card stays a shortlist. */
const WINDOW_DAYS = 14;

/**
 * Whose birthday or anniversary is coming up, on the home screen.
 *
 * In this trade that is not a nicety: a birthday is the single biggest reason someone walks into a
 * jeweler's, and a date nobody is reminded of is a sale nobody knows was missed. The card is one tap
 * from the conversation — the WhatsApp button is the whole point of it.
 *
 * Renders nothing at all when the fortnight is empty. A permanently visible "no upcoming dates" panel
 * on the home screen trains people to stop looking at the place the reminder appears.
 */
@Component({
  selector: 'app-upcoming-dates-card',
  imports: [DatePipe, RouterLink, ButtonDirective, Card, Tag],
  templateUrl: './upcoming-dates-card.html',
})
export class UpcomingDatesCard {
  private readonly api = inject(CounterpartiesService);
  private readonly session = inject(SessionStore);
  protected readonly t = injectT();

  // Only for a tenant's own people: the endpoint is `AnyTenantRolePolicy`, and a SuperAdmin on the home
  // screen was refused with a 403 — an "Erişim Engellendi" toast on every visit, for a card with no
  // customers to show. Asked again when the session changes, so an impersonation gets its card.
  private readonly resource = rxResource({
    params: () => (this.session.hasTenantRole() ? { days: WINDOW_DAYS } : undefined),
    stream: ({ params }) => this.api.getUpcomingSpecialDates({ Days: params.days }),
  });

  protected readonly dates = valueOr(this.resource, []);

  protected whatsappFor(phone: string | null | undefined, name: string): string | null {
    return phone ? whatsappUrl(phone, this.t('customer.birthdayMessage', { name })) : null;
  }
}
