import { inject, linkedSignal, type Signal, type WritableSignal } from '@angular/core';
import { Router } from '@angular/router';

/** The order drawer of a page a link may open on one order — `?order=`, bound to the page's `order` input. */
export interface LinkedOrderDrawer {
  /** The order open in the drawer — the linked one first, whatever is tapped after. */
  readonly openOrderId: WritableSignal<string | null>;
  /**
   * The drawer opened or closed. Closing drops `?order=` too, so following the same link again opens the
   * order again — a router input that does not change would leave the drawer shut.
   */
  moved(orderId: string | null): void;
}

/**
 * The drawer of the orders tab and of Faturalar, opened by a notification's or another screen's link.
 *
 * <p>Called from a field initializer: it needs the page's injection context.</p>
 */
export function linkedOrderDrawer(order: Signal<string | undefined>): LinkedOrderDrawer {
  const router = inject(Router);
  const openOrderId = linkedSignal<string | null>(() => order() ?? null);

  return {
    openOrderId,
    moved(orderId) {
      openOrderId.set(orderId);
      if (orderId === null && order()) {
        void router.navigate([], {
          queryParams: { order: null },
          queryParamsHandling: 'merge',
          replaceUrl: true,
        });
      }
    },
  };
}
