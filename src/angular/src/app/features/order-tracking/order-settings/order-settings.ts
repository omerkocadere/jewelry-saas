import { Component, computed, inject, input, linkedSignal, untracked } from '@angular/core';
import type { OrderTrackingSetupDto } from '@core/api/models';
import { rxResource } from '@angular/core/rxjs-interop';
import { tap } from 'rxjs';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { valueOr } from '@core/utils/resource-value';
import { LoadError, PageHeader } from '@shared/ui';
import { TabsModule } from 'primeng/tabs';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { CatalogTab } from './catalog-tab/catalog-tab';
import { ChoicesTab } from './choices-tab/choices-tab';
import { KindsTab } from './kinds-tab/kinds-tab';
import { MappingsTab } from './mappings-tab/mappings-tab';
import { StagesTab } from './stages-tab/stages-tab';
import { SyncTab } from './sync-tab/sync-tab';

/**
 * In the order they are used: the products are what the owner comes back to, the connection is set once. Where the
 * page opens does not follow this order — see {@link landingTab}.
 */
const TABS = ['catalog', 'kinds', 'mappings', 'stages', 'choices', 'sync'] as const;
type Tab = (typeof TABS)[number];

/** Where a tenant that opens this page has work waiting: the first step it has not done. */
const landingTab = (setup: OrderTrackingSetupDto): Tab => {
  if (!setup.status.catalogSyncedAt) return 'sync';
  return setup.kinds.length ? 'catalog' : 'kinds';
};

/**
 * The owner's side of the panel: what the staff pick from and how the web shop's orders are read.
 *
 * <ul>
 * <li><b>Ürünler</b> — the web shop's products, each given a kind, its groups, and whether it is picked
 * from stock or drawn: the sheet's three columns, set once per product instead of on every order.</li>
 * <li><b>Tür ve grup</b> — Kolye › Tasma, the two taps the staff find a piece by.</li>
 * <li><b>Varyant eşleme</b> — which line column each of the web shop's variant types fills.</li>
 * <li><b>Üretim aşamaları</b> — "Hazırlanıyor", "P18", "Sevke hazır".</li>
 * <li><b>Hazır seçenekler</b> — the platings and the notes the order forms offer to pick instead of typing.</li>
 * <li><b>Bağlantı</b> — the ikas store, the last read, and how far back orders are taken.</li>
 * </ul>
 *
 * <p>The tabs run by how often they are used — the products first, the connection, set once, last — and the
 * page opens on the first one that still has work, which is a different order: the connection until the products
 * are read, the kinds until there is one to file a product under, then the products. Decided once, when the
 * setup first arrives — a tab that saves must not move the owner off it.</p>
 *
 * <p>One read of the setup feeds every tab; a tab that changes it asks for it again.</p>
 */
@Component({
  selector: 'app-order-settings',
  imports: [
    CatalogTab,
    ChoicesTab,
    KindsTab,
    LoadError,
    MappingsTab,
    PageHeader,
    StagesTab,
    SyncTab,
    TabsModule,
  ],
  template: `
    <div class="max-w-9xl mx-auto flex flex-col gap-4">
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
                <app-catalog-tab [setup]="setup" (openTab)="activeTab.set($event)" />
              }
            </p-tabpanel>
            <p-tabpanel value="kinds">
              <app-kinds-tab [kinds]="setup.kinds" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="mappings">
              <app-mappings-tab [mappings]="setup.mappings" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="stages">
              <app-stages-tab [stages]="setup.stages" (changed)="lookups.reloadSetup()" />
            </p-tabpanel>
            <p-tabpanel value="choices">
              <app-choices-tab [choices]="setup.choices" (changed)="reload()" />
            </p-tabpanel>
            <p-tabpanel value="sync">
              <app-sync-tab [status]="setup.status" [dhl]="setup.dhl" (changed)="reload()" />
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
  protected readonly lookups = inject(OrderTrackingLookups);
  protected readonly t = injectT();
  protected readonly tabs = TABS;
  /** `?tab=kinds` opens on that tab — the list's empty filters link straight to where they are set up. */
  readonly tab = input<string>();
  private readonly setupResource = rxResource({
    // Suppressed: the page draws its own failure, with a retry. What it reads is handed to the panel's other pages, so
    // a save here asks the server once.
    stream: () =>
      this.api
        .getOrderTrackingSetup(suppressErrors())
        .pipe(tap((setup) => this.lookups.put(setup))),
  });
  protected readonly setup = valueOr(this.setupResource, null);

  /** Whether the setup has arrived — not what it holds, so a re-read of it does not count as news. */
  private readonly loaded = computed(() => this.setup() !== null);

  /**
   * Set when the page opens or the setup first arrives, and from there only by a tap. Deliberately not a
   * `computed` of the setup: saving on a tab re-reads it, and the owner would be moved off the tab they work on.
   * The setup is read untracked below for the same reason: a signal read inside the computation is a dependency
   * too, so each re-read would run it again and land the owner on the first tab.
   */
  protected readonly activeTab = linkedSignal<{ asked: string | undefined; loaded: boolean }, Tab>({
    source: () => ({ asked: this.tab(), loaded: this.loaded() }),
    computation: ({ asked, loaded }) => {
      const requested = TABS.find((key) => key === asked);
      if (requested) return requested;
      const setup = untracked(this.setup);
      return loaded && setup ? landingTab(setup) : 'catalog';
    },
  });
  protected readonly failed = computed(() => !!this.setupResource.error() && !this.setup());

  /** After a tab saved: read again, for this page and — handed on as it comes — the panel's other pages. */
  protected reload(): void {
    this.setupResource.reload();
  }
}
