import { Component, input, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectButtonModule } from 'primeng/selectbutton';
import { selectorSizeSignal } from './selectors';

/**
 * A labelled selectbutton — the one control shape the dashboard's five selectors all wanted.
 *
 * All five had been written out by hand: the same amber label, the same four `p-selectbutton`
 * bindings, and the `id` ↔ `ariaLabelledBy` pairing spelled twice per copy. They had already drifted
 * — the trend grain and the rhythm axis hardcoded `size="small"` while the metric, dimension and
 * period selectors read {@link selectorSizeSignal}, so on a desktop two of five stayed small for no
 * reason anyone had decided. Sizing is now the component's, once, and follows the rule that helper
 * documents.
 *
 * **The host is the flex row.** Layout differences between call sites are the caller's: the three
 * page-wide selectors add `justify-end` to sit over the chart they drive, the two inside the
 * floating pill take the default and sit inline with each other.
 *
 * Generic in `T` so the caller keeps its literal union — `metric`, `dimension` and `grain` are
 * `linkedSignal`s typed off their option arrays, and a widened `string` would take their
 * type-checking with them.
 */
@Component({
  selector: 'app-selector-field',
  host: { class: 'flex items-center gap-2' },
  imports: [FormsModule, SelectButtonModule],
  template: `
    <span [id]="labelId()" class="text-sm font-medium text-accent-primary whitespace-nowrap">
      {{ label() }}
    </span>
    <p-selectbutton
      [options]="options()"
      [(ngModel)]="value"
      optionLabel="label"
      optionValue="value"
      [allowEmpty]="false"
      [size]="size()"
      [ariaLabelledBy]="labelId()"
    />
  `,
})
export class SelectorField<T extends string> {
  /**
   * The element id the label carries and the buttons point at.
   *
   * Passed in rather than generated, because it is the only part a reader has to keep unique across
   * the page — and a generated one would still have to be exposed for the tests and the tooling that
   * look these controls up by name.
   */
  readonly labelId = input.required<string>();

  /** Already translated — this component never reaches for a key of its own. */
  readonly label = input.required<string>();

  /**
   * @see labelledOptions — the shape every caller builds these with.
   *
   * Mutable rather than `readonly`: PrimeNG types `p-selectbutton`'s own `options` as `any[]`, and
   * a `readonly` array will not assign to it (TS4104). Caught by the AOT template check, not by
   * `tsc --noEmit`.
   */
  readonly options = input.required<{ value: T; label: string }[]>();

  readonly value = model.required<T>();

  protected readonly size = selectorSizeSignal();
}
