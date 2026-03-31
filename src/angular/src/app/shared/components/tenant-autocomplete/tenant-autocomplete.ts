import {
  ChangeDetectionStrategy,
  Component,
  computed,
  forwardRef,
  inject,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ControlValueAccessor, FormsModule, NG_VALUE_ACCESSOR } from '@angular/forms';
import { TenantSearchDto, TenantsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { AutoCompleteCompleteEvent, AutoCompleteModule } from 'primeng/autocomplete';
import { catchError, of } from 'rxjs';

@Component({
  selector: 'app-tenant-autocomplete',
  imports: [AutoCompleteModule, FormsModule],
  templateUrl: './tenant-autocomplete.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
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
  private readonly query = signal<string | undefined>(undefined);

  protected readonly isDisabled = signal(false);

  private onChange: (value: number | null) => void = () => {};
  protected onTouched: () => void = () => {};

  private readonly searchResource = rxResource({
    params: () => this.query(),
    stream: ({ params }) =>
      this.tenantsClient.searchTenants(params).pipe(catchError(() => of<TenantSearchDto[]>([]))),
  });

  readonly suggestions = computed(() => this.searchResource.value() ?? []);

  search(event: AutoCompleteCompleteEvent): void {
    this.query.set(event.query.trim() || undefined);
  }

  onSelectionChange(tenant: TenantSearchDto | null): void {
    const newId = tenant?.id ?? null;
    if (newId !== (this.selectedTenant()?.id ?? null)) {
      this.selectedTenant.set(tenant);
      this.onChange(newId);
    }
    // When cleared (X button), reset query so the next search triggers a fresh rxResource call.
    // Without this, query stays at the previous value and rxResource skips the re-execution
    // (same params = no-op), leaving PrimeNG's internal searching flag stuck as true.
    if (tenant === null) {
      this.query.set(undefined);
    }
  }

  // ControlValueAccessor: called by Angular when host form control value changes.
  // We only handle null (form.reset) — non-null ids are intentionally not resolved to a
  // TenantSearchDto because this component is a filter-only control (never patchValue'd
  // with a pre-existing id). If that requirement changes, a by-id lookup must be added here.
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
