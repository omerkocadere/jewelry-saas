import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import { provideRouter } from '@angular/router';
import { InvoicingService } from '@core/api/invoicing/invoicing.service';
import { MarketplaceInvoicingService } from '@core/api/marketplace-invoicing/marketplace-invoicing.service';
import type {
  InvoicingSettingsDto,
  SetInvoiceAutoIssueCommand,
  UpdateInvoicingSettingsCommand,
  UserProfileDto,
} from '@core/api/models';
import { AppRoles, type TenantModule } from '@core/constants';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, type Observable } from 'rxjs';
import { describe, expect, it, vi, type Mock } from 'vitest';
import { InvoicingSettings } from './invoicing-settings';

/** A tenant invoicing by itself, its rule and seller saved. */
const SAVED: InvoicingSettingsDto = {
  mode: 'Simulation',
  laborSharePercent: 20,
  onlineItemName: 'Kişiselleştirilebilir takı',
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
  autoIssueEnabled: true,
  autoIssueSince: '2026-10-01T09:00:00Z',
  autoIssueCheckedUntil: '2026-10-01T09:00:00Z',
  autoIssueStalled: false,
  autoIssueHalt: null,
  autoIssueHaltedAt: null,
  canIssueOnline: true,
  canIssueCounter: true,
  specialBaseCode: '805',
  exemptionCode: '230',
  vatPercent: 20,
};

/** A tenant that only sells over the counter: no share set, no site, nothing shipped. */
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

type RuleForm = FieldTree<{
  laborSharePercent: number | null;
  onlineItemName: string;
  seller: { taxOffice: string };
}>;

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
      // The two sentences read back here: which bound a refused share is told.
      provideTranslocoTesting({
        'validation.min': '{{field}} >= {{min}}',
        'validation.max': '{{field}} <= {{max}}',
      }),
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
          setInvoiceAutoIssue: vi.fn(({ enabled }: SetInvoiceAutoIssueCommand) =>
            of({ ...saved, autoIssueEnabled: enabled }),
          ),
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

  // A message is translated as it is drawn, so its sentence has to be loaded before the page is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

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
    autoFrom: { set(day: Date | null): void; (): Date | null };
    turnAutoOn(): void;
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

  it('asks a tenant with online orders for the site, the carrier and the automatic run', async () => {
    const { el } = await render(['Core', 'Marketplace']);

    expect(el.querySelector('#sellerWeb')).not.toBeNull();
    expect(el.querySelector('#carrierTitle')).not.toBeNull();
    expect(el.querySelector('#invoicing-auto')).not.toBeNull();
  });

  /**
   * Whether the run has stopped running is the server's to say — by its own clock and the run's own
   * schedule. The page used to judge it from the device's clock against a copy of that schedule.
   */
  it('says the automatic run is not running when the server says it has stalled', async () => {
    const { el } = await render(['Core', 'Marketplace'], { ...SAVED, autoIssueStalled: true });

    const card = el.querySelector('#invoicing-auto')?.closest('p-card')?.textContent ?? '';
    expect(card).toContain('invoicing.auto.stale');
    expect(card).not.toContain('invoicing.auto.since');
  });

  /**
   * An owner who switched the run off for a while picks the day it starts from: the confirm names that
   * day, and the run is asked for it — as the calendar day, never an instant a time zone could move.
   */
  it('starts the run from the day picked, and says so before it does', async () => {
    const { page } = await render(['Core', 'Marketplace'], { ...SAVED, autoIssueEnabled: false });
    const confirm = TestBed.inject(ConfirmDialogHelper).confirmAction as Mock;
    const switchOn = TestBed.inject(MarketplaceInvoicingService)
      .setInvoiceAutoIssue as unknown as Mock;

    page.autoFrom.set(new Date(2026, 9, 18));
    page.turnAutoOn();

    const [action, options] = confirm.mock.calls[0] as [
      () => Observable<unknown>,
      { message: string },
    ];
    expect(options.message).toContain('invoicing.auto.confirm.from.day');
    await firstValueFrom(action());
    expect(switchOn).toHaveBeenCalledWith({ enabled: true, fromDay: '2026-10-18' });
    expect(page.autoFrom()).toBeNull();
  });

  it('starts the run from the moment it is switched on when no day is picked', async () => {
    const { page } = await render(['Core', 'Marketplace'], { ...SAVED, autoIssueEnabled: false });
    const confirm = TestBed.inject(ConfirmDialogHelper).confirmAction as Mock;
    const switchOn = TestBed.inject(MarketplaceInvoicingService)
      .setInvoiceAutoIssue as unknown as Mock;

    page.turnAutoOn();

    const [action, options] = confirm.mock.calls[0] as [
      () => Observable<unknown>,
      { message: string },
    ];
    expect(options.message).toContain('invoicing.auto.confirm.from.now');
    await firstValueFrom(action());
    expect(switchOn).toHaveBeenCalledWith({ enabled: true, fromDay: undefined });
  });

  it('takes the run as running on the server’s word, however long ago it last looked', async () => {
    // Checked ten days before this suite runs, and not stalled: the device's clock has no say.
    const { el } = await render(['Core', 'Marketplace'], { ...SAVED, autoIssueStalled: false });

    const card = el.querySelector('#invoicing-auto')?.closest('p-card')?.textContent ?? '';
    expect(card).toContain('invoicing.auto.since');
    expect(card).toContain('invoicing.auto.checkedUntil');
    expect(card).not.toContain('invoicing.auto.stale');
  });

  it('keeps the ikas panel folded while the product name and the carrier are both saved', async () => {
    const { el } = await render(['Core', 'Marketplace']);

    expect(el.querySelector('p-accordion-header')?.getAttribute('aria-expanded')).toBe('false');
  });

  it('leaves the ikas panel the owner opened open when another card saves', async () => {
    const { el, page, settle } = await render(['Core', 'Marketplace']);

    el.querySelector<HTMLElement>('p-accordion-header button, p-accordion-header')!.click();
    await settle();
    expect(el.querySelector('p-accordion-header')?.getAttribute('aria-expanded')).toBe('true');

    // A new settings object, the product name and the carrier as they were.
    await page.turnAutoOff();
    await settle();

    expect(el.querySelector('p-accordion-header')?.getAttribute('aria-expanded')).toBe('true');
  });

  it('opens the ikas panel by itself while the carrier is still empty — its boxes are required', async () => {
    const { el } = await render(['Core', 'Marketplace'], {
      ...SAVED,
      carrier: { title: null, taxNumber: null },
    });

    expect(el.querySelector('p-accordion-header')?.getAttribute('aria-expanded')).toBe('true');
  });

  it('asks a counter-only tenant for none of what only an online order’s invoice needs', async () => {
    const { el } = await render(['Core'], COUNTER_ONLY);

    expect(el.querySelector('#sellerTitle')).not.toBeNull();
    expect(el.querySelector('#sellerWeb')).toBeNull();
    expect(el.querySelector('#carrierTitle')).toBeNull();
    expect(el.querySelector('#invoicing-auto')).toBeNull();
    expect(el.querySelector('#onlineItemName')).toBeNull();
    expect(el.textContent).not.toContain('invoicing.rule.lawOnline');
  });

  it('names what an online order’s invoice sells from a box of its own, and saves it', async () => {
    const { page, update, submit, el } = await render(['Core', 'Marketplace']);

    expect(el.querySelector('#onlineItemName')).not.toBeNull();
    page.ruleForm.onlineItemName().value.set('Özel tasarım takı');
    await submit();

    expect(update).toHaveBeenCalledOnce();
    expect(update.mock.calls[0][0].onlineItemName).toBe('Özel tasarım takı');
  });

  it('does not save a tenant with online orders whose product name was emptied', async () => {
    const { page, update, submit } = await render(['Core', 'Marketplace']);

    page.ruleForm.onlineItemName().value.set('');
    await submit();

    expect(update).not.toHaveBeenCalled();
  });

  it('states both rules: the exemption an order’s invoice carries and the special base a fiş’s does', async () => {
    const { el } = await render(['Core', 'Marketplace']);

    // Each read off its own message: 'invoicing.rule.law' is a prefix of 'invoicing.rule.lawOnline',
    // so asked of the page's whole text it passed with the counter's message gone.
    const said = (id: string) =>
      el.querySelector(`[data-testid="${id}"]`)?.textContent?.trim() ?? null;
    expect(said('online-law')).toBe('invoicing.rule.lawOnline');
    expect(said('counter-law')).toBe('invoicing.rule.law');
  });

  it('saves a counter-only tenant’s seller with no share, no site and no carrier', async () => {
    const { update, submit } = await render(['Core'], COUNTER_ONLY);

    await submit();

    expect(update).toHaveBeenCalledOnce();
    expect(update.mock.calls[0][0]).toMatchObject({
      laborSharePercent: null,
      seller: { title: 'Altın Kuyumculuk', webAddress: null },
      carrier: { title: null, taxNumber: null },
    });
  });

  it('does not save a tenant with online orders without the share its orders are split by', async () => {
    const { update, submit } = await render(['Marketplace'], COUNTER_ONLY);

    await submit();

    expect(update).not.toHaveBeenCalled();
  });

  /**
   * The share typed through the box PrimeNG draws, not written to the field. A bound handed to that
   * box is a clamp: as focus leaves it, and on Enter, a figure outside the bound becomes the bound and
   * the form is told the bound. Here that was the tenant's rule saved at the bound by an owner who typed
   * 150 (then the bound, now 30 %), and at 0,01 % by one who typed 0 — the share every online order's
   * invoice is then split by.
   */
  describe('a share typed in the box itself', () => {
    /** The share's box as PrimeNG drew it, and the rule card's own "Kaydet". */
    const shareInput = (el: HTMLElement) =>
      el.querySelector<HTMLInputElement>('#laborSharePercent')!;
    const saveButton = (el: HTMLElement) =>
      el.querySelector<HTMLButtonElement>('form button[type="submit"]')!;

    /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
    const ENDINGS = [
      ['the tap on "Kaydet"', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    /** A figure the rule cannot be, as it stays in the box, and the bound the owner is told. */
    const REFUSED = [
      ['150', 150, '150 %', 'invoicing.rule.laborShare <= 30'],
      ['35', 35, '35 %', 'invoicing.rule.laborShare <= 30'],
      ['0', 0, '0 %', 'invoicing.rule.laborShare >= 0.01'],
    ] as const;

    describe.each(REFUSED)('%s', (keys, figure, shown, message) => {
      it.each(ENDINGS)('saves nothing and says which bound, on %s', async (_, ending) => {
        const { page, update, settle, el } = await render(['Core', 'Marketplace']);
        const typed = numberBox(shareInput(el));

        typed.type(keys);
        typed[ending]();
        saveButton(el).click();
        await settle();

        expect(update).not.toHaveBeenCalled();
        // Still what the owner typed: the box has not turned it into the bound.
        expect(page.ruleForm.laborSharePercent().value()).toBe(figure);
        expect(shareInput(el).value).toBe(shown);
        expect(el.textContent).toContain(message);
      });
    });

    it('saves the share typed', async () => {
      const { update, settle, el } = await render(['Core', 'Marketplace']);
      const typed = numberBox(shareInput(el));

      typed.type('25');
      typed.leave();
      saveButton(el).click();
      await settle();

      expect(update).toHaveBeenCalledOnce();
      expect(update.mock.calls[0][0].laborSharePercent).toBe(25);
    });

    it('saves a share at the ceiling itself', async () => {
      const { update, settle, el } = await render(['Core', 'Marketplace']);
      const typed = numberBox(shareInput(el));

      typed.type('30');
      typed.leave();
      saveButton(el).click();
      await settle();

      expect(update).toHaveBeenCalledOnce();
      expect(update.mock.calls[0][0].laborSharePercent).toBe(30);
    });

    describe('a share worth a second look', () => {
      const warning = (el: HTMLElement) => el.querySelector('[data-testid="labor-share-high"]');

      it.each(['25', '30'])(
        'asks the owner to check %s, and still lets it be saved',
        async (keys) => {
          const { update, settle, el } = await render(['Core', 'Marketplace']);
          const typed = numberBox(shareInput(el));

          typed.type(keys);
          await settle();
          expect(warning(el)).not.toBeNull();

          typed.leave();
          saveButton(el).click();
          await settle();

          expect(update).toHaveBeenCalledOnce();
          expect(update.mock.calls[0][0].laborSharePercent).toBe(Number(keys));
        },
      );

      it.each(['5', '20'])('says nothing about %s', async (keys) => {
        const { settle, el } = await render(['Core', 'Marketplace']);

        numberBox(shareInput(el)).type(keys);
        await settle();

        expect(warning(el)).toBeNull();
      });

      it('leaves a share over the ceiling to its error and does not warn as well', async () => {
        const { settle, el } = await render(['Core', 'Marketplace']);
        const typed = numberBox(shareInput(el));

        typed.type('35');
        typed.leave();
        await settle();

        expect(warning(el)).toBeNull();
        expect(el.textContent).toContain('invoicing.rule.laborShare <= 30');
      });
    });

    it('still keeps a minus sign out of the box', async () => {
      // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it.
      const { page, el } = await render(['Core', 'Marketplace']);

      numberBox(shareInput(el)).type('-5');

      expect(page.ruleForm.laborSharePercent().value()).toBe(5);
    });
  });

  /**
   * Where the invoices go and the PayFlex account behind them are the platform's, set per tenant. The owner is
   * told only what it can act on: that a fiş cannot be invoiced yet.
   */
  describe('what the owner no longer sets', () => {
    it('shows no mode to choose and no PayFlex account to change', async () => {
      const { el } = await render(['Core', 'Marketplace']);

      expect(el.querySelector('p-selectbutton')).toBeNull();
      expect(el.querySelector('app-payflex-account-dialog')).toBeNull();
      expect(el.querySelector('#invoicing-mode')).toBeNull();
      expect(el.querySelector('#invoicing-payflex')).toBeNull();
    });

    it('says a fiş cannot be invoiced yet while the server says so', async () => {
      const { el } = await render(['Core', 'Marketplace'], { ...SAVED, canIssueCounter: false });

      expect(el.querySelector('[data-testid="counter-not-ready"]')).not.toBeNull();
    });

    it('says nothing while a fiş can be invoiced', async () => {
      const { el } = await render(['Core', 'Marketplace']);

      expect(el.querySelector('[data-testid="counter-not-ready"]')).toBeNull();
    });

    it('asks nothing of the counter for a tenant that has none', async () => {
      // Online orders only: a fiş is no concern of this tenant's, so neither is whether it can be invoiced.
      const { el } = await render(['Marketplace'], { ...SAVED, canIssueCounter: false });

      expect(el.querySelector('[data-testid="counter-not-ready"]')).toBeNull();
    });
  });
});
