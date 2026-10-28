import { computed, inject, Service } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { TurkeyCity } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';

/**
 * What the panel's pages choose from — the setup (kinds, stages, ready-made choices) and Turkey's places — read once
 * and shared, not once per page: moving between the list, the customers and an order asked the server for both on
 * every step.
 *
 * <p>Read on the first page of the panel that wants them, not at sign-in: a session that never opens the panel never
 * asks. Keyed on the user, as {@link LookupData} is, so starting or ending an impersonation reads the other shop's.</p>
 *
 * <p>The setup changes only on the settings page, and a page that changes it calls {@link reloadSetup}. Another tab's
 * change arrives when the order form comes back to the front (`OrderEntry`).</p>
 */
@Service()
export class OrderTrackingLookups {
  private readonly api = inject(OrderTrackingService);
  private readonly session = inject(SessionStore);
  readonly #userId = computed(() => this.session.user()?.id ?? null);

  private readonly setupResource = rxResource({
    params: () => ({ user: this.#userId() }),
    stream: () => this.api.getOrderTrackingSetup(),
  });

  // The same list for every shop, built into the server — only signing in as someone else asks again.
  private readonly placesResource = rxResource({
    params: () => ({ user: this.#userId() }),
    stream: () => this.api.getTurkeyPlaces(),
  });

  /** The shop's setup; null while it is on its way or failed. */
  readonly setup = valueOr(this.setupResource, null);

  /** Turkey's provinces with their districts; empty while they are on their way. */
  readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);

  /** Read the setup again, after a change to it. */
  reloadSetup(): void {
    this.setupResource.reload();
  }
}
