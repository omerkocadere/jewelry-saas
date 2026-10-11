import { Component, input } from '@angular/core';
import { Tag } from 'primeng/tag';

/**
 * Where a leg is when it never touched the drawer it is listed under — the shelf a piece came off,
 * the bank account a card landed in, the customer's account — as the pill a leg wears for it.
 *
 * <p>A fiş draws it beside the leg's name and a drawer's history under the leg's lines
 * ({@link LegNotes}), and each spelled the pill out for itself: the same pin, the same tone, the
 * same roundness, in two places that had only to agree.</p>
 *
 * <p>`inline-flex`, so the box is the pill's own and nothing more: whoever places it — a wrapping
 * row, a column of notes — spaces it with classes on this element, as they did on the pill.</p>
 *
 * <p>Beside {@link LegRow} and not in `@shared/ui`, for the reason `LegNotes` gives.</p>
 */
@Component({
  selector: 'app-leg-place',
  imports: [Tag],
  host: { class: 'inline-flex' },
  template: `
    <p-tag [value]="place()" icon="pi pi-map-marker" severity="secondary" [rounded]="true" />
  `,
})
export class LegPlace {
  /** `LegRow.place` — asked for only where the leg has one. */
  readonly place = input.required<string>();
}
