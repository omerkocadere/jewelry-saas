import { DestroyRef, Directive, DOCUMENT, computed, effect, inject } from '@angular/core';
import { Drawer } from 'primeng/drawer';
import { blockBodyScroll } from 'primeng/dom';

/** The open drawers that lock the page: it stays locked until the last of them has closed. */
const locking = new Set<DrawerScrollBlocker>();
let relock: MutationObserver | undefined;

/**
 * Keeps a scroll-blocking Drawer's lock on the page for as long as it is open — against the two
 * PrimeNG components that let go of it early.
 *
 * <p><b>A dialog inside it.</b> Dialog marks its own mask with `data-p-scrollblocker-active` and,
 * on destroy, counts those markers document-wide: it drops `p-overflow-hidden` from `<body>` only
 * when one or fewer remain (`primeng-dialog.mjs`, `onContainerDestroy`/`disableModality`). Drawer
 * never sets the marker — it locks through `blockBodyScroll()` and stays invisible to the count —
 * so closing a dialog opened inside an open Drawer took the Drawer's lock with it. Setting the same
 * marker while the Drawer is open makes the count come out at two, and the lock survives.</p>
 *
 * <p><b>Another drawer over it.</b> A Drawer lets go of the page as its close plays out
 * (`Drawer.destroyModal`), whatever else is still open — an order closed over its customer's
 * drawer left the page scrolling behind the customer. Every open blocking drawer is counted here,
 * and while one is still open the lock is put back the moment it goes.</p>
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
  private readonly document = inject(DOCUMENT);

  /** `'true'` is what Dialog's selector matches; `null` removes the attribute entirely. */
  protected readonly marker = computed(() =>
    this.drawer.visible() && this.drawer.blockScroll() ? 'true' : null,
  );

  constructor() {
    effect(() => (this.marker() ? this.lock() : this.release()));
    inject(DestroyRef).onDestroy(() => this.release());
  }

  private lock(): void {
    locking.add(this);
    const body = this.document.body;
    relock ??= new MutationObserver(() => {
      if (locking.size > 0 && !body.classList.contains('p-overflow-hidden')) blockBodyScroll();
    });
    relock.observe(body, { attributes: true, attributeFilter: ['class'] });
  }

  private release(): void {
    locking.delete(this);
    if (locking.size === 0) relock?.disconnect();
  }
}
