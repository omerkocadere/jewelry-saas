export interface Environment {
  production: boolean;
  apiUrl: string;

  /** Public Turnstile site key; dev uses Cloudflare's always-pass test key. Empty in prod is
   *  fail-safe: the widget never renders and the backend rejects sign-ups. */
  turnstileSiteKey: string;

  /** Mirrors the backend `Registration:Enabled` kill switch — flip both together. Closed because
   *  onboarding is sales-led: SuperAdmin provisions tenants. */
  registrationEnabled: boolean;

  /** Validated by PrimeNG at startup; ours is the free Community tier. Not a secret — the key ships
   *  in the JS bundle either way. */
  primeUiLicenseKey: string;
}
