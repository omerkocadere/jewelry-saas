import { Environment } from './environment.interface';

export const environment: Environment = {
  production: false,
  apiUrl: 'https://api.kuyumsmart.com',
  // apiUrl: 'http://localhost:5122',
  localUrl: 'http://localhost:5122',
  // Dev also serves images through CloudFront (the committed appsettings.json keeps the CloudFront
  // section, and the backend requires PrivateKeyPem at startup when it's present) — same domain as
  // prod. Set cdnUrl so dev gets the preconnect and NgOptimizedImage's dev-only preconnect warning
  // is silenced. Only a dev who explicitly removes the backend CloudFront section (S3 fallback) won't
  // hit this host — a harmless unused preconnect in that case.
  cdnUrl: 'https://d3imt6smofqsnj.cloudfront.net',
  // Cloudflare's official Turnstile test site key — always passes, dev-only. Never use in production.
  turnstileSiteKey: '1x00000000000000000000AA',
  // Self-registration is closed (sales-led onboarding) — keep in sync with backend Registration:Enabled.
  registrationEnabled: false,
};
