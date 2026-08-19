import type { ButtonDirectiveOptions } from 'primeng/types/button';

/**
 * The close button PrimeNG renders for a Dialog or a Drawer.
 *
 * One decision — how big the X is and how quiet it looks — that four call sites were each spelling
 * out: `app-dialog`, the shell's mobile drawer, the AI Studio guide and the product detail drawer.
 * `text` and `rounded` paint nothing until hover, which leaves the glyph as the only thing a thumb
 * can aim at, so `large` is what gives it a target rather than a decoration.
 *
 * The matching `#closeicon` template stays at each call site: a `<ng-template>` cannot be hoisted
 * into a constant, and on touch its size is governed by `touch.css`'s icon-only rule anyway.
 */
export const CLOSE_BUTTON_PROPS: ButtonDirectiveOptions = {
  severity: 'secondary',
  variant: 'text',
  rounded: true,
  size: 'large',
};
