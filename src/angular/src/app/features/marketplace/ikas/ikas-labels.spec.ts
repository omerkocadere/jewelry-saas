import { describe, expect, it } from 'vitest';
import {
  IKAS_PACKAGE_STATUSES,
  ikasLabel,
  packageStatusTag,
  paymentStatusTag,
} from './ikas-labels';

const t = (key: string) => `«${key}»`;

describe('ikas labels', () => {
  it('names a known parcel state in the reader’s language, coloured by what it asks of the shop', () => {
    expect(packageStatusTag('UNFULFILLED', t)).toEqual({
      label: '«marketplace.ikas.packageStatus.UNFULFILLED»',
      severity: 'warn',
    });
    expect(packageStatusTag('DELIVERED', t)?.severity).toBe('success');
    expect(packageStatusTag('CANCELLED', t)?.severity).toBe('danger');
  });

  it('shows a state ikas added after this release as ikas spells it, rather than as a blank', () => {
    expect(packageStatusTag('LOST_IN_SPACE', t)).toEqual({
      label: 'LOST_IN_SPACE',
      severity: 'secondary',
    });
    expect(ikasLabel('paymentMethod', 'CARRIER_PIGEON', t)).toBe('CARRIER_PIGEON');
  });

  it('draws no tag where ikas sent no state', () => {
    expect(packageStatusTag(null, t)).toBeNull();
    expect(paymentStatusTag(null, t)).toBeNull();
  });

  it('offers the filter exactly the parcel states the server accepts', () => {
    // `IkasPackageStatuses.All` in the Application layer — a value outside it is a 400.
    expect(IKAS_PACKAGE_STATUSES).toHaveLength(18);
    expect(new Set(IKAS_PACKAGE_STATUSES).size).toBe(18);
  });
});
