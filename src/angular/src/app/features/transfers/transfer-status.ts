import type { TransferRequestStatus } from '@core/api/models';
import type { TagSeverity } from 'primeng/types/tag';

/**
 * Every status of a product transfer, and the tag colour each one gets. One table so the list's
 * filter dropdown and its column cannot list different statuses — they were two hand-written lists
 * before, and a fifth status added on the backend would have appeared in neither.
 *
 * <p><b>The kasa transfers screen wears the same colours</b> — the two sit side by side in the menu
 * and share their words, so a word must not change colour between them. Its own `transferSeverity`
 * is checked against this table (`vaults/transfers/transfer-status.spec.ts`), which is why it is
 * exported from a file of its own rather than kept inside the list component.</p>
 */
export const STATUS_SEVERITY: Readonly<Record<TransferRequestStatus, TagSeverity>> = {
  Pending: 'warn',
  Approved: 'success',
  Rejected: 'danger',
  Cancelled: 'danger',
};
