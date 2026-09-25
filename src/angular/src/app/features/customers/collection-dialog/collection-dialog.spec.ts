import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { BankAccountsService } from '@core/api/bank-accounts/bank-accounts.service';
import { CurrentAccountsService } from '@core/api/current-accounts/current-accounts.service';
import type {
  BankAccountDto,
  PostCurrentAccountEntryCommand,
  SettlementUnit,
  VaultOptionDto,
} from '@core/api/models';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ToastHelper } from '@core/ui';
import { isMetalUnit } from '@shared/money';
import { RememberedDrawer } from '@shared/valuables/remembered-drawer';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CollectionDialog } from './collection-dialog';

@Component({
  imports: [CollectionDialog],
  template: `<app-collection-dialog [(visible)]="open" [customerId]="7" />`,
})
class HostComponent {
  readonly open = signal(true);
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

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  typeOptions(): { value: string; label: string }[];
  unitOptions(): { value: SettlementUnit; label: string }[];
  vaultGroups(): { label: string; items: { value: number; label: string }[] }[];
  entryForm: FieldTree<{
    unit: SettlementUnit;
    amount: number | null;
    vaultId: number | null;
  }>;
}

async function render({ canManageStore = false } = {}) {
  const postEntry = vi.fn<
    (customerId: number, command: PostCurrentAccountEntryCommand) => Observable<number>
  >(() => of(1));

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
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

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const dialog = fixture.debugElement.query(By.directive(CollectionDialog))
    .componentInstance as unknown as DialogSeams;

  return { dialog, postEntry, settle };
}

describe('CollectionDialog', () => {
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

    expect(dialog.vaultGroups().at(-1)?.items.map((item) => item.label)).toEqual(['Garanti USD']);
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
});
