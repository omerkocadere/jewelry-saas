import { HttpErrorResponse } from '@angular/common/http';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { By } from '@angular/platform-browser';
import type {
  PriceScreenAssetDto,
  PriceScreenSummaryDto,
  UpdatePriceScreenCommand,
} from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of, throwError, type Observable } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { PriceScreenEditDialog } from './price-screen-edit-dialog';

/**
 * A dollar tenant's screen. Its board draws no notes, so the checklist offers none — but the screen still
 * holds the dollar note it was paired with, ready for the day the tenant prices in lira.
 */
const SCREEN: PriceScreenSummaryDto = {
  id: 3,
  name: 'Vitrin TV',
  storeId: 1,
  storeName: 'Avcılar',
  theme: 'Dark',
  announcement: null,
  visibleAssets: ['GOLD:24', 'CASH:USD'],
  lastSeenAt: null,
  isOnline: false,
};

const OFFERED: PriceScreenAssetDto[] = [
  { assetKey: 'GOLD:24', kind: 'Gold', purity: '24K', currency: null, coinCode: null },
  { assetKey: 'GOLD:22', kind: 'Gold', purity: '22K', currency: null, coinCode: null },
];

@Component({
  imports: [PriceScreenEditDialog],
  template: `<app-price-screen-edit-dialog
    [(visible)]="open"
    [screen]="screen"
    [assets]="assets"
  />`,
})
class HostComponent {
  readonly open = signal(true);
  readonly screen = SCREEN;
  readonly assets = OFFERED;
}

/** The dialog's own seams, reached the way its template reaches them. */
interface DialogSeams {
  setShown(key: string, on: boolean): void;
  editForm: FieldTree<unknown>;
}

async function render(answer: () => Observable<void> = () => of(undefined)) {
  const updatePriceScreen =
    vi.fn<(id: number, command: UpdatePriceScreenCommand) => Observable<void>>(answer);

  await TestBed.configureTestingModule({
    imports: [HostComponent],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      {
        provide: PriceScreensService,
        useValue: { updatePriceScreen } as unknown as PriceScreensService,
      },
      {
        provide: LookupData,
        useValue: {
          stores: signal([{ id: 1, name: 'Avcılar' }]),
          showCurrenciesOnPriceScreens: signal(false),
        } as unknown as LookupData,
      },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
    ],
  }).compileComponents();

  const fixture = TestBed.createComponent(HostComponent);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  const dialog = fixture.debugElement.query(By.directive(PriceScreenEditDialog))
    .componentInstance as unknown as DialogSeams;

  return { dialog, fixture, updatePriceScreen };
}

describe('PriceScreenEditDialog', () => {
  it('keeps a line the checklist does not offer when a box is ticked', async () => {
    const { dialog, fixture, updatePriceScreen } = await render();

    dialog.setShown('GOLD:22', true);
    fixture.detectChanges();
    await submit(dialog.editForm);

    expect(updatePriceScreen.mock.calls[0][1].visibleAssets).toEqual([
      'GOLD:24',
      'GOLD:22',
      'CASH:USD',
    ]);
  });

  it('keeps it when a box is unticked, too', async () => {
    const { dialog, fixture, updatePriceScreen } = await render();

    dialog.setShown('GOLD:24', false);
    fixture.detectChanges();
    await submit(dialog.editForm);

    expect(updatePriceScreen.mock.calls[0][1].visibleAssets).toEqual(['CASH:USD']);
  });

  it('shows a refusal about an item on the form, where the admin can read it', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: { errors: { 'visibleAssets[1]': ['No board quotes COIN:9 any more.'] } },
    });
    const { dialog } = await render(() => throwError(() => refusal));

    await submit(dialog.editForm);

    expect(
      dialog
        .editForm()
        .errors()
        .map((error) => error.message),
    ).toContain('No board quotes COIN:9 any more.');
  });
});
