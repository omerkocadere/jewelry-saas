import { Component, forwardRef, inject, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { TenantSearchDto, TenantsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { Observable } from 'rxjs';
import {
  EntityAutocompleteComponent,
  EntitySearchResult,
} from '../entity-autocomplete/entity-autocomplete';

@Component({
  selector: 'app-tenant-autocomplete',
  imports: [EntityAutocompleteComponent],
  templateUrl: './tenant-autocomplete.html',
  providers: [
    {
      provide: NG_VALUE_ACCESSOR,
      useExisting: forwardRef(() => TenantAutocompleteComponent),
      multi: true,
    },
  ],
})
export class TenantAutocompleteComponent implements ControlValueAccessor {
  private readonly tenantsClient = inject(TenantsClient);
  protected readonly t = injectT();

  protected readonly selectedTenant = signal<TenantSearchDto | null>(null);
  protected readonly isDisabled = signal(false);

  // eslint-disable-next-line @typescript-eslint/no-empty-function
  private onChange: (value: number | null) => void = () => {};
  // eslint-disable-next-line @typescript-eslint/no-empty-function
  protected onTouched: () => void = () => {};

  protected readonly searchFn = (query?: string): Observable<EntitySearchResult[]> =>
    this.tenantsClient.searchTenants(query) as Observable<EntitySearchResult[]>;

  onSelectionChange(item: EntitySearchResult | null): void {
    const newId = item?.id ?? null;
    if (newId !== (this.selectedTenant()?.id ?? null)) {
      this.selectedTenant.set(item as TenantSearchDto | null);
      this.onChange(newId);
    }
  }

  writeValue(id: number | null): void {
    if (id == null) {
      this.selectedTenant.set(null);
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
