import { HttpErrorResponse } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import { isApprovalRequired } from './approval';

describe('isApprovalRequired', () => {
  it('reads the neutral approval code off a 409', () => {
    expect(
      isApprovalRequired(
        new HttpErrorResponse({ status: 409, error: { code: 'Approval.Required' } }),
      ),
    ).toBe(true);
  });

  it('is false for any other refusal', () => {
    expect(
      isApprovalRequired(
        new HttpErrorResponse({ status: 409, error: { code: 'RateLock.Expired' } }),
      ),
    ).toBe(false);
    expect(isApprovalRequired(new Error('x'))).toBe(false);
  });
});
