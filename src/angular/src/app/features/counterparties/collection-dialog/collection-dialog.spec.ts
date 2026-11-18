import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  BankAccountDto,
  LinkedAnswer,
  PostCurrentAccountEntryCommand,
  SettlementUnit,
  VaultOptionDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import type { IdentificationDemand } from '@shared/compliance/identification';
import type { IdentificationFlow } from '@shared/compliance/identification-flow';
import { IdentificationPrompt } from '@shared/compliance/identification-prompt/identification-prompt';
import { numberBox } from '@shared/forms/number-box-testing';
import { isMetalUnit } from '@shared/money';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import type { CardKind } from '../card-kind';
import { CollectionDialog } from './collection-dialog';

@Component({
  imports: [CollectionDialog],
  template: `<app-collection-dialog [(visible)]="open" [kind]="kind()" [counterpartyId]="7" />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly kind = signal<CardKind>('customer');
}

const drawer = (id: number, name: string, over: Partial<VaultOptionDto> = {}): VaultOptionDto => ({
  id,
  name,
  code: null,
  kind: 'Drawer',
  storeId: 1,
  canWork: true,
  isStoreDefault: false,
  ...over,
});

/** A seller in Avcılar: their own drawer, the store's kasa, and a drawer in the store that is not theirs. */
const VAULTS: VaultOptionDto[] = [
  drawer(1, 'Vitrin'),
  drawer(2, 'Avcılar Kasası', { isStoreDefault: true }),
  drawer(3, 'Depo', { canWork: false }),
];

const ACCOUNTS: BankAccountDto[] = [
  { id: 9, name: 'Garanti TL', iban: null, currency: 'TRY', isActive: true },
  { id: 10, name: 'Garanti USD', iban: null, currency: 'USD', isActive: true },
  { id: 11, name: 'Eski Hesap', iban: null, currency: 'TRY', isActive: false },
];

const DEMAND: IdentificationDemand = {
  thresholdTry: 370_000,
  amountTry: 400_000,
  reason: 'Amount',
  linked: [],
};

/** A refusal the server gives with a code — and the identification the counter must answer, when it carries one. */
const refusedWith =
  (code: string, identification?: IdentificationDemand) => (): Observable<number> =>
    throwError(() => new HttpErrorResponse({ status: 409, error: { code, identification } }));

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  typeOptions(): { value: string; label: string }[];
  unitOptions(): { value: SettlementUnit; label: string }[];
  vaultGroups(): { label: string; items: { value: number; label: string }[] }[];
  entryForm: FieldTree<{
    entryType: string;
    unit: SettlementUnit;
    amount: number | null;
    vaultId: number | null;
    occurredAt: Date | null;
  }>;
  identification: IdentificationFlow;
  approvalHeld(): boolean;
}

/** The identification prompt the dialog draws, answered the way its two dialogs answer it. */
interface PromptSeams {
  onIdentified(verificationId: number): void;
  onLinkedAnswer(answer: LinkedAnswer): void;
}

async function render({
  canManageStore = false,
  kind = 'customer' as CardKind,
  /** What the server answers each post with, in turn; every post after them is accepted. */
  answers = [] as (() => Observable<number>)[],
} = {}) {
  const postEntry = vi.fn<
    (counterpartyId: number, command: PostCurrentAccountEntryCommand) => Observable<number>
  >(() => (answers.shift() ?? (() => of(1)))());

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      // The one sentence read back here: which bound a refused amount is told.
      provideTranslocoTesting({ 'validation.min': '{{field}} >= {{min}}' }),
      {
        provide: VaultsService,
        useValue: { getVaultOptions: () => of(VAULTS) } as unknown as VaultsService,
      },
      {
        provide: BankAccountsService,
        useValue: { getBankAccounts: () => of(ACCOUNTS) } as unknown as BankAccountsService,
      },
      {
        provide: CurrentAccountsService,
        useValue: { postEntry } as unknown as CurrentAccountsService,
      },
      { provide: SessionStore, useValue: { canManageStore: signal(canManageStore) } },
      // Nothing remembered: these cases are about the store's kasa, which the memory never overrides.
      { provide: RememberedDrawer, useValue: { id: signal(null) } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  fixture.componentInstance.kind.set(kind);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const dialog = fixture.debugElement.query(By.directive(CollectionDialog))
    .componentInstance as unknown as DialogSeams;
  const prompt = fixture.debugElement.query(By.directive(IdentificationPrompt))
    .componentInstance as unknown as PromptSeams;

  return { dialog, prompt, host: fixture.componentInstance, postEntry, settle };
}

describe('CollectionDialog', () => {
  it('opens a customer’s card on a collection: the tenant takes money from a customer', async () => {
    const { dialog } = await render({ kind: 'customer' });

    expect(dialog.entryForm.entryType().value()).toBe('Collection');
  });

  it('opens a supplier’s card on a payment, and posts it as one — the tenant pays a supplier', async () => {
    // Opened on "Tahsilat" it made the tenant's own payment a collection: the money went into the
    // drawer and the debt to the supplier grew by the amount instead of shrinking.
    const { dialog, postEntry } = await render({ kind: 'supplier' });

    expect(dialog.entryForm.entryType().value()).toBe('Payment');

    dialog.entryForm.amount().value.set(30_000);
    await submit(dialog.entryForm);

    expect(postEntry.mock.calls[0][1]).toMatchObject({
      entryType: 'Payment',
      unit: 'TRY',
      amount: 30_000,
      vaultId: 2,
    });
  });

  it('still offers the other movement on a supplier’s card: the default is a start, not a limit', async () => {
    const { dialog } = await render({ kind: 'supplier' });

    expect(dialog.typeOptions().map((o) => o.value)).toEqual(['Collection', 'Payment']);
  });

  it('starts every opening afresh on the card’s own movement, whatever was picked last time', async () => {
    const { dialog, host, settle } = await render({ kind: 'supplier' });

    dialog.entryForm.entryType().value.set('Collection');
    await settle();
    host.open.set(false);
    await settle();
    host.open.set(true);
    await settle();

    expect(dialog.entryForm.entryType().value()).toBe('Payment');
  });

  it('opens on the store’s kasa, so the seller sends it without choosing', async () => {
    const { dialog } = await render();

    expect(dialog.entryForm.vaultId().value()).toBe(2);
  });

  it('offers the drawers the seller works and the open accounts in the entry’s currency', async () => {
    const { dialog } = await render();

    const offered = dialog.vaultGroups().map((group) => group.items.map((item) => item.label));

    // Depo is in the store but not theirs; the dollar account cannot hold lira; the closed one
    // takes nothing.
    expect(offered).toEqual([['Vitrin', 'Avcılar Kasası'], ['Garanti TL']]);
  });

  it('follows the currency: a dollar entry offers the dollar account', async () => {
    const { dialog, settle } = await render();

    dialog.entryForm.unit().value.set('USD');
    await settle();

    expect(
      dialog
        .vaultGroups()
        .at(-1)
        ?.items.map((item) => item.label),
    ).toEqual(['Garanti USD']);
  });

  it('posts the money into the kasa it opened on', async () => {
    const { dialog, postEntry } = await render();

    dialog.entryForm.amount().value.set(100_000);
    await submit(dialog.entryForm);

    expect(postEntry).toHaveBeenCalledOnce();
    expect(postEntry.mock.calls[0][1]).toMatchObject({
      entryType: 'Collection',
      unit: 'TRY',
      amount: 100_000,
      vaultId: 2,
    });
  });

  it('refuses a cleared date under its box and posts nothing, rather than failing in silence', async () => {
    // The picker writes null when its text is emptied to be retyped. The submit used to run with it
    // and throw on `null.toISOString()`, a rejection nothing caught: no message, no post.
    const { dialog, postEntry } = await render();

    dialog.entryForm.amount().value.set(100_000);
    dialog.entryForm.occurredAt().value.set(null);
    await submit(dialog.entryForm);

    expect(postEntry).not.toHaveBeenCalled();
    expect(
      dialog.entryForm
        .occurredAt()
        .errors()
        .map((error) => error.kind),
    ).toEqual(['required']);
  });

  it('sends no account the entry’s currency can no longer reach', async () => {
    // Garanti TL picked, then the entry switched to dollars: that account is off the list, so the
    // post names nothing and the server asks for a vault against the box that now reads empty.
    const { dialog, postEntry, settle } = await render();

    dialog.entryForm.vaultId().value.set(9);
    dialog.entryForm.unit().value.set('USD');
    dialog.entryForm.amount().value.set(500);
    await settle();
    await submit(dialog.entryForm);

    expect(postEntry.mock.calls[0][1].vaultId).toBeNull();
  });

  it('offers the counter money taken and paid, and leaves corrections to a manager', async () => {
    const seller = await render();
    expect(seller.dialog.typeOptions().map((o) => o.value)).toEqual(['Collection', 'Payment']);

    TestBed.resetTestingModule();

    const manager = await render({ canManageStore: true });
    expect(manager.dialog.typeOptions().map((o) => o.value)).toEqual([
      'Collection',
      'Payment',
      'Adjustment',
      'OpeningBalance',
    ]);
  });

  it('offers the counter money only, and leaves has grams to a manager', async () => {
    // A gram debt typed by hand names no drawer, so it moves a balance and nothing else — the server
    // refuses it to the counter the way it refuses a correction.
    const metal = (units: SettlementUnit[]) => units.filter(isMetalUnit);

    const seller = await render();
    expect(metal(seller.dialog.unitOptions().map((o) => o.value))).toEqual([]);

    TestBed.resetTestingModule();

    const manager = await render({ canManageStore: true });
    expect(metal(manager.dialog.unitOptions().map((o) => o.value))).toEqual([
      'PureGoldGram',
      'PureSilverGram',
    ]);
  });

  /**
   * The amount typed through the box PrimeNG draws, not written to the field. A bound handed to that
   * box is a clamp: as focus leaves it, and on Enter, a figure under the bound becomes the bound and
   * the form is told the bound. Here that was ₺0,01 collected on a customer's account by a seller
   * who typed 0 — a line on every statement from then on.
   */
  describe('a collection that reaches the identification threshold', () => {
    /** Types a large amount on the kasa the dialog opened on and presses "Kaydet". */
    async function postLarge(dialog: DialogSeams, settle: () => Promise<void>) {
      dialog.entryForm.amount().value.set(400_000);
      await submit(dialog.entryForm);
      await settle();
    }

    it('asks for the customer’s identity, and posts again with the verification', async () => {
      const { dialog, prompt, host, postEntry, settle } = await render({
        answers: [refusedWith('Identification.Required', DEMAND)],
      });

      await postLarge(dialog, settle);

      expect(dialog.identification.ask()?.kind).toBe('identify');
      expect(postEntry).toHaveBeenCalledOnce();
      expect(postEntry.mock.calls[0][1].identityVerificationId).toBeNull();
      // The dialog stays: nothing was posted.
      expect(host.open()).toBe(true);

      prompt.onIdentified(77);
      await settle();

      expect(postEntry).toHaveBeenCalledTimes(2);
      expect(postEntry.mock.calls[1][1]).toMatchObject({
        amount: 400_000,
        identityVerificationId: 77,
        linkedAnswer: null,
      });
      expect(dialog.identification.ask()).toBeNull();
      expect(host.open()).toBe(false);
    });

    it('posts again with “not linked” and no verification when the seller says so', async () => {
      const { dialog, prompt, postEntry, settle } = await render({
        answers: [refusedWith('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' })],
      });

      await postLarge(dialog, settle);
      expect(dialog.identification.ask()?.kind).toBe('linked');

      prompt.onLinkedAnswer('NotLinked');
      await settle();

      expect(postEntry.mock.calls[1][1]).toMatchObject({
        identityVerificationId: null,
        linkedAnswer: 'NotLinked',
      });
    });

    it('forgets "not linked" when the amount changes — it answered a question about another sum', async () => {
      const { dialog, prompt, postEntry, settle } = await render({
        answers: [
          refusedWith('Identification.LinkedQuestion', { ...DEMAND, reason: 'Linked' }),
          refusedWith('Approval.Required'),
        ],
      });
      await postLarge(dialog, settle);

      prompt.onLinkedAnswer('NotLinked');
      await settle();
      expect(postEntry.mock.calls[1][1].linkedAnswer).toBe('NotLinked');

      dialog.entryForm.amount().value.set(410_000);
      await settle();
      await submit(dialog.entryForm);
      await settle();

      expect(postEntry.mock.calls[2][1].linkedAnswer).toBeNull();
    });

    it('says the owner must approve the customer first, and asks nothing', async () => {
      const { dialog, postEntry, settle } = await render({
        answers: [refusedWith('Approval.Required')],
      });

      await postLarge(dialog, settle);

      expect(dialog.approvalHeld()).toBe(true);
      expect(dialog.identification.ask()).toBeNull();
      expect(postEntry).toHaveBeenCalledOnce();
    });

    it('forgets the question and what was taken when the dialog is closed', async () => {
      const { dialog, host, settle } = await render({
        answers: [refusedWith('Identification.Required', DEMAND)],
      });
      await postLarge(dialog, settle);
      dialog.identification.identified(77, 7);
      dialog.identification.take(
        new HttpErrorResponse({
          status: 409,
          error: { code: 'Identification.Required', identification: DEMAND },
        }),
      );

      host.open.set(false);
      await settle();

      expect(dialog.identification.ask()).toBeNull();
      expect(dialog.identification.extrasFor(7).identityVerificationId).toBeNull();
    });
  });

  describe('an amount typed in the box itself', () => {
    /** The amount box as PrimeNG drew it. */
    const amountInput = () => document.querySelector<HTMLInputElement>('#entryAmount')!;

    /** "Kaydet", as the dialog's footer drew it — outside the form, tied to it by `form=`. */
    const postButton = () => document.querySelector<HTMLButtonElement>('button[form="entryForm"]')!;

    const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

    /** The two ways an entry ends: the tap on the button takes the focus from the box, or Enter. */
    const ENDINGS = [
      ['the tap on "Kaydet"', 'leave'],
      ['Enter in the box', 'enter'],
    ] as const;

    it.each(ENDINGS)('posts nothing for an amount of nothing, on %s', async (_, ending) => {
      const { dialog, postEntry, settle } = await render();
      const typed = numberBox(amountInput());

      typed.type('0');
      typed[ending]();
      postButton().click();
      await settle();

      expect(postEntry).not.toHaveBeenCalled();
      // Still what the seller typed: the box has not turned it into the least it would take.
      expect(dialog.entryForm.amount().value()).toBe(0);
      expect(amountInput().value).toBe('0.00');
      expect(dialogText()).toContain('currentAccount.amount >= 0.01');
    });

    it('posts the figure typed', async () => {
      const { postEntry, settle } = await render();
      const typed = numberBox(amountInput());

      typed.type('1250');
      typed.leave();
      postButton().click();
      await settle();

      expect(postEntry).toHaveBeenCalledOnce();
      expect(postEntry.mock.calls[0][1].amount).toBe(1_250);
    });

    it('still keeps a minus sign out of the box', async () => {
      // The box's own `[min]="0"`: it refuses the key, and has no typed figure to move — none can
      // be typed under it. Direction is the entry's type, never a sign.
      const { dialog } = await render();

      numberBox(amountInput()).type('-5');

      expect(dialog.entryForm.amount().value()).toBe(5);
    });
  });
});
