import { Component, inject, input, model, output } from '@angular/core';
import type { FormValueControl } from '@angular/forms/signals';
import { UsersService } from '@core/api/users/users.service';
import { injectT } from '@core/i18n';
// Relative, not '@shared/ui' — see the same note in user-filter.ts: inside the barrel, the alias is
// a self-import.
import { UserName } from '../user-name/user-name';
import { Observable } from 'rxjs';
import { EntityAutocomplete, EntitySearchResult } from '../entity-autocomplete/entity-autocomplete';

/**
 * User picker. `EntityAutocomplete` owns the widget and the id↔DTO bridge; this adds the search.
 *
 * **SuperAdmin only** — `Users/search` sits behind `SuperAdminPolicy`. Every other role either has
 * the full list already (`canManageStore()`, via `LookupData`) and gets the multi-select instead, or
 * has no way to list users at all; `injectTenantUsers().available` is what keeps this off screen for
 * them. It previously fell back to filtering `LookupData.users()`, which is empty for exactly the
 * roles that reached the fallback — so the panel could never produce a suggestion.
 */
@Component({
  selector: 'app-user-autocomplete',
  imports: [EntityAutocomplete, UserName],
  templateUrl: './user-autocomplete.html',
})
export class UserAutocomplete implements FormValueControl<number | null> {
  private readonly usersClient = inject(UsersService);
  protected readonly t = injectT();

  readonly placeholder = input('');

  readonly value = model<number | null>(null);
  readonly disabled = input(false);
  readonly touch = output<void>();

  protected readonly searchFn = (query?: string): Observable<EntitySearchResult[]> =>
    this.usersClient.searchUsers({ term: query });
}
