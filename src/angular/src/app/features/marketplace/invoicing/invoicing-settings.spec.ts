import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type { InvoicingSettingsDto, UpdateInvoicingSettingsCommand } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { InvoicingSettings } from './invoicing-settings';

/** A shop invoicing by itself, its rule and seller saved. */
const SAVED: InvoicingSettingsDto = {
  mode: 'Simulation',
  laborSharePercent: 20,
  seller: {
    title: 'Altın Kuyumculuk',
    taxNumber: '1234567890',
    taxOffice: '',
    addressLine: 'Moda Cad. 1',
    district: 'Kadıköy',
    city: 'İstanbul',
    phone: null,
    email: null,
    webAddress: 'https://altin.example',
  },
  carrier: { title: 'Yurtiçi Kargo', taxNumber: '9860008925' },
  payFlexAccount: null,
  autoIssueEnabled: true,
  autoIssueSince: '2026-10-01T09:00:00Z',
  autoIssueCheckedUntil: '2026-10-01T09:00:00Z',
  autoIssueHalt: null,
  autoIssueHaltedAt: null,
  liveAllowed: false,
  canIssue: true,
  specialBaseCode: '805',
  vatPercent: 20,
};

type RuleForm = FieldTree<{ seller: { taxOffice: string } }>;

async function render() {
  const update = vi.fn((command: UpdateInvoicingSettingsCommand) =>
    // The server keeps what it was sent, trimmed.
    of({ ...SAVED, seller: { ...SAVED.seller, ...command.seller, taxOffice: command.seller.taxOffice.trim() } }),
  );

  await TestBed.configureTestingModule({
    imports: [InvoicingSettings],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: MarketplaceInvoicingService,
        useValue: {
          getInvoicingSettings: () => of({ ...SAVED }),
          // Another card's save answers with the whole settings, as every command does.
          setInvoiceAutoIssue: ({ enabled }: { enabled: boolean }) => of({ ...SAVED, autoIssueEnabled: enabled }),
          updateInvoicingSettings: update,
        } as unknown as MarketplaceInvoicingService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(InvoicingSettings);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  // The component's own form and commands; reaching them is how a spec types without driving the inputs.
  const page = fixture.componentInstance as unknown as {
    ruleForm: RuleForm;
    turnAutoOff(): Promise<void>;
  };
  return { fixture, page, update, settle };
}

describe('InvoicingSettings', () => {
  it('keeps what the owner is typing in the rule when another card saves', async () => {
    const { page, settle } = await render();

    page.ruleForm.seller.taxOffice().value.set('Kadıköy');
    await page.turnAutoOff();
    await settle();

    expect(page.ruleForm.seller.taxOffice().value()).toBe('Kadıköy');
  });

  it('shows what the server kept once the rule itself is saved', async () => {
    const { fixture, page, update, settle } = await render();

    page.ruleForm.seller.taxOffice().value.set('  Kadıköy  ');
    (fixture.nativeElement as HTMLElement)
      .querySelector('form')!
      .dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();

    expect(update).toHaveBeenCalledOnce();
    expect(page.ruleForm.seller.taxOffice().value()).toBe('Kadıköy');
  });
});
