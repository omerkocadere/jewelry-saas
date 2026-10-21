import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { LineField, VariantMappingDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { EmptyState } from '@shared/ui';
import { labelledOptions } from '@shared/utils/labelled-options';
import { lastValueFrom } from 'rxjs';
import { Select } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { LINE_FIELDS } from '../../order-labels';

/**
 * Which line column each of the web shop's variant types fills — "Zincir Uzunluğu" is the size, "Figür
 * Çeşitleri" the figure. A type the catalogue met for the first time fills no column until the owner files it;
 * changing one rereads the web orders already in the panel so they are filed the new way.
 */
@Component({
  selector: 'app-mappings-tab',
  imports: [EmptyState, FormsModule, Select, TableModule],
  template: `
    <!-- Narrow: the name and the column it fills read as one line, not two ends of a screen. Order stays by name so
         a row never moves when it is changed; the ones that fill no column are muted, so the filled ones stand out. -->
    <div class="flex max-w-3xl flex-col gap-3">
      <p class="text-muted-color text-sm">{{ t('orderTracking.mappings.help') }}</p>
      @if (mappings().length) {
        <p-table [value]="rows()" dataKey="id" size="small" [rowHover]="true">
          <ng-template #header>
            <tr>
              <th scope="col">{{ t('orderTracking.mappings.type') }}</th>
              <th scope="col" class="w-52 sm:w-72">{{ t('orderTracking.mappings.column') }}</th>
            </tr>
          </ng-template>
          <ng-template #body let-mapping>
            <tr>
              <td>
                <span class="flex flex-col">
                  <span class="font-medium">{{ mapping.variantTypeName }}</span>
                  <span class="text-muted-color text-xs">
                    {{ t('orderTracking.mappings.products', { count: mapping.productCount }) }}
                  </span>
                </span>
              </td>
              <td>
                <p-select
                  [ngModel]="mapping.field"
                  (ngModelChange)="map(mapping, $event)"
                  [options]="fieldOptions()"
                  optionLabel="label"
                  optionValue="value"
                  [ariaLabel]="mapping.variantTypeName"
                  [disabled]="saving() === mapping.id"
                  fluid
                  [class]="
                    mapping.field === 'Ignored' ? '[&_.p-select-label]:text-muted-color' : ''
                  "
                />
              </td>
            </tr>
          </ng-template>
        </p-table>
      } @else {
        <app-empty-state icon="pi pi-sitemap" [message]="t('orderTracking.mappings.none')" />
      }
    </div>
  `,
})
export class MappingsTab {
  private readonly api = inject(OrderTrackingService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly mappings = input.required<readonly VariantMappingDto[]>();
  /** The table takes a mutable array; the input is read-only. */
  protected readonly rows = computed(() => [...this.mappings()]);
  readonly changed = output<void>();

  protected readonly fieldOptions = computed(() =>
    labelledOptions(this.t, LINE_FIELDS, 'orderTracking.lineField'),
  );
  protected readonly saving = signal<number | null>(null);

  protected async map(mapping: VariantMappingDto, field: LineField): Promise<void> {
    this.saving.set(mapping.id);
    try {
      await lastValueFrom(this.api.setVariantMapping(mapping.id, { field }));
      this.toast.success(this.t('orderTracking.mappings.saved'));
    } catch {
      // The interceptor said why; the read below puts the list back.
    } finally {
      this.saving.set(null);
      this.changed.emit();
    }
  }
}
