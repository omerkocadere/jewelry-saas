import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { OrderChoicesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { describe, expect, it } from 'vitest';
import { ChoicesTab } from './choices-tab';

const choices: OrderChoicesDto = {
  platingChoices: ['14K altın 0,10 mikron'],
  paymentNoteChoices: ['Görselden sonra havale bekleniyor'],
  orderNoteChoices: [],
};

/** The lists as the tab's form edits them. */
interface ChoicesSeams {
  draft: WritableSignal<OrderChoicesDto>;
}

async function render() {
  TestBed.configureTestingModule({
    imports: [ChoicesTab],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: {} },
      { provide: ToastHelper, useValue: {} },
    ],
  }).overrideComponent(ChoicesTab, { set: { template: '', imports: [] } });

  const fixture = TestBed.createComponent(ChoicesTab);
  fixture.componentRef.setInput('choices', choices);
  fixture.detectChanges();
  return { fixture, tab: fixture.componentInstance as unknown as ChoicesSeams };
}

describe('ChoicesTab', () => {
  // "Şimdi eşitle", or a save on another tab, reads the setup again: the same lists in new arrays. A choice typed and
  // not saved yet must stay.
  it('keeps unsaved choices when the setup is read again with the same lists', async () => {
    const { fixture, tab } = await render();
    tab.draft.update((d) => ({ ...d, orderNoteChoices: ['Kargo öncesi görsel atılacak'] }));

    fixture.componentRef.setInput('choices', structuredClone(choices));
    fixture.detectChanges();

    expect(tab.draft().orderNoteChoices).toEqual(['Kargo öncesi görsel atılacak']);
  });

  it('starts over from the stored lists once other lists are stored', async () => {
    const { fixture, tab } = await render();
    tab.draft.update((d) => ({ ...d, orderNoteChoices: ['Kargo öncesi görsel atılacak'] }));

    fixture.componentRef.setInput('choices', { ...choices, orderNoteChoices: ['Acil'] });
    fixture.detectChanges();

    expect(tab.draft().orderNoteChoices).toEqual(['Acil']);
  });
});
