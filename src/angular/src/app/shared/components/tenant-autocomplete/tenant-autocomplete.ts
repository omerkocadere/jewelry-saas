import { ChangeDetectionStrategy, Component, computed, inject, model, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { TenantSearchDto, TenantsClient } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { AutoCompleteCompleteEvent, AutoCompleteModule } from 'primeng/autocomplete';
import { catchError, of } from 'rxjs';

@Component({
  selector: 'app-tenant-autocomplete',
  standalone: true,
  imports: [AutoCompleteModule, FormsModule],
  templateUrl: './tenant-autocomplete.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TenantAutocompleteComponent {
  private readonly tenantsClient = inject(TenantsClient);
  protected readonly t = injectT();

  readonly selectedTenant = model<TenantSearchDto | null>(null);

  private readonly query = signal<string | undefined>(undefined);

  // rxResource replaces Subject + switchMap: auto-cancels in-flight requests on query change.
  // When query() is undefined (user hasn't typed yet), the resource stays idle — no HTTP call.
  private readonly searchResource = rxResource({
    params: () => this.query(),
    stream: ({ params }) =>
      this.tenantsClient.searchTenants(params).pipe(catchError(() => of<TenantSearchDto[]>([]))),
  });

  readonly suggestions = computed(() => this.searchResource.value() ?? []);

  search(event: AutoCompleteCompleteEvent): void {
    this.query.set(event.query.trim() || undefined);
  }
}
