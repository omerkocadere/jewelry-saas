import { Environment } from './environment.interface';

export const environment: Environment = {
  production: true,
  apiUrl: '',
  // Image CDN origin — must match AWS:CloudFront:DomainName in backend config. Used for preconnect.
  // ⚠ Verify this matches the live distribution domain before deploy.
  cdnUrl: 'https://d3imt6smofqsnj.cloudfront.net',
  // Cloudflare Turnstile site key (public — safe to commit; the secret key lives only in the prod server env).
  turnstileSiteKey: '0x4AAAAAADzRX0mvKn5T1mhE',
  // Self-registration is closed (sales-led onboarding) — keep in sync with backend Registration:Enabled.
  registrationEnabled: false,
};
