import { booleanAttribute, Component, input } from '@angular/core';
import { Tag } from 'primeng/tag';
import type { LegRow } from './leg-rows';

/**
 * The letters a jeweler reads a leg by — AS, NG, HG, CA — as the pill every leg leads with.
 *
 * <p><b>Read out by name, not by letter.</b> The letters are a convention for the eye: "AS" spoken
 * aloud says nothing. So the pill is hidden from a screen reader and the name behind it —
 * {@link LegRow.codeName} — is what it hears instead. An `aria-label` on the pill would not do it:
 * the pill is a bare `span` with no role, and a label on one of those is not reliably announced.</p>
 *
 * <p><b>No tooltip.</b> What the letters mean is help, and help is the screen's guide, never a
 * hover (DESIGN-SYSTEM.md): the jeweler is holding a phone, and a hover is a gesture a phone does
 * not have. The drawer's history lists every pill beside its name in its guide.</p>
 *
 * <p>A fiş and a drawer's history each drew this twice — a phone card and a desk row — in two
 * dialects that had already drifted in their classes. Beside {@link LegRow} and not in
 * `@shared/ui`, for the reason `LegNotes` gives.</p>
 */
@Component({
  selector: 'app-leg-code',
  imports: [Tag],
  host: { class: 'shrink-0' },
  template: `
    <p-tag
      [value]="leg().codeText"
      severity="secondary"
      class="tabular-nums"
      [class]="fixedWidth() ? 'inline-flex w-10 justify-center' : ''"
      aria-hidden="true"
    />
    <span class="sr-only">{{ leg().codeName }}</span>
  `,
})
export class LegCode {
  readonly leg = input.required<LegRow>();

  /**
   * One width for every pill in a column, so the names beside them start on one x whatever the
   * letters are.
   */
  readonly fixedWidth = input(false, { transform: booleanAttribute });
}
