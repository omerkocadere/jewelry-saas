import { Component, input, model } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectButtonModule } from 'primeng/selectbutton';

/**
 * A labelled selectbutton — the one control shape the dashboard's five selectors all wanted.
 *
 * All five had been written out by hand: the same amber label, the same four `p-selectbutton`
 * bindings, and the `id` ↔ `ariaLabelledBy` pairing spelled twice per copy. They had already drifted
 * — the trend grain and the rhythm axis hardcoded `size="small"`, the other three followed the
 * viewport — so on a desktop two of five stayed small for no reason anyone had decided.
 *
 * None of them take a `size` now. On SelectButton, PrimeNG's `small` changes the font and nothing
 * else — its padding token is `0.25rem` at every size — so the whole viewport-sized-selector idea
 * was buying a 12px label and no density at all, on the controls a shop owner taps on a phone.
 *
 * **The host is the flex row.** Layout differences between call sites are the caller's: the three
 * page-wide selectors add `justify-end` to sit over the chart they drive, the two inside the
 * floating pill take the default and sit inline with each other.
 *
 * Below `sm` the label is read but not drawn. A phone has no room to spend naming a control whose
 * options say what it is — "Bugün / Bu hafta / Bu ay" needs no "Dönem" over it — and the label was
 * taking a third of the row to do it.
 *
 * The host wraps, so a label that still shows can drop its buttons to the next line rather than
 * push them off a narrow screen.
 *
 * Generic in `T` so the caller keeps its literal union — `metric`, `dimension` and `grain` are
 * `linkedSignal`s typed off their option arrays, and a widened `string` would take their
 * type-checking with them.
 */
@Component({
  selector: 'app-selector-field',
  host: { class: 'flex flex-wrap items-center gap-2' },
  imports: [FormsModule, SelectButtonModule],
  template: `
    <!-- Hidden with sr-only rather than dropped: this span is what ariaLabelledBy points at, and
         removing it would leave five unnamed groups of buttons. Absolute positioning also takes it
         out of the flex flow, so the hidden label costs no gap either. -->
    <!-- sm:whitespace-nowrap, not a bare whitespace-nowrap: not-sr-only resets white-space to
         normal among its undo rules, and it is the later utility, so at the one width where the
         label is actually drawn the unprefixed class did nothing at all. -->
    <span
      [id]="labelId()"
      class="sr-only sm:not-sr-only sm:whitespace-nowrap text-sm font-medium text-accent-primary"
    >
      {{ label() }}
    </span>
    <p-selectbutton
      [options]="options()"
      [(ngModel)]="value"
      optionLabel="label"
      optionValue="value"
      [allowEmpty]="false"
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
}
