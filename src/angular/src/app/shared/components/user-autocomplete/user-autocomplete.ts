import { Component, forwardRef, inject, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { UserSearchDto, UsersClient } from '@core/api/api-client';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { Observable, of } from 'rxjs';
import { EntityAutocomplete, EntitySearchResult } from '../entity-autocomplete/entity-autocomplete';

@Component({
  selector: 'app-user-autocomplete',
  imports: [EntityAutocomplete],
  templateUrl: './user-autocomplete.html',
  providers: [
    {
      provide: NG_VALUE_ACCESSOR,
      useExisting: forwardRef(() => UserAutocomplete),
      multi: true,
    },
  ],
})
export class UserAutocomplete implements ControlValueAccessor {
  private readonly usersClient = inject(UsersClient);
  private readonly lookupData = inject(LookupData);
  private readonly sessionStore = inject(SessionStore);
  protected readonly t = injectT();

  readonly placeholder = input('');
  readonly appendTo = input('');

  protected readonly selectedUser = signal<UserSearchDto | null>(null);
  protected readonly isDisabled = signal(false);

  // eslint-disable-next-line @typescript-eslint/no-empty-function
  private onChange: (value: number | null) => void = () => {};
  // eslint-disable-next-line @typescript-eslint/no-empty-function
  protected onTouched: () => void = () => {};

  protected readonly searchFn = (query?: string): Observable<EntitySearchResult[]> => {
    if (this.sessionStore.isSuperAdmin()) {
      return this.usersClient.searchUsers(query);
    }

    const q = query?.trim().toLocaleLowerCase();
    const users = this.lookupData.users();
    const filtered =
      q && q.length > 0 ? users.filter((u) => u.fullName.toLocaleLowerCase().includes(q)) : users;

    return of(filtered as EntitySearchResult[]);
  };

  onSelectionChange(item: EntitySearchResult | null): void {
    const newId = item?.id ?? null;
    if (newId !== (this.selectedUser()?.id ?? null)) {
      this.selectedUser.set(item as UserSearchDto | null);
      this.onChange(newId);
    }
  }

  writeValue(id: number | null): void {
    if (id == null) {
      this.selectedUser.set(null);
    }
  }

  setDisabledState(isDisabled: boolean): void {
    this.isDisabled.set(isDisabled);
  }

  registerOnChange(fn: (value: number | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }
}
