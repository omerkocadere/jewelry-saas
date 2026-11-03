import { DatePipe } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { rxResource, takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { IkasConnectionService } from '@core/api/ikas-connection/ikas-connection.service';
import type { DhlExportSetupDto, OrderTrackingStatusDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { SessionStore } from '@core/state';
import { runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { IkasConnectDialog } from '@shared/ikas/ikas-connect-dialog/ikas-connect-dialog';
import { formatDay, parseDay } from '@shared/utils/date-range';
import { subDays } from 'date-fns';
import { lastValueFrom, timer } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { DatePicker } from 'primeng/datepicker';
import { Message } from 'primeng/message';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { DatePresets } from '../../date-presets';

/**
 * The web shop the panel reads: the ikas store's connection (the same one the online orders use), when
 * products and orders were last read, a read on demand, and how far back web orders are taken in — and, beside
 * them, whether DHL's shipment Excel is read into the panel.
 */
@Component({
  selector: 'app-sync-tab',
  imports: [
    ButtonDirective,
    DatePicker,
    DatePipe,
    DatePresets,
    FormsModule,
    IkasConnectDialog,
    Message,
    ToggleSwitch,
  ],
  template: `
    <div class="flex flex-col gap-4">
      @if (!status().isConnected) {
        <p-message severity="warn" class="w-full">{{
          t('orderTracking.sync.notConnected')
        }}</p-message>
      } @else if (status().connectionRefusedAt; as refusedAt) {
        <!-- ikas refused the store's connection: the sync has stopped until it is connected again, below. -->
        <p-message severity="error" class="w-full">{{
          t('orderTracking.sync.refused', { date: refusedAt | date: 'dd.MM.yyyy HH:mm' })
        }}</p-message>
      }

      <section class="flex flex-col gap-2">
        <h3 class="font-semibold">{{ t('orderTracking.sync.store') }}</h3>
        <div class="flex flex-wrap items-center gap-3">
          <span class="text-sm">
            @if (connection()?.isConnected) {
              {{ t('marketplace.ikas.connect.current', { hint: connection()!.clientIdHint }) }}
            } @else {
              {{ t('orderTracking.sync.noStore') }}
            }
          </span>
          <button
            pButton
            type="button"
            severity="secondary"
            [outlined]="true"
            (click)="connectOpen.set(true)"
          >
            <i class="pi pi-link" aria-hidden="true"></i>
            {{ t('marketplace.ikas.connection') }}
          </button>
        </div>
      </section>

      <section class="flex flex-col gap-2">
        <h3 class="font-semibold">{{ t('orderTracking.sync.lastRead') }}</h3>
        <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          <dt class="text-muted-color">{{ t('orderTracking.sync.orders') }}</dt>
          <dd>
            {{
              status().ordersCheckedUntil
                ? (status().ordersCheckedUntil | date: 'dd.MM.yyyy HH:mm')
                : '—'
            }}
          </dd>
          <dt class="text-muted-color">{{ t('orderTracking.sync.catalog') }}</dt>
          <dd>
            {{
              status().catalogSyncedAt ? (status().catalogSyncedAt | date: 'dd.MM.yyyy HH:mm') : '—'
            }}
          </dd>
        </dl>
        <button
          pButton
          type="button"
          class="self-start"
          [disabled]="!status().isConnected || !!status().connectionRefusedAt || syncing()"
          (click)="syncNow()"
        >
          <i [class]="syncing() ? 'pi pi-spin pi-spinner' : 'pi pi-refresh'" aria-hidden="true"></i>
          {{ t('orderTracking.sync.now') }}
        </button>
      </section>

      <section class="flex flex-col gap-2">
        <h3 class="font-semibold">{{ t('orderTracking.sync.importFrom') }}</h3>
        <p class="text-muted-color text-sm">{{ t('orderTracking.sync.importFromHelp') }}</p>
        <div class="flex flex-wrap items-center gap-2">
          <p-datepicker
            #importFromPicker
            [(ngModel)]="importFrom"
            [maxDate]="today"
            [minDate]="earliest"
            [showIcon]="true"
            [showButtonBar]="true"
            [ariaLabel]="t('orderTracking.sync.importFrom')"
          >
            <ng-template #buttonbar>
              <app-date-presets
                [picker]="importFromPicker"
                [days]="[0, -7, -30, -90]"
                [clearable]="false"
              />
            </ng-template>
          </p-datepicker>
          <button
            pButton
            type="button"
            severity="secondary"
            [outlined]="true"
            [disabled]="!importFromChanged() || savingImportFrom()"
            (click)="saveImportFrom()"
          >
            <i
              [class]="savingImportFrom() ? 'pi pi-spin pi-spinner' : 'pi pi-check'"
              aria-hidden="true"
            ></i>
            {{ t('common.save') }}
          </button>
        </div>
      </section>

      <!-- DHL's Excel: off until the owner turns it on; the Kargolar page and the orders' bank-transfer figure follow it. -->
      <section class="flex flex-col gap-2">
        <h3 class="font-semibold">{{ t('orderTracking.settings.dhlExport') }}</h3>
        <label class="flex items-start gap-3" for="ot-dhl-export">
          <p-toggleswitch
            class="shrink-0"
            inputId="ot-dhl-export"
            [ariaLabel]="t('orderTracking.settings.dhlExport')"
            [ngModel]="dhlOn()"
            [disabled]="saving()"
            (ngModelChange)="setDhl($event)"
          />
          <span class="text-muted-color text-sm">{{
            t('orderTracking.settings.dhlExportHint')
          }}</span>
        </label>
      </section>
    </div>

    <app-ikas-connect-dialog
      [(visible)]="connectOpen"
      [connection]="connection()"
      (changed)="onConnectionChanged()"
    />
  `,
})
export class SyncTab {
  private readonly api = inject(OrderTrackingService);
  private readonly connectionApi = inject(IkasConnectionService);
  private readonly toast = inject(ToastHelper);
  private readonly session = inject(SessionStore);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  readonly status = input.required<OrderTrackingStatusDto>();
  /** Whether DHL's Excel is on, as the setup holds it. */
  readonly dhl = input.required<DhlExportSetupDto>();
  readonly changed = output<void>();

  private readonly connectionResource = rxResource({
    stream: () => this.connectionApi.getIkasConnection(),
  });
  protected readonly connection = valueOr(this.connectionResource, null);
  protected readonly connectOpen = signal(false);

  protected readonly today = new Date();
  /** A year back — the server's limit (`SetOrderImportFromCommandValidator.MaxDaysBack`). */
  protected readonly earliest = subDays(new Date(), 366);

  /**
   * The stored day — a `computed`, so the setup read again with the same day (after a sync, or a save on
   * another tab) is no change to what reads it. A source written as a function would be: a
   * `linkedSignal` re-runs whenever a signal its source reads changes, whatever the source returns.
   */
  private readonly storedImportFrom = computed(() => this.status().importFrom);

  /** The day picked, starting from the stored one — and starting over only when a new day is stored. */
  protected readonly importFrom = linkedSignal<string, Date | null>({
    source: this.storedImportFrom,
    computation: (stored) => parseDay(stored),
  });
  protected readonly importFromChanged = computed(() => {
    const picked = formatDay(this.importFrom());
    return !!picked && picked !== this.status().importFrom;
  });

  /** The switch as it shows: the stored answer, and starting over only when a new one is stored. */
  protected readonly dhlOn = linkedSignal(() => this.dhl().on);

  protected readonly syncing = signal(false);
  /** The DHL switch's save is on its way: the switch is closed until it lands, so two turns cannot race. */
  protected readonly saving = signal(false);
  protected readonly savingImportFrom = signal(false);

  // A refusal, in both: the interceptor said why.
  protected async syncNow(): Promise<void> {
    await runBusy(
      this.syncing,
      () => lastValueFrom(this.api.syncOrderTrackingNow({ refreshCatalog: true })),
      () => {
        this.toast.info(this.t('orderTracking.sync.queued'));
        // The read runs on the server's queue; the times are asked again shortly after — unless the tab is gone.
        timer(5_000)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe(() => this.changed.emit());
      },
    );
  }

  /** Shows the switch at once and sends it; a refusal puts it back. */
  protected async setDhl(on: boolean): Promise<void> {
    this.dhlOn.set(on);
    // A refusal puts the switch back; the interceptor said why.
    const saved = await runBusy(this.saving, () => lastValueFrom(this.api.setDhlExport({ on })));
    if (saved) {
      // The side menu's Kargolar row reads the session's flag, so it follows with no reload.
      this.session.setDhlExportOn(on);
      this.changed.emit();
    } else this.dhlOn.set(!on);
  }

  protected async saveImportFrom(): Promise<void> {
    const importFrom = formatDay(this.importFrom());
    if (!importFrom) return;
    await runBusy(
      this.savingImportFrom,
      () => lastValueFrom(this.api.setOrderImportFrom({ importFrom })),
      () => {
        this.toast.success(this.t('orderTracking.sync.importFromSaved'));
        this.changed.emit();
      },
    );
  }

  protected onConnectionChanged(): void {
    this.connectionResource.reload();
    this.changed.emit();
  }
}
