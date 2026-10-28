import { ZIndexUtils } from 'primeng/utils';

/**
 * Whether an overlay's container is the topmost overlay on screen — the top of PrimeNG's z-index stack, the test its
 * own Escape handlers make before they close one. A select panel, a dialog or a drawer opened above it carries a higher
 * z-index, and a key pressed then belongs to that one. The toast stays out of the stack (`app.html`).
 */
export function isTopmostContainer(container: HTMLElement | null | undefined): boolean {
  return !!container && ZIndexUtils.get(container) === Number(ZIndexUtils.getCurrent());
}
