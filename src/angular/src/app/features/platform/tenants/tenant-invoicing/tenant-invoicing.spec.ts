import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { TenantInvoicingDto, TenantSearchDto } from '@core/api/models';
import { TenantInvoicingService } from '@core/api/tenant-invoicing/tenant-invoicing.service';
import { TenantsService } from '@core/api/tenants/tenants.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { TenantInvoicing } from './tenant-invoicing';

const GOLDMAN: TenantSearchDto = { id: 7, name: 'Goldman' };

/** A tenant on the counter's and the online orders' plan, in the demo, with no account yet. */
const FRESH: TenantInvoicingDto = {
  mode: 'Simulation',
  payFlexAccount: null,
  liveAllowed: false,
  sellsAtCounter: true,
  sellsOnline: true,
  canIssueCounter: true,
  canIssueOnline: false,
  autoIssueEnabled: false,
};

/** The same tenant with PayFlex's test account saved and its invoices going there. */
const WITH_TEST_ACCOUNT: TenantInvoicingDto = {
  ...FRESH,
  mode: 'PayFlexTest',
  payFlexAccount: {
    environment: 'Test',
    institutionId: 1000,
    username: 'DevTest',
    counterEArchivePrefix: 'KGA',
    onlineEArchivePrefix: 'ARI',
    eInvoicePrefix: 'KGF',
    senderAlias: 'defaultgb',
    verifiedAt: '2026-10-03T16:25:00Z',
    requiresResave: false,
  },
};

async function render(
  invoicing: TenantInvoicingDto = FRESH,
  tenant: TenantSearchDto | null = GOLDMAN,
) {
  const get = vi.fn(() => of({ ...invoicing }));
  const changeMode = vi.fn((_: number, command: { mode: TenantInvoicingDto['mode'] }) =>
    of({ ...invoicing, mode: command.mode }),
  );
  const remove = vi.fn(() =>
    of({ ...invoicing, payFlexAccount: null, mode: 'Simulation' as const }),
  );
  const confirmAction = vi.fn();

  await TestBed.configureTestingModule({
    imports: [TenantInvoicing],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: TenantInvoicingService,
        useValue: {
          getTenantInvoicing: get,
          changeTenantInvoicingMode: changeMode,
          removeTenantPayFlexAccount: remove,
        } as unknown as TenantInvoicingService,
      },
      {
        provide: TenantsService,
        useValue: { searchTenants: () => of([GOLDMAN]) } as unknown as TenantsService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(TenantInvoicing);
  if (tenant) fixture.componentRef.setInput('tenant', tenant);

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  // The component's own commands: reaching them is how a spec acts without driving a PrimeNG select button.
  const page = fixture.componentInstance as unknown as {
    changeMode(mode: TenantInvoicingDto['mode']): void;
    removeAccount(): void;
    modeOptions(): { value: string; disabled: boolean }[];
  };
  const el = fixture.nativeElement as HTMLElement;
  return { fixture, page, el, settle, get, changeMode, remove, confirmAction };
}

describe('TenantInvoicing', () => {
  it('asks the server nothing until a tenant is picked', async () => {
    const { get, el } = await render(FRESH, null);

    expect(get).not.toHaveBeenCalled();
    expect(el.querySelector('app-empty-state')).not.toBeNull();
    expect(el.querySelector('#tenant-invoicing-mode')).toBeNull();
  });

  it('reads the tenant it is handed — by its id — and shows its mode and account', async () => {
    const { get, el } = await render(WITH_TEST_ACCOUNT);

    expect(get).toHaveBeenCalledWith(7, expect.anything());
    expect(el.querySelector('#tenant-invoicing-mode')).not.toBeNull();
    expect(el.textContent).toContain('DevTest');
    expect(el.textContent).toContain('1000');
  });

  it('offers a PayFlex mode only with an account for its environment, and live only where the server allows it', async () => {
    const without = await render(FRESH);
    expect(without.page.modeOptions()).toEqual([
      expect.objectContaining({ value: 'Simulation', disabled: false }),
      expect.objectContaining({ value: 'PayFlexTest', disabled: true }),
      expect.objectContaining({ value: 'PayFlexLive', disabled: true }),
    ]);
    TestBed.resetTestingModule();

    const withTest = await render(WITH_TEST_ACCOUNT);
    expect(withTest.page.modeOptions()).toEqual([
      expect.objectContaining({ value: 'Simulation', disabled: false }),
      expect.objectContaining({ value: 'PayFlexTest', disabled: false }),
      // A test account is not a live one.
      expect.objectContaining({ value: 'PayFlexLive', disabled: true }),
    ]);
  });

  it('moves the named tenant to the mode picked, at once while its automatic run is off', async () => {
    const { page, changeMode, confirmAction, settle } = await render(WITH_TEST_ACCOUNT);

    page.changeMode('Simulation');
    await settle();

    expect(changeMode).toHaveBeenCalledWith(7, { mode: 'Simulation' });
    expect(confirmAction).not.toHaveBeenCalled();
  });

  it('asks first when the tenant has automatic invoicing on — a new mode switches it off', async () => {
    const { page, changeMode, confirmAction } = await render({
      ...WITH_TEST_ACCOUNT,
      autoIssueEnabled: true,
    });

    page.changeMode('Simulation');

    expect(confirmAction).toHaveBeenCalledOnce();
    expect(changeMode).not.toHaveBeenCalled();
  });

  it('asks before the account is removed', async () => {
    const { page, remove, confirmAction } = await render(WITH_TEST_ACCOUNT);

    page.removeAccount();

    expect(confirmAction).toHaveBeenCalledOnce();
    expect(remove).not.toHaveBeenCalled();
  });

  it('says which way of selling the saved account has no prefix for', async () => {
    const lacksCounter: TenantInvoicingDto = {
      ...WITH_TEST_ACCOUNT,
      payFlexAccount: { ...WITH_TEST_ACCOUNT.payFlexAccount!, counterEArchivePrefix: null },
    };
    const { el } = await render(lacksCounter);

    expect(el.querySelector('[data-testid="payflex-missing-counter"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="payflex-missing-online"]')).toBeNull();
  });

  it('asks nothing of a way the tenant does not sell by', async () => {
    // The counter's plan alone: the online prefix is no concern of this tenant's, and neither is its readiness.
    const counterOnly: TenantInvoicingDto = {
      ...WITH_TEST_ACCOUNT,
      sellsOnline: false,
      payFlexAccount: { ...WITH_TEST_ACCOUNT.payFlexAccount!, onlineEArchivePrefix: null },
    };
    const { el } = await render(counterOnly);

    expect(el.querySelector('[data-testid="payflex-missing-online"]')).toBeNull();
    expect(el.querySelector('[data-testid="ready-counter"]')).not.toBeNull();
    expect(el.querySelector('[data-testid="ready-online"]')).toBeNull();
  });

  it('tells which invoices can go out as things stand', async () => {
    const { el } = await render({ ...FRESH, canIssueCounter: true, canIssueOnline: false });

    expect(el.querySelector('[data-testid="ready-counter"]')?.textContent).toContain(
      'tenantInvoicing.ready.yes',
    );
    expect(el.querySelector('[data-testid="ready-online"]')?.textContent).toContain(
      'tenantInvoicing.ready.no',
    );
  });
});
