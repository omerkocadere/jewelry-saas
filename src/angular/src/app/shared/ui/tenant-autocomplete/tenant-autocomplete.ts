import { Component, inject, input, model, output } from '@angular/core';
import type { FormValueControl } from '@angular/forms/signals';
import type { TenantSearchDto } from '@core/api/models';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import type { Observable } from 'rxjs';
// Relative, not '@shared/ui' — inside the barrel, the alias is a self-import.
import { EntityAutocomplete, idBackedSelection } from '../entity-autocomplete/entity-autocomplete';

/**
 * Tenant picker for a form field that stores a tenant id.
 *
 * <p>`EntityAutocomplete` owns the widget and the search; this adds the endpoint, the label field
 * and the id narrowing. The narrowing is here rather than in the widget because "my field stores an
 * id" is this control's fact — the widget displays tenants and hands tenants back.</p>
 */
@Component({
  selector: 'app-tenant-autocomplete',
  imports: [EntityAutocomplete],
  templateUrl: './tenant-autocomplete.html',
})
export class TenantAutocomplete implements FormValueControl<number | null> {
  private readonly tenantsClient = inject(TenantsService);
  protected readonly t = injectT();

  readonly value = model<number | null>(null);
  readonly disabled = input(false);
  readonly touch = output<void>();

  protected readonly picker = idBackedSelection<TenantSearchDto>(this.value);

  protected readonly searchFn = (query?: string): Observable<TenantSearchDto[]> =>
    this.tenantsClient.searchTenants({ TenantName: query });
}
