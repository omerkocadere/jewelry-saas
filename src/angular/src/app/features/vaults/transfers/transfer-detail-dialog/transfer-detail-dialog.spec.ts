import { TestBed } from '@angular/core/testing';
import type { VaultTransferDto } from '@core/api/models';
import { VaultTransfersService } from '@core/api/vault-transfers/vault-transfers.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { TransferAlertsStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { ValuableNamer } from '@shared/valuables/valuable';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { VaultTransferDetailDialog } from './transfer-detail-dialog';

/** Twelve grams of has on their way from the counter's drawer to the safe, nobody's decision yet. */
const PENDING: VaultTransferDto = {
  id: 31,
  status: 'Pending',
  sourceVaultId: 1,
  sourceVaultName: 'Tezgâh',
  targetVaultId: 2,
  targetVaultName: 'Kasa',
  description: null,
  occurredAt: '2026-10-11T09:30:00Z',
  created: '2026-10-11T09:30:00Z',
  initiatedByUserId: 7,
  initiatedBy: { displayName: 'Ayşe Kaya', isDeleted: false },
  reviewedByUserId: null,
  reviewedBy: null,
  reviewedAt: null,
  reviewNote: null,
  canReview: false,
  canCancel: false,
  itemCount: 1,
  totalPureGold: 12,
  items: [
    {
      asset: {
        kind: 'Gold',
        purity: '24K',
        currency: null,
        goldCoinId: null,
        assetKey: 'Gold:24K',
      },
      quantity: 12,
    },
  ],
};

async function render(transfer: VaultTransferDto) {
  await TestBed.configureTestingModule({
    imports: [VaultTransferDetailDialog],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: VaultTransfersService,
        useValue: { getTransfer: vi.fn(() => of({ ...transfer })) },
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      {
        provide: ConfirmDialogHelper,
        useValue: { confirmAction: vi.fn(), confirmCancel: vi.fn() },
      },
      { provide: TransferAlertsStore, useValue: { refreshVaults: vi.fn() } },
      // The namer reads the coin catalog off the server; a row here only needs a name and a figure.
      {
        provide: ValuableNamer,
        useValue: { label: () => 'Gram Altın', quantity: () => '12,00 gr' },
      },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(VaultTransferDetailDialog);
  fixture.componentRef.setInput('visible', true);
  fixture.componentRef.setInput('transferId', transfer.id);

  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  // The dialog's panel is drawn by PrimeNG's overlay, not inside the host.
  const dialog = () => document.body.querySelector('[role="dialog"]')!;

  return {
    /** The words on the footer's buttons, in the order they stand. */
    actions: () =>
      [...dialog().querySelectorAll('.p-dialog-footer button')].map((button) =>
        button.textContent?.trim(),
      ),
    note: () => dialog().querySelector('#vault-transfer-review-note'),
  };
}

/**
 * The buttons are the server's two answers and nothing the dialog works out: who may review and who
 * may cancel is decided where the commands enforce it, and arrives on the transfer.
 */
describe('VaultTransferDetailDialog', () => {
  it('offers refuse and approve, with a note to go with them, to a reader who may review', async () => {
    const { actions, note } = await render({ ...PENDING, canReview: true });

    expect(actions()).toEqual(['vaultTransfer.reject', 'vaultTransfer.approve']);
    expect(note()).not.toBeNull();
  });

  it('offers only the way back to the reader who may cancel — whoever started it', async () => {
    const { actions, note } = await render({ ...PENDING, canCancel: true });

    expect(actions()).toEqual(['vaultTransfer.cancel']);
    expect(note()).toBeNull();
  });

  it('offers all three to a reader who may do either — an admin, on a request of their own', async () => {
    const { actions } = await render({ ...PENDING, canReview: true, canCancel: true });

    expect(actions()).toEqual([
      'vaultTransfer.cancel',
      'vaultTransfer.reject',
      'vaultTransfer.approve',
    ]);
  });

  it('offers nothing where the server allows nothing, whatever the status reads', async () => {
    // Still pending, and this reader neither started it nor works the receiving drawer: the dialog
    // used to work that out from the session and a list of drawers; now it is simply told.
    const { actions, note } = await render(PENDING);

    expect(actions()).toEqual([]);
    expect(note()).toBeNull();
  });
});
