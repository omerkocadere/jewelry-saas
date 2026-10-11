import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal, type Signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CounterpartyOptionDto,
  RecordStockPurchaseCommand,
  VaultSummaryDto,
} from '@core/api/models';
import { StockPurchasesService } from '@core/api/stock-purchases/stock-purchases.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { DEFAULT_LANG } from '@core/i18n/language-manager';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { TranslocoService } from '@jsverse/transloco';
import { numberBox } from '@shared/forms/number-box-testing';
import { providePrimeNG } from 'primeng/config';
import { firstValueFrom, of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import type { PurchaseDraft } from './purchase-draft';
import type { PurchasePreview } from './purchase-preview';
import { StockPurchaseDialog } from './stock-purchase-dialog';

@Component({
  imports: [StockPurchaseDialog],
  template: `<app-stock-purchase-dialog [(visible)]="open" (recorded)="recorded.set($event)" />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly recorded = signal<number | null>(null);
}

const vault = (id: number, name: string, over: Partial<VaultSummaryDto> = {}): VaultSummaryDto =>
  ({
    id,
    name,
    code: null,
    kind: 'Drawer',
    storeId: 1,
    storeName: 'Avcılar',
    ...over,
  }) as VaultSummaryDto;

const WORKSHOP: CounterpartyOptionDto = {
  id: 42,
  fullName: 'Usta Atölye',
  role: 'Workshop',
  phoneNumber: null,
  balances: [],
};

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  purchaseForm: FieldTree<PurchaseDraft>;
  supplier: Signal<CounterpartyOptionDto | null>;
  drawerOptions(): { value: number; label: string }[];
  preview(): PurchasePreview;
  pickSupplier(customer: CounterpartyOptionDto | null): void;
  addLine(): void;
  removeLine(index: number): void;
}

type RecordCall = (command: RecordStockPurchaseCommand) => Observable<number>;

async function render({
  vaults = [vault(7, 'Mal Kasası')],
  record = (() => of(418)) as RecordCall,
}: { vaults?: VaultSummaryDto[]; record?: RecordCall } = {}) {
  const recordStockPurchase = vi.fn<RecordCall>(record);

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      // The sentences read back here: which box is missing, and which bound a refused figure is told.
      provideTranslocoTesting({
        'validation.required': '{{field}} required',
        'validation.min': '{{field}} >= {{min}}',
        'validation.max': '{{field}} <= {{max}}',
      }),
      {
        provide: VaultsService,
        useValue: { getMyVaults: () => of(vaults) } as unknown as VaultsService,
      },
      {
        provide: StockPurchasesService,
        useValue: { recordStockPurchase } as unknown as StockPurchasesService,
      },
      // The picker's search; nothing here types into it.
      {
        provide: CounterpartiesService,
        useValue: { searchCounterparties: () => of([]) } as unknown as CounterpartiesService,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  // A message is translated as it is drawn, so its sentence has to be loaded before the dialog is.
  await firstValueFrom(TestBed.inject(TranslocoService).load(DEFAULT_LANG));

  const fixture = TestBed.createComponent(HostComponent);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const dialog = fixture.debugElement.query(By.directive(StockPurchaseDialog))
    .componentInstance as unknown as DialogSeams;

  /** One whole line typed, the way the worked example reads: 1.200 g of 14 ayar. */
  const typeLine = (
    index: number,
    labour: number,
    unit: 'PureGoldGram' | 'USD' = 'PureGoldGram',
  ) => {
    const line = dialog.purchaseForm.lines[index];

    line.purity().value.set('14K');
    line.grams().value.set(1200);
    line.labourUnit().value.set(unit);
    line.labourRate().value.set(labour);
  };

  return { dialog, host: fixture.componentInstance, recordStockPurchase, settle, typeLine };
}

const dialogText = () => document.querySelector('[role="dialog"]')?.textContent ?? '';

describe('StockPurchaseDialog', () => {
  it('opens on one empty line, quoted in milyem, with no hallmark picked for it', async () => {
    const { dialog } = await render();

    expect(dialog.purchaseForm.lines.length).toBe(1);
    expect(dialog.purchaseForm.lines[0].purity().value()).toBeNull();
    expect(dialog.purchaseForm.lines[0].labourUnit().value()).toBe('PureGoldGram');
  });

  it('starts on the only drawer there is, and never on a bank account', async () => {
    const { dialog } = await render({
      vaults: [vault(7, 'Mal Kasası'), vault(9, 'Garanti TL', { kind: 'Bank', storeId: null })],
    });

    expect(dialog.drawerOptions()).toEqual([{ value: 7, label: 'Mal Kasası' }]);
    expect(dialog.purchaseForm.vaultId().value()).toBe(7);
  });

  it('leaves the drawer to be picked when there are several, naming the store once they span two', async () => {
    const { dialog } = await render({
      vaults: [vault(7, 'Kasa'), vault(8, 'Kasa', { storeId: 2, storeName: 'Beylikdüzü' })],
    });

    expect(dialog.purchaseForm.vaultId().value()).toBeNull();
    expect(dialog.drawerOptions().map((o) => o.label)).toEqual([
      'Kasa · Avcılar',
      'Kasa · Beylikdüzü',
    ]);
  });

  it('starts a new line on the hallmark and the unit of the one before it', async () => {
    const { dialog, settle, typeLine } = await render();

    typeLine(0, 3, 'USD');
    dialog.addLine();
    await settle();

    const added = dialog.purchaseForm.lines[1];
    expect(added.purity().value()).toBe('14K');
    expect(added.labourUnit().value()).toBe('USD');
    expect(added.grams().value()).toBeNull();
    expect(added.labourRate().value()).toBeNull();
  });

  it('takes a middle line away and leaves the others what they were, touched or not', async () => {
    const { dialog, settle } = await render();

    dialog.addLine();
    dialog.addLine();
    await settle();

    dialog.purchaseForm.lines[0].grams().value.set(10);
    dialog.purchaseForm.lines[1].grams().value.set(20);
    dialog.purchaseForm.lines[2].grams().value.set(30);
    dialog.purchaseForm.lines[2].grams().markAsTouched();

    dialog.removeLine(1);
    await settle();

    expect(dialog.purchaseForm.lines.length).toBe(2);
    expect(dialog.purchaseForm.lines[0].grams().value()).toBe(10);
    expect(dialog.purchaseForm.lines[0].grams().touched()).toBe(false);
    expect(dialog.purchaseForm.lines[1].grams().value()).toBe(30);
    expect(dialog.purchaseForm.lines[1].grams().touched()).toBe(true);
  });

  it('never takes the last line away: a purchase is at least one', async () => {
    const { dialog, settle } = await render();

    dialog.removeLine(0);
    await settle();

    expect(dialog.purchaseForm.lines.length).toBe(1);
  });

  it('shows what the purchase will owe as the lines are typed', async () => {
    const { dialog, settle, typeLine } = await render();

    typeLine(0, 40);
    await settle();

    expect(dialog.preview()).toEqual({
      grams: 1200,
      fineGrams: 702,
      debts: [{ unit: 'PureGoldGram', amount: 750 }],
    });

    dialog.addLine();
    typeLine(1, 3, 'USD');
    await settle();

    expect(dialog.preview().debts).toEqual([
      { unit: 'PureGoldGram', amount: 1452 },
      { unit: 'USD', amount: 3600 },
    ]);
  });

  it('records what was typed — milyem as a fraction — and hands back the new purchase', async () => {
    const { dialog, host, recordStockPurchase, settle, typeLine } = await render();

    dialog.pickSupplier(WORKSHOP);
    typeLine(0, 40);
    await submit(dialog.purchaseForm);
    await settle();

    expect(recordStockPurchase).toHaveBeenCalledOnce();
    expect(recordStockPurchase.mock.calls[0][0]).toEqual({
      counterpartyId: 42,
      vaultId: 7,
      occurredAt: null,
      notes: null,
      lines: [
        {
          purity: '14K',
          grams: 1200,
          labourRate: 0.04,
          labourUnit: 'PureGoldGram',
          pieceCount: null,
          description: null,
        },
      ],
    });
    expect(host.recorded()).toBe(418);
    expect(host.open()).toBe(false);
  });

  it('records nothing while a supplier, a hallmark, a weight or a labour is missing', async () => {
    const { dialog, recordStockPurchase } = await render();

    await submit(dialog.purchaseForm);

    expect(recordStockPurchase).not.toHaveBeenCalled();
    expect(dialog.purchaseForm.counterpartyId().invalid()).toBe(true);
    expect(dialog.purchaseForm.lines[0].purity().invalid()).toBe(true);
    expect(dialog.purchaseForm.lines[0].grams().invalid()).toBe(true);
    expect(dialog.purchaseForm.lines[0].labourRate().invalid()).toBe(true);
    // Counted or not is the jeweler's choice, and so is the note.
    expect(dialog.purchaseForm.lines[0].pieceCount().invalid()).toBe(false);
  });

  it('takes zero labour as an answer, and refuses a milyem that is not one', async () => {
    const { dialog, settle, typeLine } = await render();
    const labour = dialog.purchaseForm.lines[0].labourRate;

    typeLine(0, 0);
    await settle();
    expect(labour().invalid()).toBe(false);

    // A thousand milyem is a whole gram of has for every gram bought.
    labour().value.set(1000);
    await settle();
    expect(labour().invalid()).toBe(true);

    // A rate left over from a money unit: 3,75 is not a milyem.
    labour().value.set(3.75);
    await settle();
    expect(labour().invalid()).toBe(true);

    // The same figure is a fine rate in dollars.
    dialog.purchaseForm.lines[0].labourUnit().value.set('USD');
    await settle();
    expect(labour().invalid()).toBe(false);
  });

  it('puts the server’s word on the line it is about', async () => {
    // The paths as the server spells them: every box has to answer to the command's own name.
    const refusal = new HttpErrorResponse({
      status: 400,
      error: {
        errors: {
          'lines[1].grams': ['Too heavy for this scale'],
          'lines[0].labourRate': ['No such rate'],
          counterpartyId: ['Not a supplier’s card'],
        },
      },
    });
    const { dialog, host, settle, typeLine } = await render({
      record: () => throwError(() => refusal),
    });

    dialog.pickSupplier(WORKSHOP);
    typeLine(0, 40);
    dialog.addLine();
    typeLine(1, 40);
    await submit(dialog.purchaseForm);
    await settle();

    expect(
      dialog.purchaseForm.lines[1]
        .grams()
        .errors()
        .map((e) => e.message),
    ).toEqual(['Too heavy for this scale']);
    expect(dialog.purchaseForm.lines[0].grams().errors()).toEqual([]);
    expect(
      dialog.purchaseForm.lines[0]
        .labourRate()
        .errors()
        .map((e) => e.message),
    ).toEqual(['No such rate']);
    expect(
      dialog.purchaseForm
        .counterpartyId()
        .errors()
        .map((e) => e.message),
    ).toEqual(['Not a supplier’s card']);
    // None of them fell to the foot of the form for want of a box to land on.
    expect(dialog.purchaseForm().errors()).toEqual([]);
    expect(dialogText()).toContain('Too heavy for this scale');
    // Still open, with everything typed, and nothing handed back.
    expect(host.open()).toBe(true);
    expect(host.recorded()).toBeNull();
  });

  it('keeps the picked card and the form’s id in step, and marks the field once it is cleared', async () => {
    const { dialog, settle } = await render();

    dialog.pickSupplier(WORKSHOP);
    await settle();
    expect(dialog.purchaseForm.counterpartyId().value()).toBe(42);
    expect(dialog.supplier()).toEqual(WORKSHOP);

    dialog.pickSupplier(null);
    await settle();
    expect(dialog.purchaseForm.counterpartyId().value()).toBeNull();
    expect(dialog.supplier()).toBeNull();
    expect(dialogText()).toContain('stockPurchase.supplier required');
  });

  it('opens empty again after a purchase was typed and the dialog closed', async () => {
    const { dialog, host, settle, typeLine } = await render();

    dialog.pickSupplier(WORKSHOP);
    typeLine(0, 40);
    dialog.addLine();
    await settle();

    host.open.set(false);
    await settle();
    host.open.set(true);
    await settle();

    expect(dialog.purchaseForm.lines.length).toBe(1);
    expect(dialog.purchaseForm.lines[0].grams().value()).toBeNull();
    expect(dialog.purchaseForm.counterpartyId().value()).toBeNull();
    expect(dialog.supplier()).toBeNull();
    // The lone drawer is chosen again.
    expect(dialog.purchaseForm.vaultId().value()).toBe(7);
  });

  /**
   * The weight typed through the box PrimeNG draws, not written to the field: a bound handed to that
   * box is a clamp, and a clamped weight is one the scale never read.
   */
  describe('a weight typed in the box itself', () => {
    const gramsInput = () => document.querySelector<HTMLInputElement>('#stockPurchaseGrams0')!;
    const saveButton = () =>
      document.querySelector<HTMLButtonElement>('button[form="stockPurchaseForm"]')!;

    it('refuses a weight of nothing rather than turning it into the least it would take', async () => {
      const { dialog, recordStockPurchase, settle } = await render();
      const typed = numberBox(gramsInput());

      typed.type('0');
      typed.leave();
      saveButton().click();
      await settle();

      expect(recordStockPurchase).not.toHaveBeenCalled();
      expect(dialog.purchaseForm.lines[0].grams().value()).toBe(0);
      expect(dialogText()).toContain('stockPurchase.grams >= 0.01');
    });

    it('keeps the figure typed', async () => {
      const { dialog, settle } = await render();
      const typed = numberBox(gramsInput());

      typed.type('1200');
      typed.leave();
      await settle();

      expect(dialog.purchaseForm.lines[0].grams().value()).toBe(1200);
    });
  });
});
