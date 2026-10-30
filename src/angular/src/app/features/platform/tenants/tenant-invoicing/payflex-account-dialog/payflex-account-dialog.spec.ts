import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import type { FieldTree } from '@angular/forms/signals';
import type { SaveTenantPayFlexAccountCommand, TenantInvoicingDto } from '@core/api/models';
import { TenantInvoicingService } from '@core/api/tenant-invoicing/tenant-invoicing.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { PayFlexAccountDialog } from './payflex-account-dialog';

/** A tenant on both plans, in the demo, with no account yet. */
const BOTH_WAYS: TenantInvoicingDto = {
  mode: 'Simulation',
  selectableModes: ['Simulation'],
  payFlexAccount: null,
  liveAllowed: false,
  sellsAtCounter: true,
  sellsOnline: true,
  canIssueCounter: true,
  canIssueOnline: false,
  autoIssueEnabled: false,
};

type AccountForm = FieldTree<{
  institutionId: number | null;
  username: string;
  password: string;
  counterEArchivePrefix: string;
  onlineEArchivePrefix: string;
  eInvoicePrefix: string;
  eInvoiceSenderAlias: string;
  eArchiveSenderAlias: string;
}>;

/** The server's 400 for a prefix it will not do without, keyed by the box it names. */
const refusal = (field: 'counterEArchivePrefix' | 'onlineEArchivePrefix', message: string) =>
  new HttpErrorResponse({ status: 400, error: { errors: { [field]: [message] } } });

async function render(invoicing: TenantInvoicingDto, refused: HttpErrorResponse) {
  // Typed by what it is called with, so a case can read the command that was sent.
  const save = vi.fn<
    (tenantId: number, command: SaveTenantPayFlexAccountCommand) => Observable<never>
  >(() => throwError(() => refused));

  await TestBed.configureTestingModule({
    imports: [PayFlexAccountDialog],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: TenantInvoicingService,
        useValue: { saveTenantPayFlexAccount: save } as unknown as TenantInvoicingService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(PayFlexAccountDialog);
  fixture.componentRef.setInput('visible', true);
  fixture.componentRef.setInput('tenantId', 7);
  fixture.componentRef.setInput('tenantName', 'Goldman');
  fixture.componentRef.setInput('invoicing', invoicing);

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  // The component's own form; reaching it is how a spec types without driving the inputs.
  const account = (fixture.componentInstance as unknown as { accountForm: AccountForm })
    .accountForm;
  account.institutionId().value.set(1000);
  account.username().value.set('DevTest');
  account.password().value.set('secret');
  account.eInvoicePrefix().value.set('KGF');
  account.eInvoiceSenderAlias().value.set('defaultgb');
  account.eArchiveSenderAlias().value.set('defaultea');

  // The dialog's panel is drawn by PrimeNG's overlay, not inside the host.
  const dialog = () => document.body.querySelector('[role="dialog"]')!;

  return {
    account,
    save,
    /** Settled twice: the action resolves after the submit's own pass, and its errors land on the next. */
    submit: async () => {
      await settle();
      dialog()
        .querySelector('form')!
        .dispatchEvent(new Event('submit', { cancelable: true }));
      await settle();
      await settle();
    },
    /** What is written under a box — the field error that follows its floating label. */
    under: (inputId: string) =>
      dialog()
        .querySelector(`#${inputId}`)
        ?.closest('p-floatlabel')
        ?.nextElementSibling?.textContent?.trim(),
    box: (inputId: string) => dialog().querySelector(`#${inputId}`),
  };
}

/**
 * The server decides which e-Arşiv prefix a tenant cannot do without, by its plan, and names the box
 * in its refusal. Each of those boxes is drawn for the tenant the refusal can be said to, so the
 * sentence lands under it and never at the foot of the form.
 */
describe('PayFlexAccountDialog — a prefix the server will not do without', () => {
  it('writes a counter-only tenant’s refusal under the counter’s box', async () => {
    const { account, save, submit, under, box } = await render(
      { ...BOTH_WAYS, sellsOnline: false },
      refusal('counterEArchivePrefix', 'Tezgâh e-Arşiv ön eki gerekli.'),
    );

    // Spaces pass the form's own "required" and are nothing once trimmed: the server is asked.
    account.counterEArchivePrefix().value.set('   ');
    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(save.mock.calls[0][1].counterEArchivePrefix).toBeNull();
    expect(under('payFlexCounterEArchivePrefix')).toBe('Tezgâh e-Arşiv ön eki gerekli.');
    // The way it does not sell by has no box, and so nothing to be refused under.
    expect(box('payFlexOnlineEArchivePrefix')).toBeNull();
  });

  it('writes an online-only tenant’s refusal under the internet-sale box', async () => {
    const { account, save, submit, under, box } = await render(
      { ...BOTH_WAYS, sellsAtCounter: false },
      refusal('onlineEArchivePrefix', 'İnternet satışı e-Arşiv ön eki gerekli.'),
    );

    account.onlineEArchivePrefix().value.set('   ');
    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(under('payFlexOnlineEArchivePrefix')).toBe('İnternet satışı e-Arşiv ön eki gerekli.');
    expect(box('payFlexCounterEArchivePrefix')).toBeNull();
  });

  it('writes "neither was given" under the counter’s box, for a tenant that sells both ways', async () => {
    const { save, submit, under } = await render(
      BOTH_WAYS,
      refusal('counterEArchivePrefix', 'En az bir e-Arşiv ön eki gerekli.'),
    );

    // Neither box is required of a tenant that may invoice one way only, so the form lets it through.
    await submit();

    expect(save).toHaveBeenCalledTimes(1);
    expect(under('payFlexCounterEArchivePrefix')).toBe('En az bir e-Arşiv ön eki gerekli.');
    expect(under('payFlexOnlineEArchivePrefix')).toBe('');
  });
});

describe('PayFlexAccountDialog — a sender unit for each kind of invoice', () => {
  it.each(['eInvoiceSenderAlias', 'eArchiveSenderAlias'] as const)(
    'is not saved with %s left blank',
    async (blank) => {
      const { account, save, submit } = await render(
        BOTH_WAYS,
        refusal('counterEArchivePrefix', ''),
      );

      account[blank]().value.set('');
      await submit();

      expect(save).not.toHaveBeenCalled();
    },
  );

  it('sends both, each as typed', async () => {
    const { save, submit } = await render(BOTH_WAYS, refusal('counterEArchivePrefix', ''));

    await submit();

    expect(save.mock.calls[0][1]).toMatchObject({
      eInvoiceSenderAlias: 'defaultgb',
      eArchiveSenderAlias: 'defaultea',
    });
  });
});
