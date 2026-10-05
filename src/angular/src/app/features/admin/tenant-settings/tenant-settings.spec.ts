import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TenantSettingsDto, UpdateSellerLatitudeCommand } from '@core/api/models';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { TenantSettings } from './tenant-settings';

/** The settings page of a shop whose sellers may go 10 % outside its price. */
async function render() {
  const settings = signal({
    preferredCurrency: 'TRY',
    allowPublicProducts: true,
    vaultTransferApprovalMode: 'Open',
    sellerLatitudePercent: 10,
  } as unknown as TenantSettingsDto);
  // The session's own copy of the settings, as every other screen reads it.
  const patchTenantSettings = vi.fn((patch: Partial<TenantSettingsDto>) =>
    settings.update((current) => ({ ...current, ...patch })),
  );
  const updateSellerLatitude = vi.fn((command: UpdateSellerLatitudeCommand) => of(command));

  await TestBed.configureTestingModule({
    imports: [TenantSettings],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The one sentence read back here: which bound a refused latitude is told.
      provideTranslocoTesting({ 'validation.max': '{{field}} <= {{max}}' }),
      { provide: LookupData, useValue: { tenantSettings: settings, patchTenantSettings } },
      {
        provide: SettingsService,
        useValue: { updateSellerLatitude } as unknown as SettingsService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(TenantSettings);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  return {
    host: fixture.nativeElement as HTMLElement,
    settings,
    patchTenantSettings,
    updateSellerLatitude,
    settle,
  };
}

/**
 * The latitude typed through the box PrimeNG draws — an `ngModel` box that saves as focus leaves it.
 * Told the most as `[max]`, the box moved a typed 150 to 100 on that blur and the same blur saved it:
 * every seller free to sell at any price, on a figure nobody typed. The box is told `[min]="0"` only;
 * a figure over the most is refused where it is read, and nothing is sent.
 */
describe('TenantSettings — the seller’s latitude', () => {
  /** The latitude box as PrimeNG drew it. */
  const box = (host: HTMLElement) => host.querySelector<HTMLInputElement>('#sellerLatitude')!;

  it('saves nothing for a latitude of 150 as the box is left', async () => {
    const { host, settings, patchTenantSettings, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.type('150');
    typed.leave();
    await settle();

    expect(updateSellerLatitude).not.toHaveBeenCalled();
    // Nor applied to the session ahead of the server's answer, where the counter would read it.
    expect(patchTenantSettings).not.toHaveBeenCalled();
    expect(settings().sellerLatitudePercent).toBe(10);
    // Still what the owner typed: the box has not turned it into the most it would take.
    expect(box(host).value).toBe('150 %');
    expect(host.textContent).toContain('tenantSettings.help.latitude.title <= 100');
  });

  it('says so while the figure is still being typed, in place of what it would mean', async () => {
    const { host, settle } = await render();

    numberBox(box(host)).type('150');
    await settle();

    expect(host.textContent).toContain('tenantSettings.help.latitude.title <= 100');
    // "A seller may go 150 % under the label" is a sentence about a rule the shop cannot have.
    expect(host.textContent).not.toContain('tenantSettings.latitudeMeaning');
  });

  it('saves the latitude typed', async () => {
    const { host, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.type('25');
    typed.leave();
    await settle();

    expect(updateSellerLatitude).toHaveBeenCalledExactlyOnceWith({ percent: 25 });
    expect(host.textContent).toContain('tenantSettings.latitudeMeaning');
    expect(host.textContent).not.toContain('<= 100');
  });

  it('reads an emptied box as no latitude at all, and saves that', async () => {
    // Not a figure moved: an empty box is the shop saying its sellers get none, and the page says
    // so under it before the box is left.
    const { host, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.clear();
    await settle();
    expect(host.textContent).toContain('tenantSettings.latitudeMeaningZero');

    typed.leave();
    await settle();

    expect(updateSellerLatitude).toHaveBeenCalledExactlyOnceWith({ percent: 0 });
  });

  it('takes the most itself', async () => {
    const { host, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.type('100');
    typed.leave();
    await settle();

    expect(updateSellerLatitude).toHaveBeenCalledExactlyOnceWith({ percent: 100 });
  });

  it('saves a figure typed back within the bound after a refusal', async () => {
    const { host, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.type('150');
    typed.leave();
    await settle();
    typed.type('15');
    typed.leave();
    await settle();

    expect(updateSellerLatitude).toHaveBeenCalledExactlyOnceWith({ percent: 15 });
    expect(host.textContent).not.toContain('<= 100');
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    const { host, updateSellerLatitude, settle } = await render();
    const typed = numberBox(box(host));

    typed.type('-5');
    typed.leave();
    await settle();

    expect(updateSellerLatitude).toHaveBeenCalledExactlyOnceWith({ percent: 5 });
  });
});
