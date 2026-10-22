import { Environment } from './environment.interface';

export const environment: Environment = {
  production: false,
  // The tunnel, not localhost: dev is tested from a phone (QR scan, mobile AI Studio), and a device
  // on the tunnel would resolve `localhost` to itself. Only `npm run start:tunnel` uses it; a browser-only
  // session runs `npm start` (environment.local.ts) — never edit this line for one.
  apiUrl: 'https://api.kuyumsmart.com',
  // Cloudflare's official Turnstile test site key — always passes, dev-only. Never use in production.
  turnstileSiteKey: '1x00000000000000000000AA',
  // Self-registration is closed (sales-led onboarding) — keep in sync with backend Registration:Enabled.
  registrationEnabled: false,
  // PrimeUI Community licence — tier "community", type "dev", valid until 2027-06-29.
  primeUiLicenseKey:
    'eyJpZCI6IjA4YjNmMmQwLWY1ODctNDUyZS1hODNiLTMxMjMzMjk0ZGNjZCIsInByb2R1Y3QiOiJwcmltZXVpIiwidGllciI6ImNvbW11bml0eSIsInR5cGUiOiJkZXYiLCJpYXQiOjE3ODI3MjYzMzgsImV4cCI6MTgxNDI2MjMzOH0.CF_Ai-m3ikiV47NJAZsZO8Krbpl-BNbVVJzKC4cu57ACqdg0rtxcTXkP6dKFwtGKfei0tuOZBZduiVBfgpXuCQ',
};
