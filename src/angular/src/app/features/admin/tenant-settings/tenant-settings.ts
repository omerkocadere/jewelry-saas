import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { DisplayCurrency } from '@core/api/models';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { CURRENCY_OPTIONS } from '@shared/constants/currency.constants';
import { FlagSelect, PageHeader } from '@shared/ui';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { lastValueFrom } from 'rxjs';

@Component({
  selector: 'app-tenant-settings',
  imports: [PageHeader, FormsModule, Card, Message, FlagSelect, ToggleSwitch],
  templateUrl: './tenant-settings.html',
})
export class TenantSettings {
  private readonly settingsClient = inject(SettingsService);
  private readonly lookupData = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly pendingCurrency = signal<DisplayCurrency | null>(null);
  readonly savingPublicProducts = signal(false);

  /**
   * Read from LookupData rather than from a resource of this screen's own. Both would hold the same
   * row and only one would be patched on save — and this is the screen that changes the values
   * every other screen reads. Each save patches the cached row instead of calling `refresh()`,
   * which would refetch all five lookups to pick up one field.
   */
  readonly settings = this.lookupData.tenantSettings;

  protected readonly currencyOptions = CURRENCY_OPTIONS;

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

  async onAllowPublicProductsChange(value: boolean): Promise<void> {
    this.savingPublicProducts.set(true);

    // Applied before the response so the switch does not sit at its old position while the request
    // runs, and put back on failure — the toggle reports the saved state, not the attempted one.
    this.lookupData.patchTenantSettings({ allowPublicProducts: value });

    try {
      await lastValueFrom(
        this.settingsClient.updateAllowPublicProducts({ allowPublicProducts: value }),
      );
      this.toast.success(this.t('tenantSettings.publicProductsSaved'));
    } catch {
      this.lookupData.patchTenantSettings({ allowPublicProducts: !value });
      this.toast.error(this.t('tenantSettings.publicProductsError'));
    } finally {
      this.savingPublicProducts.set(false);
    }
  }
}
