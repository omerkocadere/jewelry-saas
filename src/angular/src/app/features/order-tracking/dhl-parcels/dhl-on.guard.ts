import { computed, inject } from '@angular/core';
import { toObservable } from '@angular/core/rxjs-interop';
import { type CanMatchFn, Router } from '@angular/router';
import { filter, map, take } from 'rxjs';
import { OrderTrackingLookups } from '../order-tracking-lookups';

/**
 * canMatch guard — the Kargolar page only while the tenant's DHL switch is on. Off, or a setup that could not be read,
 * goes to the order list, as a plan without a module goes to its own start screen: the page's every endpoint refuses
 * then, and a link kept from before the switch went off must not open a page of refusals.
 *
 * <p>Decides by the setup the panel reads once ({@link OrderTrackingLookups}) rather than reading it a second time. Once
 * that setup has its answer — every navigation but a cold load's — the guard answers at once. Only a page opened cold,
 * which asks before the setup has come back, waits for it; the watch that waits is owned by the environment injector and
 * outlives the navigation, so it is made only then, and ends with its one answer.</p>
 */
export const dhlOnGuard: CanMatchFn = () => {
  const lookups = inject(OrderTrackingLookups);
  const router = inject(Router);
  const decide = (on: boolean) => on || router.parseUrl('/order-tracking');
  if (lookups.setupSettled()) return decide(lookups.setup()?.dhl.on === true);

  const on = computed(() =>
    lookups.setupSettled() ? lookups.setup()?.dhl.on === true : undefined,
  );
  return toObservable(on).pipe(
    filter((value) => value !== undefined),
    take(1),
    map(decide),
  );
};
