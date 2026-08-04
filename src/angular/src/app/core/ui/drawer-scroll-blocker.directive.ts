import { Directive, computed, inject } from '@angular/core';
import { Drawer } from 'primeng/drawer';

/**
 * Registers a scroll-blocking Drawer in the accounting PrimeNG's Dialog uses to decide whether it
 * may release the body scroll-lock.
 *
 * Dialog marks its own mask with `data-p-scrollblocker-active` and, on destroy, counts those
 * markers document-wide: it drops `p-overflow-hidden` from `<body>` only when one or fewer remain
 * (`primeng-dialog.mjs`, `onContainerDestroy`/`disableModality`). Drawer never sets the marker — it
 * locks through `blockBodyScroll()` and stays invisible to the count — so closing a dialog that was
 * opened *inside* an open Drawer takes the Drawer's lock with it and the page starts scrolling
 * behind it.
 *
 * Setting the same marker while the Drawer is open makes the count come out at two, the guard
 * fails, and the lock survives. Nothing else reads the attribute, so a Drawer that never hosts a
 * dialog is unaffected.
 *
 * Put it on any Drawer that sets `blockScroll`. It reads the Drawer's own state rather than a
 * styleClass, so there is no magic string to keep in sync with a stylesheet.
 */
@Directive({
  selector: 'p-drawer[appScrollBlocker]',
  host: {
    '[attr.data-p-scrollblocker-active]': 'marker()',
  },
})
export class DrawerScrollBlocker {
  private readonly drawer = inject(Drawer);

  /** `'true'` is what Dialog's selector matches; `null` removes the attribute entirely. */
  protected readonly marker = computed(() =>
    this.drawer.visible() && this.drawer.blockScroll() ? 'true' : null,
  );
}
