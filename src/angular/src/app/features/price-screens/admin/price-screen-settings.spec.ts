import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TenantSettingsDto } from '@core/api/models';
import { SettingsService } from '@core/api/settings/settings.service';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { lastValueFrom, of, throwError, type Observable } from 'rxjs';
import { beforeEach, describe, expect, it, vi, type Mock } from 'vitest';
import { READ_IMAGE_SIZE, type ImageSize } from './logo-shape';
import { PriceScreenSettings } from './price-screen-settings';

interface ConfirmOptions {
  readonly onSuccess?: () => void;
}

describe('PriceScreenSettings', () => {
  let fixture: ComponentFixture<PriceScreenSettings>;
  let settings: { showCurrenciesOnPriceScreens: boolean };
  let update: Mock<(command: unknown) => Observable<void>>;
  let upload: Mock<(body: { file: Blob }) => Observable<string>>;
  let confirmAction: Mock<(operation: () => Observable<unknown>, options: ConfirmOptions) => void>;
  let patchTenantSettings: Mock<(patch: Partial<TenantSettingsDto>) => void>;
  /** What the browser reads off the picked file — a landscape logo unless a case says otherwise. */
  let imageSize: ImageSize | null;

  async function render(shown: boolean, logoUrl: string | null = null): Promise<void> {
    settings = { showCurrenciesOnPriceScreens: shown };

    await TestBed.configureTestingModule({
      imports: [PriceScreenSettings],
      providers: [
        providePrimeNG({}),
        provideRouter([]),
        provideTranslocoTesting(),
        {
          provide: SettingsService,
          useValue: {
            updatePriceScreenCurrencies: update,
            uploadTenantLogo: upload,
            removeTenantLogo: () => of(undefined),
          },
        },
        {
          provide: LookupData,
          useValue: { tenantSettings: signal(settings), patchTenantSettings },
        },
        { provide: ConfirmDialogHelper, useValue: { confirmAction, confirmRemove: vi.fn() } },
        { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
        { provide: READ_IMAGE_SIZE, useValue: () => Promise.resolve(imageSize) },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(PriceScreenSettings);
    fixture.componentRef.setInput('logoUrl', logoUrl);
    await fixture.whenStable();
  }

  function press(label: string): void {
    const button = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find(
      (candidate) => candidate.textContent?.includes(label),
    );
    if (!button) throw new Error(`No button labelled ${label}`);
    button.click();
  }

  beforeEach(() => {
    update = vi.fn(() => of(undefined));
    upload = vi.fn(() => of('https://cdn.example/logo-2.webp'));
    confirmAction = vi.fn();
    patchTenantSettings = vi.fn();
    imageSize = { width: 1200, height: 400 };
  });

  async function pick(): Promise<File> {
    const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'input[type=file]',
    )!;
    const file = new File(['png'], 'logo.png', { type: 'image/png' });
    Object.defineProperty(input, 'files', { value: [file] });
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    return file;
  }

  /**
   * Showing a kur on a shop's screen is the evidence the ministry fines for, so the switch is never a
   * plain toggle: the notice comes first, and the consent is only sent once it is accepted.
   */
  it('asks for the legal notice before showing currencies, and sends nothing until it is accepted', async () => {
    await render(false);

    press('priceScreens.currencies.show');

    expect(confirmAction).toHaveBeenCalledOnce();
    expect(update).not.toHaveBeenCalled();
  });

  it('records the consent the notice was accepted with', async () => {
    await render(false);
    press('priceScreens.currencies.show');
    const [operation, options] = confirmAction.mock.calls[0];

    await lastValueFrom(operation());
    options.onSuccess?.();

    expect(update).toHaveBeenCalledWith({ show: true, acceptLegalNotice: true });
    expect(patchTenantSettings).toHaveBeenCalledWith({ showCurrenciesOnPriceScreens: true });
  });

  it('hides currencies without asking', async () => {
    await render(true);

    press('priceScreens.currencies.hide');
    await fixture.whenStable();

    expect(confirmAction).not.toHaveBeenCalled();
    expect(update).toHaveBeenCalledWith({ show: false, acceptLegalNotice: false });
    expect(patchTenantSettings).toHaveBeenCalledWith({ showCurrenciesOnPriceScreens: false });
  });

  it('keeps currencies shown when hiding them fails', async () => {
    update.mockReturnValue(throwError(() => new HttpErrorResponse({ status: 500 })));
    await render(true);

    press('priceScreens.currencies.hide');
    await fixture.whenStable();

    expect(patchTenantSettings).not.toHaveBeenCalled();
  });

  it('shows an uploaded logo at once', async () => {
    await render(false);

    const file = await pick();

    expect(confirmAction).not.toHaveBeenCalled();
    expect(upload).toHaveBeenCalledWith({ file });
    const logo = (fixture.nativeElement as HTMLElement).querySelector('img');
    expect(logo?.getAttribute('src')).toBe('https://cdn.example/logo-2.webp');
  });

  /**
   * A header is a strip: 512 × 5000 would be drawn a few pixels wide. The owner is told so, with the size,
   * and decides — nothing is sent until they do.
   */
  it('asks before uploading a logo too tall for the header, and uploads once told to', async () => {
    imageSize = { width: 512, height: 5000 };
    await render(false);

    const file = await pick();

    expect(upload).not.toHaveBeenCalled();
    const [operation, options] = confirmAction.mock.calls[0] as unknown as [
      () => Observable<unknown>,
      { message: string },
    ];
    expect(options.message).toBe('priceScreens.logo.tall');

    await lastValueFrom(operation());
    fixture.detectChanges();

    expect(upload).toHaveBeenCalledWith({ file });
    expect((fixture.nativeElement as HTMLElement).querySelector('img')?.getAttribute('src')).toBe(
      'https://cdn.example/logo-2.webp',
    );
  });

  /** A file the browser cannot read goes straight to the server, which says what is wrong with it. */
  it('uploads without asking when the browser cannot read the size', async () => {
    imageSize = null;
    await render(false);

    await pick();

    expect(confirmAction).not.toHaveBeenCalled();
    expect(upload).toHaveBeenCalledOnce();
  });
});
