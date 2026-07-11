/**
 * Environment configuration interface
 * Defines the structure for both development and production environments
 */
export interface Environment {
  production: boolean;
  apiUrl: string;
  localUrl?: string; // Optional: Only used in development for localhost testing
  /**
   * Image CDN origin (e.g. the CloudFront domain). When set, a `<link rel="preconnect">` is added
   * so the browser does DNS+TLS to the image host ahead of the first image fetch, and the origin is
   * registered in NgOptimizedImage's PRECONNECT_CHECK_BLOCKLIST to silence its dev warning.
   * Omit in dev (direct S3) to skip preconnect.
   */
  cdnUrl?: string;
  /**
   * Cloudflare Turnstile site key (public) for the registration bot-check widget. Dev uses Cloudflare's
   * always-pass test key; production must set the real site key from the Turnstile dashboard. Empty in
   * prod means the widget won't render and the backend rejects sign-ups (fail-safe).
   */
  turnstileSiteKey: string;
}
