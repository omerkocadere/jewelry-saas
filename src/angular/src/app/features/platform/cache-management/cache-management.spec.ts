import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CacheManagementService } from '@core/api/cache-management/cache-management.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CacheManagement } from './cache-management';

/** The page, with the dialog that clears one tenant's `products` cache open on an empty id box. */
async function openTenantDialog() {
  const clearByTag = vi.fn((tag: string) => of({ tag }));

  await TestBed.configureTestingModule({
    imports: [CacheManagement],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      // The one sentence read back here: which bound a refused id is told.
      provideTranslocoTesting({ 'validation.min': '{{field}} >= {{min}}' }),
      {
        provide: CacheManagementService,
        useValue: {
          getTags: () => of([{ tag: 'products', isTenantScoped: true }]),
          clearByTag,
        } as unknown as CacheManagementService,
      },
      { provide: ConfirmDialogHelper, useValue: {} },
      { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(CacheManagement);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const page = fixture.componentInstance;
  page.openTenantTagDialog({ tag: 'products', isTenantScoped: true });
  await settle();

  return { page, clearByTag, settle };
}

/**
 * The tenant id typed through the box PrimeNG draws — an `ngModel` box, on no form. Told a least of 1
 * as `[min]`, the box moved a typed 0 up to 1 as focus left it, and on Enter: the dialog then offered,
 * and cleared, tenant 1's cache for an admin who typed 0. The box is told `[min]="0"` only; what
 * reads the id refuses a 0 and says so.
 */
describe('CacheManagement — the tenant whose cache is cleared', () => {
  /** The id box as PrimeNG drew it. */
  const idInput = () => document.querySelector<HTMLInputElement>('#tenantId')!;

  const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

  /** The dialog's own "Temizle". */
  const clearButton = () =>
    [...document.querySelectorAll<HTMLButtonElement>('[role="dialog"] button')].find((button) =>
      button.textContent?.includes('cache.dialogClear'),
    )!;

  /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
  const ENDINGS = [
    ['the box being left', 'leave'],
    ['Enter in the box', 'enter'],
  ] as const;

  it.each(ENDINGS)('offers no cache to clear for a typed 0, on %s', async (_, ending) => {
    const { page, clearByTag, settle } = await openTenantDialog();
    const typed = numberBox(idInput());

    typed.type('0');
    typed[ending]();
    await settle();

    // Still what the admin typed: the box has not turned it into the least it would take.
    expect(page.tenantIdInput()).toBe(0);
    expect(idInput().value).toBe('0');
    expect(page.resolvedTag()).toBeNull();
    expect(dialogText()).toContain('cache.dialogTenantIdLabel >= 1');
    // Not tenant 1's, which is what the box used to make of it.
    expect(dialogText()).not.toContain('t:1:products');
    expect(clearButton().disabled).toBe(true);

    clearButton().click();
    await settle();

    expect(clearByTag).not.toHaveBeenCalled();
  });

  it('clears the cache of the tenant typed', async () => {
    const { page, clearByTag, settle } = await openTenantDialog();
    const typed = numberBox(idInput());

    typed.type('5');
    typed.leave();
    await settle();

    expect(page.resolvedTag()).toBe('t:5:products');
    expect(dialogText()).not.toContain('cache.dialogTenantIdLabel >=');

    clearButton().click();
    await settle();

    expect(clearByTag).toHaveBeenCalledExactlyOnceWith('t:5:products');
  });

  it('says nothing over an empty box, and offers nothing', async () => {
    await openTenantDialog();

    expect(dialogText()).not.toContain('cache.dialogTenantIdLabel >=');
    expect(clearButton().disabled).toBe(true);
  });

  it('offers no tag for an id that is not a whole number', async () => {
    // The box hands over null, never NaN — but the tag is a string built from the id, and the
    // bound check treats "no figure" as nothing to refuse.
    const { page } = await openTenantDialog();

    page.tenantIdInput.set(Number.NaN);
    expect(page.resolvedTag()).toBeNull();

    page.tenantIdInput.set(1.5);
    expect(page.resolvedTag()).toBeNull();

    page.tenantIdInput.set(7);
    expect(page.resolvedTag()).toBe('t:7:products');
  });

  it('still keeps a minus sign out of the box', async () => {
    // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can be
    // typed under it.
    const { page } = await openTenantDialog();

    numberBox(idInput()).type('-5');

    expect(page.tenantIdInput()).toBe(5);
  });
});
