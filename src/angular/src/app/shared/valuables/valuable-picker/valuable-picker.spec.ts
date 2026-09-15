import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import type { Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SIGNAL_FORM } from '@shared/forms';
import { GoldCoinCatalog } from '@shared/valuables/valuable';
import { providePrimeNG } from 'primeng/config';
import { beforeEach, describe, expect, it } from 'vitest';
import { ValuablePicker } from './valuable-picker';

/**
 * The karat has to follow the kind, and only the running component can say that it does — the rule
 * lives in an effect over a bound field, not in a function a pure spec could call.
 *
 * What went wrong without it: picking "Gram Altın" left the karat on whatever the previous kind had,
 * so a bar was offered at 22K and quoted at 22K's rate. Silver was worse — 22K is not a hallmark
 * a silver bar has, so the line only failed at the backend, after the weight and the price were typed.
 */
@Component({
  imports: [ValuablePicker, SIGNAL_FORM],
  template: `
    <app-valuable-picker
      [kind]="pickerForm.kind"
      [currency]="pickerForm.currency"
      [purity]="pickerForm.purity"
      [goldCoinId]="pickerForm.goldCoinId"
      [selectedKind]="draft().kind"
    />
  `,
})
class HostComponent {
  readonly draft = signal({
    kind: 'GoldCoin' as ValuableKind,
    currency: 'TRY' as SettlementUnit,
    purity: '22K' as Karat,
    goldCoinId: null as number | null,
  });

  readonly pickerForm = form(this.draft);
}

/** Opened on a row that already has a karat, the way an edit dialog would. */
@Component({
  imports: [ValuablePicker, SIGNAL_FORM],
  template: `
    <app-valuable-picker
      [kind]="pickerForm.kind"
      [currency]="pickerForm.currency"
      [purity]="pickerForm.purity"
      [goldCoinId]="pickerForm.goldCoinId"
      [selectedKind]="draft().kind"
    />
  `,
})
class SeededHostComponent {
  readonly draft = signal({
    kind: 'ScrapGold' as ValuableKind,
    currency: 'TRY' as SettlementUnit,
    purity: '18K' as Karat,
    goldCoinId: null as number | null,
  });

  readonly pickerForm = form(this.draft);
}

/** Enough of {@link GoldCoinCatalog} for the picker to render its coin select empty. */
const STUB_CATALOG = {
  coins: () => [],
  selectableCoins: () => [],
  byId: () => new Map(),
  isLoading: () => false,
} as unknown as GoldCoinCatalog;

describe('ValuablePicker', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;

  const settle = async (): Promise<void> => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  const pick = async (kind: ValuableKind): Promise<void> => {
    host.draft.update((draft) => ({ ...draft, kind }));
    await settle();
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [HostComponent],
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        // A stub rather than `provideHttpClientTesting`: the real catalog leaves its coin request
        // open, and `whenStable` then never resolves. Nothing here asks about coins anyway.
        { provide: GoldCoinCatalog, useValue: STUB_CATALOG },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('opens gram altın at 24K — the reported bug, where it carried 22K over', async () => {
    await pick('GoldBar');

    expect(host.draft().purity).toBe('24K');
  });

  it('opens a silver bar at 999, which a gold karat left invalid until the backend refused it', async () => {
    await pick('SilverBar');

    expect(host.draft().purity).toBe('999');
  });

  it('opens scrap gold at 24K, back from a kind that moved it', async () => {
    await pick('SilverBar');
    await pick('ScrapGold');

    expect(host.draft().purity).toBe('24K');
  });

  it('leaves a karat the seller chose alone while the kind stands still', async () => {
    await pick('ScrapGold');

    host.draft.update((draft) => ({ ...draft, purity: '14K' as Karat }));
    await settle();

    expect(host.draft().purity).toBe('14K');
  });

  it('does not touch the karat a screen opened on', async () => {
    const seeded = TestBed.createComponent(SeededHostComponent);
    seeded.detectChanges();
    await seeded.whenStable();
    seeded.detectChanges();

    expect(seeded.componentInstance.draft().purity).toBe('18K');
  });
});
