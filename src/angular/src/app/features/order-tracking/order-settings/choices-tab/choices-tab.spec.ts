import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import type { OrderChoicesDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ChoicesTab } from './choices-tab';

const choices: OrderChoicesDto = {
  platingChoices: ['14K altın 0,10 mikron'],
  orderNoteChoices: [],
  cancelReasons: [{ id: 1, name: 'Müşteri vazgeçti', isActive: true }],
  paymentNotes: [{ id: 5, name: 'Görselden sonra havale bekleniyor', isActive: true }],
  duplicateWindowDays: 10,
};

/** The shortcuts as the tab's form edits them. */
interface ChoicesSeams {
  draft: WritableSignal<
    Pick<OrderChoicesDto, 'platingChoices' | 'orderNoteChoices'> & {
      duplicateWindowDays: number | null;
    }
  >;
  choicesForm: FieldTree<{ duplicateWindowDays: number | null }>;
  explainDays(): number;
}

async function render(options: { template?: boolean } = {}) {
  const api = { setOrderChoices: vi.fn(() => of(undefined)) };
  TestBed.configureTestingModule({
    imports: [ChoicesTab],
    providers: [
      providePrimeNG({}),
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: api },
      { provide: ToastHelper, useValue: { success: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: {} },
    ],
  });
  if (!options.template) {
    TestBed.overrideComponent(ChoicesTab, { set: { template: '', imports: [] } });
  }

  const fixture = TestBed.createComponent(ChoicesTab);
  fixture.componentRef.setInput('choices', choices);
  fixture.detectChanges();
  await fixture.whenStable();
  return {
    fixture,
    api,
    host: fixture.nativeElement as HTMLElement,
    tab: fixture.componentInstance as unknown as ChoicesSeams,
  };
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

  it('starts over once another duplicate window is stored', async () => {
    const { fixture, tab } = await render();
    tab.draft.update((d) => ({ ...d, duplicateWindowDays: 20 }));

    fixture.componentRef.setInput('choices', { ...choices, duplicateWindowDays: 14 });
    fixture.detectChanges();

    expect(tab.draft().duplicateWindowDays).toBe(14);
  });

  // "Mükerrer olabilir" looks this many days either side of an order; the server takes 1 to 60.
  it('saves the duplicate window with the shortcuts', async () => {
    const { fixture, api, host, tab } = await render({ template: true });
    // The shortcuts' own button: each table above has an "add" button of its own.
    const save = () =>
      host
        .querySelector('#ot-choices-window')!
        .closest('form')!
        .querySelector<HTMLButtonElement>('button[type="submit"]')!;
    const settle = async () => {
      fixture.detectChanges();
      await fixture.whenStable();
    };

    expect(host.querySelector<HTMLInputElement>('#ot-choices-window')?.value).toBe('10');

    for (const outside of [0, 61, null]) {
      tab.draft.update((d) => ({ ...d, duplicateWindowDays: outside }));
      tab.choicesForm.duplicateWindowDays().markAsTouched();
      await settle();
      expect(save().disabled, `${outside}`).toBe(true);
    }

    tab.draft.update((d) => ({ ...d, duplicateWindowDays: 14 }));
    await settle();
    expect(save().disabled).toBe(false);

    await submit(tab.choicesForm);

    expect(api.setOrderChoices).toHaveBeenCalledWith(
      {
        platingChoices: ['14K altın 0,10 mikron'],
        orderNoteChoices: [],
        duplicateWindowDays: 14,
      },
      expect.anything(),
    );
  });

  // The payment notes and the cancel reasons are lists an order is picked from: a table each, saved as they are changed —
  // not tags saved with the shortcuts, which is why "Kaydet" no longer sends them.
  it('draws the payment notes and the cancel reasons as tables of their own', async () => {
    const { host } = await render({ template: true });

    expect(host.querySelectorAll('app-choice-list').length).toBe(2);
    expect(host.querySelector('#ot-choices-platingChoices')).not.toBeNull();
    expect(host.querySelector('#ot-choices-orderNoteChoices')).not.toBeNull();
    expect(host.querySelector('#ot-choices-cancelReasonChoices')).toBeNull();
    expect(host.querySelector('#ot-choices-paymentNoteChoices')).toBeNull();
  });

  // The "?" names the rule the tenant has: a number the form refuses is not one, so it says the stored one.
  it('names the typed window in its explanation only while the window is one the form takes', async () => {
    const { tab } = await render();

    tab.draft.update((d) => ({ ...d, duplicateWindowDays: 14 }));
    expect(tab.explainDays()).toBe(14);

    for (const refused of [0, 61, 600, null]) {
      tab.draft.update((d) => ({ ...d, duplicateWindowDays: refused }));
      expect(tab.explainDays(), `${refused}`).toBe(10);
    }
  });
});
