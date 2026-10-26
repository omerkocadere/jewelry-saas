import { Directive, inject } from '@angular/core';
import { Drawer } from 'primeng/drawer';
import { ZIndexUtils } from 'primeng/utils';

/**
 * Escape closes the drawer only when it is the topmost overlay — the one drawer of a stack, or the drawer under a
 * select panel or dialog opened over it, which then takes the key itself.
 *
 * PrimeNG's own Escape listener cannot do this: its "is this the top one?" test compares the drawer's z-index with
 * that same drawer's (`Drawer.bindDocumentEscapeListener`, 22.1.3), so one press closes every open drawer — an order
 * opened over its customer takes the customer with it. Put it with `[closeOnEscape]="false"` on a drawer that may
 * stack; closing goes through `Drawer.close`, the X button's own path. "Topmost" is asked as `isTopmostOverlay` asks
 * it for a dialog: the top of PrimeNG's z-index stack, which the toast stays out of (`app.html`).
 */
@Directive({
  selector: 'p-drawer[appDrawerEscape]',
  host: { '(document:keydown.escape)': 'onEscape($event)' },
})
export class DrawerEscape {
  private readonly drawer = inject(Drawer);

  protected onEscape(event: Event): void {
    const container = this.drawer.container;
    if (!this.drawer.visible() || !container) return;
    if (ZIndexUtils.get(container) === ZIndexUtils.getCurrent()) this.drawer.close(event);
  }
}
