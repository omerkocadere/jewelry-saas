import { computed, inject } from '@angular/core';
import { OrderTrackingLookups } from './order-tracking-lookups';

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
  const all = inject(OrderTrackingLookups).places;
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
