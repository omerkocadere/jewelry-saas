import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { formatDay } from '@shared/utils/date-range';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderCallBackDialog } from './order-dialogs';

/** The dialog's own draft and form, as its template binds them. */
interface DaySeams {
  draft: WritableSignal<{ callBackOn: Date | null; note: string }>;
  dayForm: FieldTree<{ callBackOn: Date | null; note: string }>;
}

function open(day: string | null = null, note: string | null = null) {
  const setTrackedOrderCallBack = vi.fn(() => of(undefined));
  const success = vi.fn();
  TestBed.configureTestingModule({
    imports: [OrderCallBackDialog],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { setTrackedOrderCallBack } },
      { provide: ToastHelper, useValue: { success } },
    ],
  }).overrideComponent(OrderCallBackDialog, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(OrderCallBackDialog);
  fixture.componentRef.setInput('visible', true);
  fixture.componentRef.setInput('orderId', 7);
  fixture.componentRef.setInput('callBackOn', day);
  fixture.componentRef.setInput('callBackNote', note);
  fixture.detectChanges();
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  const seams = fixture.componentInstance as unknown as DaySeams;
  return { fixture, setTrackedOrderCallBack, success, saved, draft: seams.draft, form: seams.dayForm };
}

describe('OrderCallBackDialog', () => {
  // The day and its reason are one decision: sent together, the words trimmed.
  it('sends the day and the trimmed note together, then closes and tells the drawer', async () => {
    const { fixture, setTrackedOrderCallBack, success, saved, draft, form } = open();
    draft.set({ callBackOn: new Date(2026, 10, 2), note: '  Maaş yatınca arayın ' });

    await submit(form);

    expect(setTrackedOrderCallBack).toHaveBeenCalledWith(
      7,
      { id: 7, callBackOn: '2026-11-02', note: 'Maaş yatınca arayın' },
      expect.anything(),
    );
    expect(success).toHaveBeenCalledWith('orderTracking.call.daySaved');
    expect(saved).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.visible()).toBe(false);
  });

  it('sends no note when none is written — the day alone is still a plan', async () => {
    const { setTrackedOrderCallBack, draft, form } = open();
    draft.set({ callBackOn: new Date(2026, 10, 2), note: '   ' });

    await submit(form);

    expect(setTrackedOrderCallBack).toHaveBeenCalledWith(
      7,
      { id: 7, callBackOn: '2026-11-02', note: null },
      expect.anything(),
    );
  });

  // The words are the day's: opened on a day that holds some, the box shows them, so moving the day carries them and
  // clearing the box takes them away.
  it('opens on the order\'s day and its note, and sends them again as they are', async () => {
    const { setTrackedOrderCallBack, draft, form } = open('2026-11-02', 'Kargo gelince arayın');

    expect(formatDay(draft().callBackOn)).toBe('2026-11-02');
    expect(draft().note).toBe('Kargo gelince arayın');

    await submit(form);

    expect(setTrackedOrderCallBack).toHaveBeenCalledWith(
      7,
      { id: 7, callBackOn: '2026-11-02', note: 'Kargo gelince arayın' },
      expect.anything(),
    );
  });

  // The server refuses a plan with no day; the dialog is the first to, note or no note.
  it('sends nothing until a day is picked', async () => {
    const { fixture, setTrackedOrderCallBack, saved, draft, form } = open();
    draft.set({ callBackOn: null, note: 'not yalnız' });

    await submit(form);

    expect(setTrackedOrderCallBack).not.toHaveBeenCalled();
    expect(saved).not.toHaveBeenCalled();
    expect(form.callBackOn().invalid()).toBe(true);
    expect(fixture.componentInstance.visible()).toBe(true);
  });

  it("holds the note to the server's column", () => {
    const { draft, form } = open();

    draft.set({ callBackOn: new Date(2026, 10, 2), note: 'a'.repeat(300) });
    expect(form.note().invalid()).toBe(false);

    draft.set({ callBackOn: new Date(2026, 10, 2), note: 'a'.repeat(301) });
    expect(form.note().invalid()).toBe(true);
  });

  // The last order's words are not this one's.
  it('starts from the order\'s own note at every opening', () => {
    const { fixture, draft } = open('2026-11-02', 'Kargo gelince arayın');
    draft.set({ callBackOn: new Date(2026, 10, 9), note: 'yarım kalmış not' });

    fixture.componentRef.setInput('visible', false);
    fixture.detectChanges();
    fixture.componentRef.setInput('visible', true);
    fixture.detectChanges();

    expect(formatDay(draft().callBackOn)).toBe('2026-11-02');
    expect(draft().note).toBe('Kargo gelince arayın');
  });
});
