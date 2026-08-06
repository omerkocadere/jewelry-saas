import { Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { FlagOption } from '@shared/types';
import { SelectButton } from 'primeng/selectbutton';

/**
 * A segmented picker whose options carry a flag — the language switcher and the display-currency
 * switcher, which were the same 27 lines of markup twice.
 *
 * It renders the choice and reports it; applying it stays with the caller, because callers differ:
 * the auth card switches language straight away, while the profile and tenant-settings pages save to
 * the server first. `pending` covers that second case — pass the value being saved and the group
 * disables itself and shows a spinner on that segment.
 *
 * **Bind `value` to `pending() ?? theSavedValue`, not to the saved value alone.** SelectButton keeps
 * its own copy once clicked, so after a failed save it would sit on a value the server rejected —
 * and refuse to move, because it early-returns for the already-selected option when `allowEmpty` is
 * false. Following `pending` back to `null` pushes the real value in and unsticks it.
 */
@Component({
  selector: 'app-flag-select',
  imports: [FormsModule, SelectButton],
  templateUrl: './flag-select.html',
})
export class FlagSelect<T> {
  readonly options = input.required<FlagOption<T>[]>();

  /** What the control shows. See the class doc — this is not simply the persisted value. */
  readonly value = input.required<T | null | undefined>();

  /** The value whose save is still in flight, or `null` when nothing is pending. */
  readonly pending = input<T | null>(null);

  /**
   * The group's accessible name. SelectButton gives each segment `aria-pressed` but leaves the group
   * itself unnamed, and both callers render it without a visible heading.
   */
  readonly label = input.required<string>();

  readonly valueChange = output<T>();
}
