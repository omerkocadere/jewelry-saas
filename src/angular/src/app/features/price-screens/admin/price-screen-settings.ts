import {
  Component,
  computed,
  ElementRef,
  inject,
  input,
  linkedSignal,
  signal,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { lastValueFrom } from 'rxjs';

/**
 * What every screen of the shop shares: the logo at the top of the board, and whether kurlar are on it.
 *
 * <p><b>The currency switch is a button that asks, not a toggle.</b> Showing a kur is what the
 * ministry treats as evidence of unlicensed exchange, so turning it on goes through a notice the owner
 * accepts — and a toggle cannot wait on a dialog: flipped, it reads "on" while the notice is still open,
 * and a dismissed notice leaves it nothing to flip back from. The line above the button reports only
 * what the server holds. Turning it off asks nothing.</p>
 */
@Component({
  selector: 'app-price-screen-settings',
  imports: [ButtonDirective, Card, RouterLink],
  templateUrl: './price-screen-settings.html',
})
export class PriceScreenSettings {
  /** The shop's logo as the screen list read it; `null` when the boards show the shop's name. */
  readonly logoUrl = input<string | null>(null);

  private readonly settingsApi = inject(SettingsService);
  private readonly lookup = inject(LookupData);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /** The logo on show: the list's, until this card uploads or removes one. */
  protected readonly logo = linkedSignal(() => this.logoUrl());
  protected readonly uploading = signal(false);
  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('logoInput');

  protected readonly currenciesShown = computed(
    () => this.lookup.tenantSettings()?.showCurrenciesOnPriceScreens ?? false,
  );
  protected readonly savingCurrencies = signal(false);

  protected pickLogo(): void {
    this.fileInput().nativeElement.click();
  }

  protected async onLogoChange(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = ''; // so the same file can be picked again after a refusal
    if (!file) return;

    this.uploading.set(true);
    try {
      this.logo.set(await lastValueFrom(this.settingsApi.uploadTenantLogo({ file })));
      this.toast.success(this.t('priceScreens.logo.uploaded'));
    } catch {
      // Toasted by the global interceptor, which names why the file was refused.
    } finally {
      this.uploading.set(false);
    }
  }

  protected removeLogo(): void {
    this.confirm.confirmRemove(() => this.settingsApi.removeTenantLogo(), {
      header: this.t('priceScreens.logo.removeTitle'),
      message: this.t('priceScreens.logo.removeMessage'),
      successMessage: this.t('priceScreens.logo.removed'),
      onSuccess: () => this.logo.set(null),
    });
  }

  protected showCurrencies(): void {
    this.confirm.confirmAction(
      () => this.settingsApi.updatePriceScreenCurrencies({ show: true, acceptLegalNotice: true }),
      {
        header: this.t('priceScreens.currencies.noticeTitle'),
        message: this.t('priceScreens.currencies.notice'),
        successMessage: this.t('priceScreens.currencies.shown'),
        severity: 'warn',
        acceptLabel: this.t('priceScreens.currencies.accept'),
        acceptSeverity: 'warn',
        onSuccess: () => this.lookup.patchTenantSettings({ showCurrenciesOnPriceScreens: true }),
      },
    );
  }

  protected async hideCurrencies(): Promise<void> {
    this.savingCurrencies.set(true);
    try {
      await lastValueFrom(
        this.settingsApi.updatePriceScreenCurrencies({ show: false, acceptLegalNotice: false }),
      );
      this.lookup.patchTenantSettings({ showCurrenciesOnPriceScreens: false });
      this.toast.success(this.t('priceScreens.currencies.hidden'));
    } catch {
      // Toasted by the global interceptor; the line above still says what the server holds.
    } finally {
      this.savingCurrencies.set(false);
    }
  }
}
