import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  contentChild,
  input,
  linkedSignal,
  model,
  output,
  signal,
  TemplateRef,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import type { FormValueControl } from '@angular/forms/signals';
import { AutoCompleteCompleteEvent, AutoCompleteModule } from 'primeng/autocomplete';
import { catchError, Observable, of } from 'rxjs';
import { valueOr } from '@core/utils/resource-value';

export interface EntitySearchResult {
  id: number;
}

/**
 * Search-and-pick one entity by id. A `FormValueControl<number | null>`, so `[formField]` binds it
 * directly; the wrappers around it supply nothing but a `searchFn` and a label field.
 *
 * The id↔DTO bridge lives here rather than in each wrapper: the widget displays an entity, the form
 * stores an id, and both wrappers used to carry their own copy of that translation.
 */
@Component({
  selector: 'app-entity-autocomplete',
  imports: [AutoCompleteModule, FormsModule, NgTemplateOutlet],
  templateUrl: './entity-autocomplete.html',
})
export class EntityAutocomplete implements FormValueControl<number | null> {
  readonly searchFn = input.required<(query?: string) => Observable<EntitySearchResult[]>>();
  readonly optionLabel = input.required<string>();
  readonly placeholder = input('');

  /**
   * Optional `#itemTemplate` for a dropdown row that needs more than its label — the user picker
   * marks a deleted account. Falls back to `optionLabel` when absent, which is every other caller.
   *
   * Only the dropdown: the chosen value lands in a native `<input>`, which cannot host markup, so a
   * marker shows while picking and not while resting.
   */
  protected readonly itemTemplate =
    contentChild<TemplateRef<{ $implicit: EntitySearchResult }>>('itemTemplate');

  readonly value = model<number | null>(null);
  readonly disabled = input(false);
  readonly touch = output<void>();

  private readonly query = signal<string | undefined>(undefined);

  /**
   * The entity on screen. Only this control's own results ever carry a full DTO, so an id set from
   * outside clears the label instead of guessing one — the same gap the old `writeValue` had.
   *
   * The id is compared, not ignored: `onSelectionChange` writes this signal before `value`, so on a
   * user pick the previous DTO *is* the new one and the label survives. Any other route to a new id
   * — a parent rewriting the bound field, a restored filter set — fails that check and blanks the
   * input rather than leaving it naming a different entity than the form now holds.
   */
  protected readonly selected = linkedSignal<number | null, EntitySearchResult | null>({
    source: this.value,
    computation: (id, previous) => (previous?.value?.id === id ? previous.value : null),
  });

  private readonly searchResource = rxResource({
    params: () => this.query(),
    stream: ({ params }) =>
      this.searchFn()(params).pipe(catchError(() => of<EntitySearchResult[]>([]))),
  });

  protected readonly suggestions = valueOr(this.searchResource, []);

  protected search(event: AutoCompleteCompleteEvent): void {
    this.query.set(event.query.trim() || undefined);
  }

  protected onSelectionChange(item: EntitySearchResult | null): void {
    // Ahead of `value`, so the linked computation re-runs with this item as its previous value and
    // keeps the label instead of blanking it.
    this.selected.set(item);
    if (item === null) this.query.set(undefined);
    this.value.set(item?.id ?? null);
  }
}
