import { Component, inject, input, model, output } from '@angular/core';
import type { FormValueControl } from '@angular/forms/signals';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { injectT } from '@core/i18n';
import { Observable } from 'rxjs';
import { EntityAutocomplete, EntitySearchResult } from '../entity-autocomplete/entity-autocomplete';

/**
 * Tenant picker. `EntityAutocomplete` owns the widget and the id↔DTO bridge; this adds the search
 * and the label field. The three control members are forwarded rather than inherited because
 * Angular has no way to re-export another component's `model()` — one line each is the floor.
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

  protected readonly searchFn = (query?: string): Observable<EntitySearchResult[]> =>
    this.tenantsClient.searchTenants({ TenantName: query }) as Observable<EntitySearchResult[]>;
}
