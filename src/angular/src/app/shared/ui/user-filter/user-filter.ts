import { Component, computed, input } from '@angular/core';
import type { FieldTree } from '@angular/forms/signals';
import { FormField } from '@angular/forms/signals';
import type { UserSearchDto } from '@core/api/models';
// Relative, not '@shared/ui': this file now lives inside that barrel, and the alias would be the
// barrel importing itself — a circular dependency that fails confusingly rather than clearly.
import { UserName } from '../user-name/user-name';
import { SelectModule } from 'primeng/select';
import { UserAutocomplete } from '../user-autocomplete/user-autocomplete';

/**
 * One "filter by user" field, in whichever of its two shapes applies: a multi-select over a known
 * user list, or an async autocomplete when no list exists yet (see `injectTenantUsers`).
 *
 * The two widgets disagree about the value — the select writes `number[]`, the autocomplete is a
 * `FormValueControl<number | null>` — and `[formField]` cannot bridge that, so the unwrap lives
 * here. `FormField` injects nothing from an ancestor form (only `ElementRef`, `NG_VALUE_ACCESSOR`
 * and friends), so passing the field down as an input binds exactly as it would inline.
 *
 * The field is `number[]` and empty is `[]`, never `null`: that is what the select's own clear button
 * writes in multiple mode, and `TableState` reads an empty array as "no filter" on the way out.
 *
 * `placeholder` is also the box's accessible name. These filters carry no visible label, and a
 * placeholder is gone the moment a user is picked.
 */
@Component({
  selector: 'app-user-filter',
  imports: [SelectModule, FormField, UserAutocomplete, UserName],
  templateUrl: './user-filter.html',
})
export class UserFilter {
  readonly field = input.required<FieldTree<number[]>>();
  readonly users = input.required<UserSearchDto[]>();
  readonly showMultiSelect = input.required<boolean>();
  readonly placeholder = input.required<string>();

  /** The autocomplete carries one id; the field holds an array with at most one entry. */
  protected readonly singleId = computed(() => this.field()().value()[0] ?? null);

  protected onSingleChange(userId: number | null): void {
    this.field()().value.set(userId === null ? [] : [userId]);
  }
}
