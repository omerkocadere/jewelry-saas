import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type { VaultCountDto, VaultCountLineDto } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { VaultsService } from '@core/api/vaults/vaults.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, type Observable } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { CountScreen } from './count-screen';

const LINE: VaultCountLineDto = {
  id: 3,
  asset: {
    kind: 'Gold',
    currency: null,
    purity: '22K',
    goldCoinId: null,
    assetKey: 'GOLD:22',
  },
  expectedQuantity: 20,
  countedQuantity: null,
  difference: null,
  heldAtClose: null,
};

const SHEET: VaultCountDto = {
  id: 7,
  vaultId: 1,
  vaultName: 'Tezgah',
  status: 'Open',
  notes: null,
  startedAt: '2026-09-17T08:00:00Z',
  closedAt: null,
  startedByUserId: 1,
  startedBy: { displayName: 'Ayşe', isDeleted: false },
  closedByUserId: null,
  closedBy: null,
  lines: [LINE],
};

/** The sheet as the server holds it at each read — a test moves it on as the server would. */
let served: VaultCountDto;

beforeEach(() => {
  served = SHEET;
});

/** What the confirmation helper was handed — the write it will run, and what it says first. */
type ConfirmCall = [
  () => Observable<unknown>,
  { header: string; message: string; successMessage: string; onSuccess?: () => void },
];

/** The screen's own seams, reached the way a template would reach them. */
interface CountScreenSeams {
  setCounted(line: VaultCountLineDto, value: number | null): void;
  typed(): Record<number, number | null>;
  save(): Promise<void>;
  onLineAdded(): void;
  resultVisible(): boolean;
  resultCountId(): number | null;
}

async function render() {
  const api = {
    getCounts: () =>
      of({
        pageNumber: 1,
        pageSize: 10,
        totalPages: 1,
        totalCount: 1,
        hasPreviousPage: false,
        hasNextPage: false,
        items: [
          {
            ...SHEET,
            lineCount: 1,
            countedLineCount: 0,
            differenceLineCount: 0,
          },
        ],
      }),
    getCount: () => of(served),
    recordLines: vi.fn<(countId: number) => Observable<void>>(() => of(undefined)),
    closeCount: vi.fn<(countId: number) => Observable<void>>(() => of(undefined)),
  };
  const confirmAction = vi.fn<(...args: ConfirmCall) => void>();

  await TestBed.configureTestingModule({
    imports: [CountScreen],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      { provide: VaultCountsService, useValue: api as unknown as VaultCountsService },
      {
        provide: VaultsService,
        useValue: {
          getVaultOptions: () =>
            of([
              {
                id: 1,
                name: 'Tezgah',
                code: null,
                kind: 'Drawer',
                storeId: 1,
                canWork: true,
                isStoreDefault: true,
              },
            ]),
        } as unknown as VaultsService,
      },
      {
        provide: GoldCoinsService,
        useValue: { getGoldCoins: () => of([]) } as unknown as GoldCoinsService,
      },
      { provide: SessionStore, useValue: { isTenantAdmin: signal(true) } },
      { provide: ConfirmDialogHelper, useValue: { confirmAction } },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(CountScreen);
  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };
  await settle();

  const host = fixture.nativeElement as HTMLElement;
  const screen = fixture.componentInstance as unknown as CountScreenSeams;

  /**
   * Counts the one line and presses "Sayımı kapat". The button saves first and asks after, and
   * that save is a plain promise `whenStable` does not wait for — so this waits for the question.
   */
  const countAndClose = async (): Promise<void> => {
    screen.setCounted(LINE, 18);
    await settle();
    [...host.querySelectorAll<HTMLButtonElement>('button')]
      .find((b) => b.textContent?.includes('vaultCount.close'))!
      .click();
    await vi.waitFor(() => expect(confirmAction).toHaveBeenCalled());
    await settle();
  };

  return { api, confirmAction, screen, settle, countAndClose };
}

describe('CountScreen closing a sheet', () => {
  // A closed sheet cannot be reopened, so a stray tap would mean counting the drawer again. The
  // question comes after the typed figures are saved and before anything is closed.
  it('saves the figures, then asks before closing — and closes nothing until the answer', async () => {
    const { api, confirmAction, countAndClose } = await render();

    await countAndClose();

    expect(api.recordLines).toHaveBeenCalledTimes(1);
    expect(confirmAction).toHaveBeenCalledTimes(1);
    expect(api.closeCount).not.toHaveBeenCalled();

    const [, options] = confirmAction.mock.calls[0];
    expect(options.header).toBe('vaultCount.close');
    expect(options.message).toBe('vaultCount.confirmClose');
    expect(options.successMessage).toBe('vaultCount.closed');
  });

  it('closes the sheet it was asked about and opens its result once the answer is yes', async () => {
    const { api, confirmAction, screen, countAndClose } = await render();

    await countAndClose();

    const [operation, options] = confirmAction.mock.calls[0];
    operation().subscribe();
    options.onSuccess?.();

    expect(api.closeCount).toHaveBeenCalledWith(7);
    expect(screen.resultCountId()).toBe(7);
    expect(screen.resultVisible()).toBe(true);
  });
});

describe('CountScreen keeping what was typed', () => {
  const ADDED: VaultCountLineDto = { ...LINE, id: 4, expectedQuantity: 0 };

  // Ten figures typed, then "satır ekle" for two çeyrek the book had no row for: the sheet is read
  // again with the new row, and the figures not yet saved must still be in their boxes.
  it('keeps the figures not yet saved when a line is added', async () => {
    const { screen, settle } = await render();
    screen.setCounted(LINE, 18);

    served = { ...SHEET, lines: [LINE, ADDED] };
    screen.onLineAdded();
    await settle();

    expect(screen.typed()).toEqual({ [LINE.id]: 18 });
  });

  it('lets a saved figure go, to be read back from the server', async () => {
    const { api, screen, settle } = await render();
    screen.setCounted(LINE, 18);

    served = { ...SHEET, lines: [{ ...LINE, countedQuantity: 18 }] };
    await screen.save();
    await settle();

    expect(api.recordLines).toHaveBeenCalledTimes(1);
    expect(screen.typed()).toEqual({});
  });
});
