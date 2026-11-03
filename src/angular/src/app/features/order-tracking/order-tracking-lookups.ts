import { computed, inject, Service } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { OrderTrackingSetupDto, TurkeyCity } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { valueOr } from '@core/utils/resource-value';

/**
 * What the panel's pages choose from — the setup (kinds, stages, ready-made choices) and Turkey's places — read once
 * and shared, not once per page: moving between the list, the customers and an order asked the server for both on
 * every step.
 *
 * <p>Read on the first page of the panel that wants them, not at sign-in: a session that never opens the panel never
 * asks. Keyed on the user, as {@link LookupData} is, so starting or ending an impersonation reads the other tenant's — and
 * only a user of a tenant whose plan holds the panel asks at all: a sign-out, or an impersonation ended back to a tenantless
 * SuperAdmin, would otherwise be refused on a screen that never asked.</p>
 *
 * <p>The setup changes only on the settings page, which hands each read of its own here ({@link put}) or, where it does
 * not read it again, calls {@link reloadSetup}. Another tab's
 * change arrives when the order form comes back to the front (`OrderEntry`).</p>
 */
@Service()
export class OrderTrackingLookups {
  private readonly api = inject(OrderTrackingService);
  private readonly session = inject(SessionStore);
  /**
   * The user the panel is read for — the endpoints' own gate: a tenant role (`AnyTenantRolePolicy`) and the plan's
   * `OrderTracking` module. None, and the resources idle, for anyone else.
   */
  readonly #params = computed(() => {
    const user = this.session.user();
    return user && this.session.hasTenantRole() && this.session.canUseModule('OrderTracking')
      ? { user: user.id }
      : undefined;
  });

  private readonly setupResource = rxResource({
    params: () => this.#params(),
    stream: () => this.api.getOrderTrackingSetup(),
  });

  // The same list for every tenant, built into the server — only signing in as someone else asks again.
  private readonly placesResource = rxResource({
    params: () => this.#params(),
    stream: () => this.api.getTurkeyPlaces(),
  });

  /** The tenant's setup; null while it is on its way or failed. */
  readonly setup = valueOr(this.setupResource, null);

  /**
   * The setup has its answer — read, failed, or not to be asked for this user — so a null {@link setup} is no longer
   * "on its way". What a route waits on before it decides by the setup (`dhlOnGuard`).
   */
  readonly setupSettled = computed(() => !this.setupResource.isLoading());

  /** Turkey's provinces with their districts; empty while they are on their way. */
  readonly places = valueOr(this.placesResource, [] as TurkeyCity[]);

  /** Read the setup again, after a change to it. */
  reloadSetup(): void {
    this.setupResource.reload();
  }

  /** A setup a page read itself — the settings page, which draws its own failure — taken as the shared one. */
  put(setup: OrderTrackingSetupDto): void {
    this.setupResource.set(setup);
  }
}
