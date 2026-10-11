import { VaultTransferStatus } from '@core/api/models';
import { STATUS_SEVERITY } from '@features/transfers/transfer-status';
import { describe, expect, it } from 'vitest';
import { transferSeverity } from './transfer-status';

describe('transferSeverity', () => {
  it('colours a kasa transfer the way the product transfers screen colours the same word', () => {
    // Read off the product screen's own table rather than a copy of it: a copy stays green when
    // that table changes, which is the drift this exists to catch.
    for (const status of Object.values(VaultTransferStatus)) {
      expect(transferSeverity(status), status).toBe(STATUS_SEVERITY[status]);
    }
  });
});
