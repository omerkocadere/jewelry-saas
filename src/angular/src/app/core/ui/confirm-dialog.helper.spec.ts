import { TestBed } from '@angular/core/testing';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { providePrimeNG } from 'primeng/config';
import { of, throwError } from 'rxjs';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ConfirmDialogHelper } from './confirm-dialog.helper';
import { ToastHelper } from './toast.helper';

/**
 * The reason a cancellation may be given: asked only where a caller wants one, handed to the
 * operation as the server takes it, and never carried from one question into the next.
 */
describe('ConfirmDialogHelper — the reason box', () => {
  let helper: ConfirmDialogHelper;

  const words = { header: 'Cancel', message: 'Sure?', successMessage: 'Done', acceptLabel: 'Yes' };
  const reason = { label: 'Why', maxLength: 500 };

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        providePrimeNG({}),
        provideTranslocoTesting(),
        { provide: ToastHelper, useValue: { success: vi.fn() } },
      ],
    });

    helper = TestBed.inject(ConfirmDialogHelper);
  });

  it('hands the operation what was typed, without the spaces around it', () => {
    const operation = vi.fn(() => of(undefined));

    helper.confirmCancel(operation, { ...words, reason });
    helper.setReasonInput('  yanlış ayar yazıldı ');
    helper.onAccept();

    expect(operation).toHaveBeenCalledWith('yanlış ayar yazıldı');
    expect(helper.visible()).toBe(false);
  });

  it('hands over null for a box left empty: the reason is optional', () => {
    const operation = vi.fn(() => of(undefined));

    helper.confirmCancel(operation, { ...words, reason });
    helper.setReasonInput('   ');
    helper.onAccept();

    expect(operation).toHaveBeenCalledWith(null);
  });

  it('asks for none unless the caller wants one', () => {
    const operation = vi.fn(() => of(undefined));

    helper.confirmCancel(operation, words);

    expect(helper.config()?.reason).toBeUndefined();

    helper.onAccept();

    expect(operation).toHaveBeenCalledWith(null);
  });

  it('starts the next question with an empty box, whichever way the last one ended', () => {
    const operation = vi.fn(() => of(undefined));

    helper.confirmCancel(operation, { ...words, reason });
    helper.setReasonInput('first');
    helper.onReject();
    expect(helper.reasonInput()).toBe('');

    helper.confirmCancel(operation, { ...words, reason });
    helper.setReasonInput('second');
    helper.onAccept();
    expect(helper.reasonInput()).toBe('');
  });

  it('keeps the dialog open, and the reason in it, when the operation is refused', () => {
    // A 409 — the drawer no longer holds the goods. The interceptor says why; the question stays.
    helper.confirmCancel(() => throwError(() => new Error('refused')), { ...words, reason });
    helper.setReasonInput('typed once');
    helper.onAccept();

    expect(helper.visible()).toBe(true);
    expect(helper.loading()).toBe(false);
    expect(helper.reasonInput()).toBe('typed once');
  });
});
