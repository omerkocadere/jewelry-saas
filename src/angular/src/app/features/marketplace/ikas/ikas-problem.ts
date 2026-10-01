/** The ikas store refused the stored credentials, or this server cannot read them: connect again. */
export const RECONNECT_CODES: ReadonlySet<string> = new Set([
  'Marketplace.Ikas.CredentialsRejected',
  'Marketplace.Ikas.CredentialsUnreadable',
]);
