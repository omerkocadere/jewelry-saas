import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { GlobalDialogHelper, ToastHelper } from '@core/ui';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiErrorHandler } from './api-error-handler';

describe('ApiErrorHandler', () => {
  let navigate: ReturnType<typeof vi.fn>;
  let handler: ApiErrorHandler;

  beforeEach(() => {
    navigate = vi.fn(() => Promise.resolve(true));
    TestBed.configureTestingModule({
      providers: [
        provideTranslocoTesting(),
        { provide: Router, useValue: { navigate } },
        { provide: ToastHelper, useValue: { error: vi.fn() } },
        { provide: GlobalDialogHelper, useValue: { show: vi.fn(), showError: vi.fn() } },
      ],
    });
    handler = TestBed.inject(ApiErrorHandler);
  });

  const paymentRequired = (url: string) => new HttpErrorResponse({ status: 402, url });

  it('sends a lapsed shop’s staff to the payment page', () => {
    handler.handle(paymentRequired('https://api.kuyumsmart.com/api/Products'), {}, 'all');

    expect(navigate).toHaveBeenCalledWith(['/payment']);
  });
});
