import { DOCUMENT, effect, inject, type Signal } from '@angular/core';
import type { Popover } from 'primeng/popover';

/**
 * Escape closes the popover, and only the popover.
 *
 * <p>PrimeNG's popover listens for Escape on the document, and so do the drawer and the dialog it sits
 * in: one keypress would close the order the popover was opened beside. While it is open the key is
 * taken on the way down (capture phase, ahead of the document's own listeners) wherever the focus is — on
 * the trigger, inside the popover, or on the page after a tap on its text. With it closed, Escape goes on
 * to whatever is behind, as it always did.</p>
 *
 * <p>Call it in an injection context (a constructor or a field initializer) with the popover's view query.</p>
 */
export function closePopoverOnEscape(popover: Signal<Popover>): void {
  const document = inject(DOCUMENT);
  effect((onCleanup) => {
    const open = popover();
    if (!open.overlayVisible()) return;
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      open.hide();
    };
    document.addEventListener('keydown', closeOnEscape, { capture: true });
    onCleanup(() => document.removeEventListener('keydown', closeOnEscape, { capture: true }));
  });
}
