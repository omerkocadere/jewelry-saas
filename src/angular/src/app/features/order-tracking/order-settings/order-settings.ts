import { Component, computed, inject, input, linkedSignal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { LoadError, PageHeader } from '@shared/ui';
import { TabsModule } from 'primeng/tabs';
import { CatalogTab } from './catalog-tab/catalog-tab';
import { KindsTab } from './kinds-tab/kinds-tab';
import { MappingsTab } from './mappings-tab/mappings-tab';
import { StagesTab } from './stages-tab/stages-tab';
import { SyncTab } from './sync-tab/sync-tab';

const TABS = ['catalog', 'kinds', 'mappings', 'stages', 'sync'] as const;
type Tab = (typeof TABS)[number];

/**
 * The owner's side of the panel: what the staff pick from and how the web shop's orders are read.
 *
 * <ul>
 * <li><b>Ürünler</b> — the web shop's products, each given a kind, its groups, and whether it is picked
 * from stock or drawn: the sheet's three columns, set once per product instead of on every order.</li>
 * <li><b>Tür ve grup</b> — Kolye › Tasma, the two taps the staff find a piece by.</li>
 * <li><b>Varyant eşleme</b> — which line column each of the web shop's variant types fills.</li>
 * <li><b>Üretim aşamaları</b> — "Hazırlanıyor", "P18", "Sevke hazır".</li>
 * <li><b>Bağlantı</b> — the ikas store, the last read, and how far back orders are taken.</li>
 * </ul>
 *
 * <p>One read of the setup feeds every tab; a tab that changes it asks for it again.</p>
 */
@Component({
  selector: 'app-order-settings',
  imports: [
    CatalogTab,
    KindsTab,
    LoadError,
    MappingsTab,
    PageHeader,
    StagesTab,
    SyncTab,
    TabsModule,
  ],
  template: `
    <div class="mx-auto flex max-w-5xl flex-col gap-4">
      <app-page-header
        [title]="t('orderTracking.settings.title')"
        [subtitle]="t('orderTracking.settings.subtitle')"
        tagline
        backTo="/order-tracking"
      />

      @if (failed()) {
        <app-load-error [message]="t('orderTracking.settings.loadFailed')" (retry)="reload()" />
      } @else if (setup(); as setup) {
        <p-tabs [value]="activeTab()" (valueChange)="activeTab.set($any($event))" scrollable>
          <p-tablist>
            @for (key of tabs; track key) {
              <p-tab [value]="key">{{ t('orderTracking.settings.tab.' + key) }}</p-tab>
            }
          </p-tablist>
          <p-tabpanels>
            <p-tabpanel value="catalog">
              @if (activeTab() === 'catalog') {
                <app-catalog-tab [setup]="setup" />
              }
            </p-tabpanel>
            <p-tabpanel value="kinds">
              <app-kinds-tab [kinds]="setup.kinds" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="mappings">
              <app-mappings-tab [mappings]="setup.mappings" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="stages">
              <app-stages-tab [stages]="setup.stages" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="sync">
              <app-sync-tab [status]="setup.status" (changed)="reload()" />
            </p-tabpanel>
          </p-tabpanels>
        </p-tabs>
      } @else {
        <output class="text-muted-color flex justify-center py-12">
          <i class="pi pi-spin pi-spinner text-2xl" aria-hidden="true"></i>
          <span class="sr-only">{{ t('common.loading') }}</span>
        </output>
      }
    </div>
  `,
})
export class OrderSettings {
  private readonly api = inject(OrderTrackingService);
  protected readonly t = injectT();
  protected readonly tabs = TABS;
  /** `?tab=kinds` opens on that tab — the list's empty filters link straight to where they are set up. */
  readonly tab = input<string>();
  protected readonly activeTab = linkedSignal<Tab>(() => {
    const asked = this.tab();
    return TABS.find((key) => key === asked) ?? 'catalog';
  });

  private readonly setupResource = rxResource({
    // Suppressed: the page draws its own failure, with a retry.
    stream: () => this.api.getOrderTrackingSetup(suppressErrors()),
  });
  protected readonly setup = valueOr(this.setupResource, null);
  protected readonly failed = computed(() => !!this.setupResource.error() && !this.setup());

  protected reload(): void {
    this.setupResource.reload();
  }
}
