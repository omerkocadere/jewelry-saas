import type { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { ToastHelper } from '@core/ui';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderCancelDialog } from './order-cancel-dialog';

/** The dialog's own draft and form, as its template binds them. */
interface CancelSeams {
  draft: WritableSignal<{ reason: string; note: string }>;
  cancelForm: FieldTree<{ reason: string; note: string }>;
}

const REASONS = ['Müşteri vazgeçti', 'Ödeme gelmedi'];

function open() {
  const cancelTrackedOrder = vi.fn(() => of(undefined));
  const success = vi.fn();
  TestBed.configureTestingModule({
    imports: [OrderCancelDialog],
    providers: [
      provideTranslocoTesting(),
      { provide: OrderTrackingService, useValue: { cancelTrackedOrder } },
      { provide: ToastHelper, useValue: { success } },
    ],
  }).overrideComponent(OrderCancelDialog, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(OrderCancelDialog);
  fixture.componentRef.setInput('visible', true);
  fixture.componentRef.setInput('orderId', 7);
  fixture.componentRef.setInput('reasons', REASONS);
  fixture.detectChanges();
  const saved = vi.fn();
  fixture.componentInstance.saved.subscribe(saved);
  const seams = fixture.componentInstance as unknown as CancelSeams;
  return {
    fixture,
    cancelTrackedOrder,
    success,
    saved,
    draft: seams.draft,
    form: seams.cancelForm,
  };
}

describe('OrderCancelDialog', () => {
  // The reason is one of the tenant's list, the note is free text beside it.
  it('sends the picked reason and the trimmed note, then closes and tells the drawer', async () => {
    const { fixture, cancelTrackedOrder, success, saved, draft, form } = open();
    draft.set({ reason: 'Ödeme gelmedi', note: '  Telefonda söyledi ' });

    await submit(form);

    expect(cancelTrackedOrder).toHaveBeenCalledWith(
      7,
      { reason: 'Ödeme gelmedi', note: 'Telefonda söyledi' },
      expect.anything(),
    );
    expect(success).toHaveBeenCalledWith('orderTracking.detail.cancelled');
    expect(saved).toHaveBeenCalledTimes(1);
    expect(fixture.componentInstance.visible()).toBe(false);
  });

  it('sends no note when none is written', async () => {
    const { cancelTrackedOrder, draft, form } = open();
    draft.set({ reason: 'Müşteri vazgeçti', note: '   ' });

    await submit(form);

    expect(cancelTrackedOrder).toHaveBeenCalledWith(
      7,
      { reason: 'Müşteri vazgeçti', note: null },
      expect.anything(),
    );
  });

  // The server and the table refuse a cancel without a reason; the dialog is the first to.
  it('sends nothing until a reason is picked', async () => {
    const { fixture, cancelTrackedOrder, saved, draft, form } = open();
    draft.set({ reason: '', note: 'not yalnız' });

    await submit(form);

    expect(cancelTrackedOrder).not.toHaveBeenCalled();
    expect(saved).not.toHaveBeenCalled();
    expect(form.reason().invalid()).toBe(true);
    expect(fixture.componentInstance.visible()).toBe(true);
  });

  it("holds the note to the server's column", () => {
    const { draft, form } = open();

    draft.set({ reason: 'Müşteri vazgeçti', note: 'a'.repeat(1000) });
    expect(form.note().invalid()).toBe(false);

    draft.set({ reason: 'Müşteri vazgeçti', note: 'a'.repeat(1001) });
    expect(form.note().invalid()).toBe(true);
  });

  // The last order's reason is not this one's.
  it('starts empty at every opening', () => {
    const { fixture, draft } = open();
    draft.set({ reason: 'Ödeme gelmedi', note: 'yarım kalmış not' });

    fixture.componentRef.setInput('visible', false);
    fixture.detectChanges();
    fixture.componentRef.setInput('visible', true);
    fixture.detectChanges();

    expect(draft()).toEqual({ reason: '', note: '' });
  });
});
