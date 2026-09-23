import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { GoldCoinsService } from '@core/api/gold-coins/gold-coins.service';
import type { VaultCountDto, VaultCountLineDto } from '@core/api/models';
import { VaultCountsService } from '@core/api/vault-counts/vault-counts.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { CountResultDialog } from './count-result-dialog';

@Component({
  imports: [CountResultDialog],
  template: `<app-count-result-dialog [(visible)]="open" [countId]="countId()" />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly countId = signal<number | null>(7);
}

function line(
  id: number,
  purity: '22K' | '24K',
  expected: number,
  counted: number | null,
  difference: number | null,
): VaultCountLineDto {
  return {
    id,
    asset: {
      kind: 'ScrapGold',
      currency: null,
      purity,
      goldCoinId: null,
      assetKey: `SCRAP:${purity}`,
    },
    expectedQuantity: expected,
    countedQuantity: counted,
    difference,
    // The server's own figure: counted less the difference — see `VaultCountLine.HeldAtClose`.
    heldAtClose: counted !== null && difference !== null ? counted - difference : null,
  };
}

function sheet(lines: VaultCountLineDto[]): VaultCountDto {
  return {
    id: 7,
    vaultId: 1,
    vaultName: 'Tezgah',
    status: 'Closed',
    notes: null,
    startedAt: '2026-09-17T08:00:00Z',
    closedAt: '2026-09-17T09:00:00Z',
    startedByUserId: 1,
    startedBy: { displayName: 'Ayşe', isDeleted: false },
    closedByUserId: 1,
    closedBy: { displayName: 'Ayşe', isDeleted: false },
    lines,
  };
}

/** Renders the dialog open on `count` and returns the text of every result row. */
async function render(count: VaultCountDto): Promise<{ rows: string[]; body: string }> {
  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: VaultCountsService,
        useValue: { getCount: () => of(count) } as unknown as VaultCountsService,
      },
      // The namer asks the coin catalog for names; these sheets hold no coin.
      {
        provide: GoldCoinsService,
        useValue: { getGoldCoins: () => of([]) } as unknown as GoldCoinsService,
      },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  const panel = document.body.querySelector('[role="dialog"]');
  const rows = [...(panel?.querySelectorAll('li') ?? [])].map((li) =>
    (li.textContent ?? '').replace(/\s+/g, ' ').trim(),
  );

  return { rows, body: (panel?.textContent ?? '').replace(/\s+/g, ' ') };
}

describe('CountResultDialog', () => {
  // The expectation froze at 20 g when the sheet opened; a sale took 1 g before the close, so the
  // server measured 18 against 19. Printing the frozen 20 beside a −1 would not add up.
  it('prints what the drawer held at close, not the frozen expectation', async () => {
    const { rows } = await render(sheet([line(1, '22K', 20, 18, -1)]));

    expect(rows).toHaveLength(1);
    expect(rows[0]).toContain('22K valuable.kind.ScrapGold -1.00 valuable.grams');
    expect(rows[0]).toContain('vaultCount.expectedShort 19.00 valuable.grams');
    expect(rows[0]).toContain('vaultCount.result.counted 18.00 valuable.grams');
    expect(rows[0]).not.toContain('20.00');
  });

  it('lists only the rows that came out different, and marks a surplus with a plus', async () => {
    const { rows, body } = await render(
      sheet([line(1, '22K', 20, 20, 0), line(2, '24K', 5, 6, 1), line(3, '22K', 3, null, null)]),
    );

    expect(rows).toHaveLength(1);
    expect(rows[0]).toContain('+1.00 valuable.grams');
    expect(body).toContain('vaultCount.result.even');
    expect(body).toContain('vaultCount.result.uncounted');
  });

  it('says there was no difference when every counted row matched', async () => {
    const { rows, body } = await render(sheet([line(1, '22K', 20, 20, 0)]));

    expect(rows).toEqual([]);
    expect(body).toContain('vaultCount.result.noDifference');
    expect(body).not.toContain('vaultCount.result.uncounted');
  });
});
