import {
  Component,
  computed,
  inject,
  linkedSignal,
  LOCALE_ID,
  signal,
  type WritableSignal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import type {
  DisplayCurrency,
  TenantSettingsDto,
  VaultTransferApprovalMode,
} from '@core/api/models';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { injectBoundRefusal } from '@shared/forms';
import { CURRENCY_OPTIONS } from '@shared/money';
import { Explain, FlagSelect, PageHeader } from '@shared/ui';
import { Card } from 'primeng/card';
import { InputNumber } from 'primeng/inputnumber';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { lastValueFrom, type Observable } from 'rxjs';

/** The most a seller's latitude may be, in percent — `UpdateSellerLatitudeCommandValidator`'s own. */
const MAX_SELLER_LATITUDE = 100;

@Component({
  selector: 'app-tenant-settings',
  imports: [
    PageHeader,
    FormsModule,
    Card,
    Message,
    Select,
    FlagSelect,
    ToggleSwitch,
    InputNumber,
    Explain,
  ],
  templateUrl: './tenant-settings.html',
})
export class TenantSettings {
  private readonly settingsClient = inject(SettingsService);
  private readonly lookupData = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  private readonly boundRefusal = injectBoundRefusal();
  protected readonly t = injectT();
  protected readonly locale = inject(LOCALE_ID);

  readonly pendingCurrency = signal<DisplayCurrency | null>(null);
  readonly savingPublicProducts = signal(false);
  readonly savingTransferMode = signal(false);

  /**
   * Read from LookupData rather than from a resource of this screen's own. Both would hold the same
   * row and only one would be patched on save — and this is the screen that changes the values
   * every other screen reads. Each save patches the cached row instead of calling `refresh()`,
   * which would refetch all five lookups to pick up one field.
   */
  readonly settings = this.lookupData.tenantSettings;

  protected readonly currencyOptions = CURRENCY_OPTIONS;

  protected readonly transferModeOptions = computed(() =>
    (['Open', 'RequirePermission', 'RequireApproval'] as const).map((value) => ({
      value,
      label: this.t(`vaultTransfer.mode.${value}`),
      hint: this.t(`vaultTransfer.modeHint.${value}`),
    })),
  );

  async onCurrencyChange(currency: DisplayCurrency): Promise<void> {
    this.pendingCurrency.set(currency);

    try {
      await lastValueFrom(this.settingsClient.updateCurrency({ currency }));
      this.lookupData.patchTenantSettings({ preferredCurrency: currency });
      this.toast.success(this.t('tenantSettings.currencySaved'));
    } catch {
      this.toast.error(this.t('tenantSettings.currencyUpdateError'));
    } finally {
      this.pendingCurrency.set(null);
    }
  }

  /**
   * How much ceremony this shop wants around moving value between its own drawers.
   *
   * A shop that believes it needs two people on a handover and does not is worse than one that knows
   * it, which is why {@link saveSetting} puts the old rule back rather than leaving the attempt on
   * screen.
   */
  async onTransferModeChange(mode: VaultTransferApprovalMode): Promise<void> {
    const previous = this.settings()?.vaultTransferApprovalMode ?? 'RequirePermission';

    await this.saveSetting(this.savingTransferMode, 'transferMode', {
      applied: { vaultTransferApprovalMode: mode },
      previous: { vaultTransferApprovalMode: previous },
      call: () => this.settingsClient.updateVaultTransferApproval({ mode }),
    });
  }

  /**
   * How far outside the shop's own figure staff may close a deal.
   *
   * <p>A draft rather than a direct bind: `p-inputnumber` writes on every keystroke, and each digit
   * on the way to "10" would be a rule the shop briefly had and a request the server briefly took.
   * Re-seeded whenever the saved value changes, so a rejected save shows what the shop actually has
   * rather than what was typed at it.</p>
   *
   * <p>Null while the box is empty: `p-inputnumber` hands over no figure for an emptied box. Read it
   * through {@link typedLatitude}.</p>
   */
  protected readonly latitudeDraft = linkedSignal<number | null>(
    () => this.settings()?.sellerLatitudePercent ?? 0,
  );

  /**
   * The latitude the box holds. An emptied box is no latitude at all — 0, the shop's price as the
   * limit — which is what the sentence under the box says of it and what leaving the box saves.
   */
  protected readonly typedLatitude = computed(() => this.latitudeDraft() ?? 0);

  protected readonly savingLatitude = signal(false);

  /**
   * Why the figure in the box is not saved — the bound it crossed, in the sentence a form's own bound
   * uses — or null.
   *
   * <p><b>Refused here, never moved by the box.</b> The box used to be told `[max]="100"`, and
   * PrimeNG's number box enforces a bound by moving the figure: as focus left it a typed 150 became
   * 100, and the same blur saved it — every seller free to sell at any price, on a figure nobody
   * typed. The box is now told only `[min]="0"`; a figure over the most stays in it as typed, this
   * says so under it, and {@link onLatitudeCommit} sends nothing.</p>
   */
  protected readonly latitudeRefusal = computed(() =>
    this.boundRefusal(this.latitudeDraft(), { most: MAX_SELLER_LATITUDE }, () =>
      this.t('tenantSettings.help.latitude.title'),
    ),
  );

  /** Commits the typed figure, if it is a different figure and one the shop may have. */
  async onLatitudeCommit(): Promise<void> {
    const previous = this.settings()?.sellerLatitudePercent ?? 0;
    const percent = this.typedLatitude();

    // Blur fires on every tab-through, including the ones that changed nothing.
    if (percent === previous) return;

    // Said under the box. The shop keeps the latitude it had, and the counter never sees this one:
    // `saveSetting` would have applied it to the session before the server answered.
    if (this.latitudeRefusal() !== null) return;

    await this.saveSetting(this.savingLatitude, 'latitude', {
      applied: { sellerLatitudePercent: percent },
      previous: { sellerLatitudePercent: previous },
      call: () => this.settingsClient.updateSellerLatitude({ percent }),
    });
  }

  async onAllowPublicProductsChange(value: boolean): Promise<void> {
    await this.saveSetting(this.savingPublicProducts, 'publicProducts', {
      applied: { allowPublicProducts: value },
      previous: { allowPublicProducts: !value },
      call: () => this.settingsClient.updateAllowPublicProducts({ allowPublicProducts: value }),
    });
  }

  /**
   * One optimistic settings write: apply it, send it, put it back if the server refuses.
   *
   * <p>Applied before the response so the control does not sit at its old value while the request
   * runs, and reverted on failure — a control here reports the <i>saved</i> setting, never the
   * attempted one. Written once because a toggle that keeps the position the server rejected is a
   * shop running on a rule it does not have, and that failure is invisible until it matters.</p>
   *
   * @param key The `tenantSettings.{key}Saved` / `{key}Error` message pair.
   */
  private async saveSetting(
    flag: WritableSignal<boolean>,
    key: string,
    settings: {
      applied: Partial<TenantSettingsDto>;
      previous: Partial<TenantSettingsDto>;
      call: () => Observable<unknown>;
    },
  ): Promise<void> {
    flag.set(true);
    this.lookupData.patchTenantSettings(settings.applied);

    try {
      await lastValueFrom(settings.call());
      this.toast.success(this.t(`tenantSettings.${key}Saved`));
    } catch {
      this.lookupData.patchTenantSettings(settings.previous);
      this.toast.error(this.t(`tenantSettings.${key}Error`));
    } finally {
      flag.set(false);
    }
  }
}
