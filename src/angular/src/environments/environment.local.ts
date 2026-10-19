import { Environment } from './environment.interface';

export const environment: Environment = {
  production: false,
  // The backend on this machine, straight: `npm run start:local`. A browser-only session — and the only
  // way in to a backend run as Production (Manage-KuyumSmart.ps1, PROD), whose session cookie is SameSite=Lax and
  // so never rides from localhost to the api.kuyumsmart.com tunnel, another site.
  apiUrl: 'http://localhost:5122',
  // Cloudflare's official Turnstile test site key — always passes, dev-only. Never use in production.
  turnstileSiteKey: '1x00000000000000000000AA',
  // Self-registration is closed (sales-led onboarding) — keep in sync with backend Registration:Enabled.
  registrationEnabled: false,
  // PrimeUI Community licence — tier "community", type "dev", valid until 2027-06-29.
  primeUiLicenseKey:
    'eyJpZCI6IjA4YjNmMmQwLWY1ODctNDUyZS1hODNiLTMxMjMzMjk0ZGNjZCIsInByb2R1Y3QiOiJwcmltZXVpIiwidGllciI6ImNvbW11bml0eSIsInR5cGUiOiJkZXYiLCJpYXQiOjE3ODI3MjYzMzgsImV4cCI6MTgxNDI2MjMzOH0.CF_Ai-m3ikiV47NJAZsZO8Krbpl-BNbVVJzKC4cu57ACqdg0rtxcTXkP6dKFwtGKfei0tuOZBZduiVBfgpXuCQ',
};
