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
  type Signal,
  type WritableSignal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { valueOr } from '@core/utils/resource-value';
import { AutoComplete, type AutoCompleteCompleteEvent } from 'primeng/autocomplete';
import type { Observable } from 'rxjs';

/** The least an option must carry to be picked: something that tells it from the others. */
export interface EntityOption {
  id: number;
}

/**
 * Search and pick one entity. `p-autocomplete` with the search wired to it, and nothing else.
 *
 * <p><b>The value is the entity, not its id.</b> The widget displays an entity — given only an id it
 * cannot render a label without going and fetching one — so the entity is what it holds and what it
 * hands back. Callers that need the name (a fiş prints it) get it for free, and the `as
 * Observable&lt;EntityOption[]&gt;` cast every wrapper used to write to force its own DTO through an
 * id-shaped door is gone with it.</p>
 *
 * <p><b>A form field stores an id; that is the field's fact, not this widget's.</b> The two wrappers
 * whose forms do — tenant, user — narrow with {@link idBackedSelection}, one implementation between
 * them. The POS customer picker wants the whole customer and narrows nothing.</p>
 *
 * <p><b>Errors are not swallowed here.</b> A picker has no inline error state, so the interceptor's
 * toast is its only report; `valueOr` keeps a failure an empty suggestion list rather than a throw
 * inside change detection. The `catchError(() =&gt; of([]))` this replaced made the resource unable to
 * error at all, which left the toast silent and `valueOr`'s fallback dead code.</p>
 */
@Component({
  selector: 'app-entity-autocomplete',
  imports: [AutoComplete, FormsModule, NgTemplateOutlet],
  templateUrl: './entity-autocomplete.html',
})
export class EntityAutocomplete<T extends EntityOption> {
  readonly searchFn = input.required<(query?: string) => Observable<T[]>>();
  readonly optionLabel = input.required<string>();
  readonly placeholder = input('');
  readonly disabled = input(false);

  /**
   * Characters typed before the first request goes out. One is right for a short list; the customer
   * book wants two, where a single letter matches most of it.
   */
  readonly minQueryLength = input(1);

  /** Kept short on purpose: this opens over a counter phone, not a desktop page. */
  readonly scrollHeight = input('14rem');

  readonly emptyMessage = input<string>();

  /** The picked entity, whole. */
  readonly selection = model<T | null>(null);

  readonly touch = output<void>();

  /**
   * Optional `#itemTemplate` for a row that needs more than its label — a deleted-account marker, a
   * customer's open balances. Falls back to `optionLabel`.
   *
   * <p>Only the dropdown. The chosen value lands in a native `<input>`, which cannot host markup, so
   * a richer row shows while picking and not while resting.</p>
   */
  protected readonly itemTemplate = contentChild<TemplateRef<{ $implicit: T }>>('itemTemplate');

  private readonly query = signal<string | undefined>(undefined);

  private readonly results = rxResource({
    params: () => this.query(),
    stream: ({ params }) => this.searchFn()(params),
  });

  protected readonly suggestions = valueOr(this.results, [] as T[]);

  protected search(event: AutoCompleteCompleteEvent): void {
    const query = event.query.trim();

    // `undefined`, not an empty string: that is what stops `rxResource` firing at all, where a blank
    // param would ask the server for the whole book.
    this.query.set(query.length >= this.minQueryLength() ? query : undefined);
  }

  /**
   * Split from `[(ngModel)]` because the write needs a handler: AutoComplete pushes the raw text
   * through the model while the user types, and only an object is a pick — `forceSelection` clears
   * whatever text never became one.
   */
  protected onModelChange(value: T | string | null): void {
    if (typeof value === 'string') return;

    this.selection.set(value);

    // Clearing the box clears its results with it, so reopening starts from nothing rather than
    // from the last person's matches.
    if (value === null) this.query.set(undefined);
  }
}

/** What {@link idBackedSelection} hands a wrapper: what to show, and what to do with a pick. */
export interface IdBackedSelection<T extends EntityOption> {
  readonly entity: Signal<T | null>;
  pick(entity: T | null): void;
}

/**
 * Keeps the entity on screen in step with a form field that stores only its id.
 *
 * <p>Only this control's own results ever carry a full entity, so an id arriving from anywhere else
 * clears the label rather than guessing one: a parent rewriting the bound field, a filter set being
 * restored. Leaving the old label up would name a different entity than the form now holds.</p>
 *
 * <p>The id is compared rather than ignored because a user's own pick also changes it — {@link
 * IdBackedSelection.pick} writes the entity first, so on that path the previous entity <i>is</i> the
 * new one and the label survives.</p>
 */
export function idBackedSelection<T extends EntityOption>(
  id: WritableSignal<number | null>,
): IdBackedSelection<T> {
  const entity = linkedSignal<number | null, T | null>({
    source: id,
    computation: (current, previous) => (previous?.value?.id === current ? previous.value : null),
  });

  return {
    entity: entity.asReadonly(),
    pick: (picked) => {
      entity.set(picked);
      id.set(picked?.id ?? null);
    },
  };
}
