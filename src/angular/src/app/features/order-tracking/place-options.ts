import { computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { TurkeyCity } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { valueOr } from '@core/utils/resource-value';

/**
 * The province and district pickers' options, off the place list both channels store their provinces and districts by,
 * so a pick matches exactly. Only the chosen province's districts: "Avcılar" cannot be filed under Ankara.
 *
 * <p>As `{ name }`, not bare strings — bind `optionLabel="name"` and `optionValue="name"`: the select's own filtering
 * folds marks only for labelled options, and "istanbul" typed would otherwise miss "İstanbul".</p>
 *
 * Called in an injection context.
 */
export function injectPlaceOptions(city: () => string | null) {
  const api = inject(OrderTrackingService);
  const resource = rxResource({ stream: () => api.getTurkeyPlaces() });
  const all = valueOr(resource, [] as TurkeyCity[]);
  return {
    /** The place list itself; empty while it is on its way. */
    all,
    cities: computed(() => all().map((place) => ({ name: place.city }))),
    districts: computed(() => {
      const chosen = city();
      const districts = chosen ? all().find((place) => place.city === chosen)?.districts : [];
      return (districts ?? []).map((name) => ({ name }));
    }),
  };
}
