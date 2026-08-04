import { Environment } from './environment.interface';

export const environment: Environment = {
  production: true,
  apiUrl: '',
  // Cloudflare Turnstile site key (public — safe to commit; the secret key lives only in the prod server env).
  turnstileSiteKey: '0x4AAAAAADzRX0mvKn5T1mhE',
  // Self-registration is closed (sales-led onboarding) — keep in sync with backend Registration:Enabled.
  registrationEnabled: false,
  // PrimeUI Community licence — tier "community", valid until 2027-06-29.
  // ⚠ The issued key carries type "dev". Confirm on the PrimeUI account page whether a separate
  // deployment key is required before the next production release.
  primeUiLicenseKey:
    'eyJpZCI6IjA4YjNmMmQwLWY1ODctNDUyZS1hODNiLTMxMjMzMjk0ZGNjZCIsInByb2R1Y3QiOiJwcmltZXVpIiwidGllciI6ImNvbW11bml0eSIsInR5cGUiOiJkZXYiLCJpYXQiOjE3ODI3MjYzMzgsImV4cCI6MTgxNDI2MjMzOH0.CF_Ai-m3ikiV47NJAZsZO8Krbpl-BNbVVJzKC4cu57ACqdg0rtxcTXkP6dKFwtGKfei0tuOZBZduiVBfgpXuCQ',
};
