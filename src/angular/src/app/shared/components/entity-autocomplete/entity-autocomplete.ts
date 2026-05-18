import {
  Component,
  computed,
  input,
  linkedSignal,
  output,
  signal,
  TemplateRef,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { NgTemplateOutlet } from '@angular/common';
import { AutoCompleteCompleteEvent, AutoCompleteModule } from 'primeng/autocomplete';
import { catchError, Observable, of } from 'rxjs';

export interface EntitySearchResult {
  id: number;
}

@Component({
  selector: 'app-entity-autocomplete',
  imports: [AutoCompleteModule, FormsModule, NgTemplateOutlet],
  templateUrl: './entity-autocomplete.html',
})
export class EntityAutocompleteComponent {
  readonly searchFn = input.required<(query?: string) => Observable<EntitySearchResult[]>>();
  readonly optionLabel = input.required<string>();
  readonly placeholder = input('');
  readonly appendTo = input('');
  readonly selectedItem = input<EntitySearchResult | null>(null);
  readonly isDisabled = input(false);
  readonly itemTemplate = input<TemplateRef<{ $implicit: EntitySearchResult }> | null>(null);

  readonly selectionChange = output<EntitySearchResult | null>();
  readonly touched = output<void>();

  private readonly query = signal<string | undefined>(undefined);

  protected readonly internalItem = linkedSignal(() => this.selectedItem());

  private readonly searchResource = rxResource({
    params: () => this.query(),
    stream: ({ params }) =>
      this.searchFn()(params).pipe(catchError(() => of<EntitySearchResult[]>([]))),
  });

  readonly suggestions = computed(() => this.searchResource.value() ?? []);

  search(event: AutoCompleteCompleteEvent): void {
    this.query.set(event.query.trim() || undefined);
  }

  onSelectionChange(item: EntitySearchResult | null): void {
    this.internalItem.set(item);
    if (item === null) {
      this.query.set(undefined);
    }
    this.selectionChange.emit(item);
  }
}
