import { Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LookupDataService } from '@core/data/lookup-data.service';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/services';
import { PageHeaderComponent } from '@shared/ui';
import { Button } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { finalize, tap } from 'rxjs';
import {
  DisplayCurrency,
  SettingsClient,
  UpdateAllowPublicProductsCommand,
  UpdateTenantCurrencyCommand,
} from '@core/api/api-client';

@Component({
  selector: 'app-tenant-settings',
  imports: [PageHeaderComponent, FormsModule, Button, Card, Message, ToggleSwitch],
  templateUrl: './tenant-settings.html',
})
export class TenantSettingsComponent {
  private readonly settingsClient = inject(SettingsClient);
  private readonly lookupDataService = inject(LookupDataService);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly pendingCurrency = signal<DisplayCurrency | null>(null);
  readonly savingPublicProducts = signal(false);

  private readonly settingsResource = rxResource({
    stream: () => this.settingsClient.getSettings(),
  });

  readonly settings = this.settingsResource.value;

  readonly currencyOptions: { label: string; value: DisplayCurrency; flagCode: string }[] = [
    { label: '₺ Türk Lirası', value: 'TRY', flagCode: 'tr' },
    { label: '$ US Dollar', value: 'USD', flagCode: 'us' },
    { label: '€ Euro', value: 'EUR', flagCode: 'de' },
  ];

  onCurrencyChange(currency: DisplayCurrency): void {
    if (currency === this.settings()?.preferredCurrency) return;

    this.pendingCurrency.set(currency);

    const request: UpdateTenantCurrencyCommand = { currency };
    this.settingsClient
      .updateCurrency(request)
      .pipe(
        tap(() => {
          this.settingsResource.value.update((s) =>
            s ? { ...s, preferredCurrency: currency } : s,
          );
          this.lookupDataService.refresh();
          this.toast.success(this.t('tenantSettings.currencySaved'));
        }),
        finalize(() => this.pendingCurrency.set(null)),
      )
      .subscribe({
        error: () => this.toast.error(this.t('tenantSettings.currencyUpdateError')),
      });
  }

  onAllowPublicProductsChange(value: boolean): void {
    this.savingPublicProducts.set(true);

    const command: UpdateAllowPublicProductsCommand = { allowPublicProducts: value };
    this.settingsClient
      .updateAllowPublicProducts(command)
      .pipe(
        tap(() => {
          this.settingsResource.value.update((s) => (s ? { ...s, allowPublicProducts: value } : s));
          this.toast.success(this.t('tenantSettings.publicProductsSaved'));
        }),
        finalize(() => this.savingPublicProducts.set(false)),
      )
      .subscribe({
        error: () => {
          this.settingsResource.value.update((s) =>
            s ? { ...s, allowPublicProducts: !value } : s,
          );
          this.toast.error(this.t('tenantSettings.publicProductsError'));
        },
      });
  }
}
