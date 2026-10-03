import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  InvoicingSettingsDto,
  UpdateInvoicingSettingsCommand,
  UserProfileDto,
} from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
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
    taxOffice: 'Kadıköy',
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
  canIssueOnline: true,
  canIssueCounter: true,
  specialBaseCode: '805',
  vatPercent: 20,
};

/** A shop that only sells over the counter: no share set, no site, nothing shipped. */
const COUNTER_ONLY: InvoicingSettingsDto = {
  ...SAVED,
  laborSharePercent: null,
  seller: { ...SAVED.seller, webAddress: null },
  carrier: { title: null, taxNumber: null },
  autoIssueEnabled: false,
  autoIssueSince: null,
  autoIssueCheckedUntil: null,
  canIssueOnline: false,
};

type RuleForm = FieldTree<{ seller: { taxOffice: string } }>;

async function render(modules: TenantModule[], saved: InvoicingSettingsDto = SAVED) {
  const update = vi.fn((command: UpdateInvoicingSettingsCommand) =>
    // The server keeps what it was sent, trimmed.
    of({
      ...saved,
      seller: { ...saved.seller, ...command.seller, taxOffice: command.seller.taxOffice.trim() },
    }),
  );

  await TestBed.configureTestingModule({
    imports: [InvoicingSettings],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      {
        provide: InvoicingService,
        useValue: {
          getInvoicingSettings: () => of({ ...saved }),
          updateInvoicingSettings: update,
        } as unknown as InvoicingService,
      },
      {
        provide: MarketplaceInvoicingService,
        useValue: {
          // Another card's save answers with the whole settings, as every command does.
          setInvoiceAutoIssue: ({ enabled }: { enabled: boolean }) =>
            of({ ...saved, autoIssueEnabled: enabled }),
        } as unknown as MarketplaceInvoicingService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction: vi.fn() } },
    ],
  }).compileComponents();

  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'owner@example.com',
    firstName: 'A',
    lastName: 'B',
    roles: [AppRoles.TenantAdmin],
    enabledModules: modules,
  } as unknown as UserProfileDto);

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
  const el = fixture.nativeElement as HTMLElement;
  const submit = async () => {
    el.querySelector('form')!.dispatchEvent(new Event('submit', { cancelable: true }));
    await settle();
  };
  return { fixture, page, update, settle, submit, el };
}

describe('InvoicingSettings', () => {
  it('keeps what the owner is typing in the rule when another card saves', async () => {
    const { page, settle } = await render(['Core', 'Marketplace']);

    page.ruleForm.seller.taxOffice().value.set('Erenköy');
    await page.turnAutoOff();
    await settle();

    expect(page.ruleForm.seller.taxOffice().value()).toBe('Erenköy');
  });

  it('shows what the server kept once the rule itself is saved', async () => {
    const { page, update, submit } = await render(['Core', 'Marketplace']);

    page.ruleForm.seller.taxOffice().value.set('  Erenköy  ');
    await submit();

    expect(update).toHaveBeenCalledOnce();
    expect(page.ruleForm.seller.taxOffice().value()).toBe('Erenköy');
  });

  it('asks a shop with online orders for the site, the carrier and the automatic run', async () => {
    const { el } = await render(['Core', 'Marketplace']);

    expect(el.querySelector('#sellerWeb')).not.toBeNull();
    expect(el.querySelector('#carrierTitle')).not.toBeNull();
    expect(el.querySelector('#invoicing-auto')).not.toBeNull();
  });

  it('asks a counter-only shop for none of what only an online order’s invoice needs', async () => {
    const { el } = await render(['Core'], COUNTER_ONLY);

    expect(el.querySelector('#sellerTitle')).not.toBeNull();
    expect(el.querySelector('#sellerWeb')).toBeNull();
    expect(el.querySelector('#carrierTitle')).toBeNull();
    expect(el.querySelector('#invoicing-auto')).toBeNull();
  });

  it('saves a counter-only shop’s seller with no share, no site and no carrier', async () => {
    const { update, submit } = await render(['Core'], COUNTER_ONLY);

    await submit();

    expect(update).toHaveBeenCalledOnce();
    expect(update.mock.calls[0][0]).toMatchObject({
      laborSharePercent: null,
      seller: { title: 'Altın Kuyumculuk', webAddress: null },
      carrier: { title: null, taxNumber: null },
    });
  });

  it('does not save a shop with online orders without the share its orders are split by', async () => {
    const { update, submit } = await render(['Marketplace'], COUNTER_ONLY);

    await submit();

    expect(update).not.toHaveBeenCalled();
  });

  /**
   * A shop that sells both ways may save an account with one e-Arşiv prefix — the server asks for one at
   * least. The other way of selling then cannot be invoiced through PayFlex, and the owner has to read
   * that here: at the counter it is the stock officer who meets the refusal, and cannot fix it.
   */
  describe('an account that cannot number every kind of sale the shop makes', () => {
    const through = (
      prefixes: { counter: string | null; online: string | null },
      canIssueCounter: boolean,
    ): InvoicingSettingsDto => ({
      ...SAVED,
      mode: 'PayFlexTest',
      canIssueCounter,
      payFlexAccount: {
        environment: 'Test',
        institutionId: 4242,
        username: 'kuyumcu',
        counterEArchivePrefix: prefixes.counter,
        onlineEArchivePrefix: prefixes.online,
        eInvoicePrefix: 'KGF',
        senderAlias: 'defaultgb',
        verifiedAt: '2026-10-02T00:00:00Z',
        requiresResave: false,
      },
    });

    const notes = (el: HTMLElement) => ({
      counterPrefix: el.querySelector('[data-testid="payflex-missing-counter"]'),
      onlinePrefix: el.querySelector('[data-testid="payflex-missing-online"]'),
      counterNotReady: el.querySelector('[data-testid="counter-not-ready"]'),
    });

    it('says so where the counter prefix is missing, and that a fiş cannot be invoiced now', async () => {
      const { el } = await render(
        ['Core', 'Marketplace'],
        through({ counter: null, online: 'ARI' }, false),
      );

      expect(notes(el).counterPrefix).not.toBeNull();
      expect(notes(el).counterNotReady).not.toBeNull();
      expect(notes(el).onlinePrefix).toBeNull();
    });

    it('says so where the internet prefix is missing', async () => {
      const { el } = await render(
        ['Core', 'Marketplace'],
        through({ counter: 'KGA', online: null }, true),
      );

      expect(notes(el).onlinePrefix).not.toBeNull();
      expect(notes(el).counterPrefix).toBeNull();
      expect(notes(el).counterNotReady).toBeNull();
    });

    it('says nothing where the account numbers both', async () => {
      const { el } = await render(
        ['Core', 'Marketplace'],
        through({ counter: 'KGA', online: 'ARI' }, true),
      );

      expect(notes(el)).toEqual({ counterPrefix: null, onlinePrefix: null, counterNotReady: null });
    });

    it('asks nothing of a way the shop does not sell by', async () => {
      // Online orders only: the counter's prefix is no concern of this shop's, and neither is the counter.
      const { el } = await render(
        ['Marketplace'],
        through({ counter: null, online: 'ARI' }, false),
      );

      expect(notes(el).counterPrefix).toBeNull();
      expect(notes(el).counterNotReady).toBeNull();
    });
  });
});
