import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { GlobalDialogHelper, ToastHelper } from '@core/ui';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiErrorHandler } from './api-error-handler';

describe('ApiErrorHandler', () => {
  let navigate: ReturnType<typeof vi.fn>;
  let toastError: ReturnType<typeof vi.fn>;
  let handler: ApiErrorHandler;

  beforeEach(() => {
    navigate = vi.fn(() => Promise.resolve(true));
    toastError = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideTranslocoTesting(),
        { provide: Router, useValue: { navigate } },
        { provide: ToastHelper, useValue: { error: toastError } },
        { provide: GlobalDialogHelper, useValue: { show: vi.fn(), showError: vi.fn() } },
      ],
    });
    handler = TestBed.inject(ApiErrorHandler);
  });

  const paymentRequired = (url: string) => new HttpErrorResponse({ status: 402, url });

  it('sends a lapsed tenant’s staff to the payment page', () => {
    handler.handle(paymentRequired('https://api.kuyumsmart.com/api/Products'), {}, 'all');

    expect(navigate).toHaveBeenCalledWith(['/payment']);
  });

  describe('a conflict', () => {
    const conflict = new HttpErrorResponse({ status: 409 });

    it('is toasted with what the server said', () => {
      handler.handle(conflict, { code: 'Sale.Conflict', detail: 'Another seller moved it first.' });

      expect(toastError).toHaveBeenCalledWith('Another seller moved it first.', expect.any(String));
    });

    it('is not toasted when it is an identification demand: the screen asks it as a question', () => {
      // "İşlem yapılamadı" over the dialog that is already asking for the customer's identity, on a phone,
      // covers the dialog's own title.
      handler.handle(conflict, {
        code: 'Identification.Required',
        detail: 'Identification is required.',
        identification: { thresholdTry: 370_000, amountTry: 400_000, reason: 'Amount', linked: [] },
      });

      expect(toastError).not.toHaveBeenCalled();
    });
  });
});
