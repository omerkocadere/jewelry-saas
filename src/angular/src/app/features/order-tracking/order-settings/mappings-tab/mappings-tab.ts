import { Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { LineField, VariantMappingDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { EmptyState } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { Select } from 'primeng/select';
import { LINE_FIELDS, labelled } from '../../order-labels';

/**
 * Which line column each of the web shop's variant types fills — "Zincir Uzunluğu" is the size, "Figür
 * Çeşitleri" the figure. A type the catalogue met for the first time is filed under a guess from its name;
 * changing one rereads the web orders already in the panel so they are filed the new way.
 */
@Component({
  selector: 'app-mappings-tab',
  imports: [EmptyState, FormsModule, Select],
  template: `
    <div class="flex flex-col gap-3">
      <p class="text-muted-color text-sm">{{ t('orderTracking.mappings.help') }}</p>
      @if (mappings().length) {
        <ul class="divide-surface border-surface rounded-border divide-y border">
          @for (mapping of mappings(); track mapping.id) {
            <li class="flex flex-col gap-2 p-3 sm:flex-row sm:items-center sm:justify-between">
              <span class="flex flex-col">
                <span class="font-medium">{{ mapping.variantTypeName }}</span>
                <span class="text-muted-color text-xs">
                  {{ t('orderTracking.mappings.products', { count: mapping.productCount }) }}
                </span>
              </span>
              <p-select
                [ngModel]="mapping.field"
                (ngModelChange)="map(mapping, $event)"
                [options]="fieldOptions()"
                optionLabel="label"
                optionValue="value"
                [ariaLabel]="mapping.variantTypeName"
                [disabled]="saving() === mapping.id"
                class="w-full sm:w-72"
              />
            </li>
          }
        </ul>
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
  readonly changed = output<void>();

  protected readonly fieldOptions = computed(() => labelled(LINE_FIELDS, 'lineField', this.t));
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
