import {
  afterNextRender,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  output,
  viewChild,
} from '@angular/core';
import { environment } from '@environments/environment';

// Minimal typing for the global Turnstile API injected by Cloudflare's script.
interface TurnstileApi {
  render(el: HTMLElement, options: TurnstileRenderOptions): string;
  reset(widgetId: string): void;
  remove(widgetId: string): void;
}
interface TurnstileRenderOptions {
  sitekey: string;
  callback: (token: string) => void;
  'error-callback'?: (errorCode?: string) => void;
  'expired-callback'?: () => void;
  'timeout-callback'?: () => void;
}
declare global {
  interface Window {
    turnstile?: TurnstileApi;
  }
}

// `?render=explicit` is Cloudflare's documented switch for manual rendering: it stops the script from
// auto-scanning the page for implicit `.cf-turnstile` elements and waits for our turnstile.render() call.
const SCRIPT_SRC = 'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit';

/**
 * Cloudflare Turnstile bot-check widget. Loads Cloudflare's script once, renders the challenge, and emits
 * the verification token via {@link resolved} (null when it expires/errors). The parent sends the token
 * with its request; the backend verifies it. Tokens are single-use — call {@link reset} after a failed
 * submit to obtain a fresh one.
 */
@Component({
  selector: 'app-turnstile',
  template: `<div #host></div>`,
})
export class Turnstile {
  /** Emits the token when the challenge resolves, or null when it expires/errors. */
  readonly resolved = output<string | null>();

  private readonly host = viewChild.required<ElementRef<HTMLElement>>('host');
  private readonly destroyRef = inject(DestroyRef);
  private widgetId?: string;

  constructor() {
    // Browser-only (afterNextRender never runs on the server) — the widget needs the DOM + window.
    afterNextRender(() => void this.renderWidget());
    this.destroyRef.onDestroy(() => {
      if (this.widgetId) window.turnstile?.remove(this.widgetId);
    });
  }

  /** Re-runs the challenge; a fresh token arrives via {@link resolved}. */
  reset(): void {
    if (this.widgetId) window.turnstile?.reset(this.widgetId);
  }

  private async renderWidget(): Promise<void> {
    // No site key (prod not yet configured) → leave the form gated rather than render a broken widget.
    if (!environment.turnstileSiteKey) {
      console.warn(
        'Turnstile site key is not configured; registration is blocked until it is set.',
      );
      return;
    }

    try {
      await loadScript();
    } catch {
      // Cloudflare's script is unreachable (network/adblock). Surface it instead of hanging: emit null
      // keeps the submit gated, and the warning explains why the widget never appeared.
      console.warn('Turnstile failed to load; registration stays gated.');
      this.resolved.emit(null);
      return;
    }

    // The component may have been destroyed while the script loaded — don't render into an orphan node.
    if (this.destroyRef.destroyed) return;

    this.widgetId = window.turnstile?.render(this.host().nativeElement, {
      sitekey: environment.turnstileSiteKey,
      callback: (token) => this.resolved.emit(token),
      // Any non-success outcome (error, expiry, interactive timeout) → null so the parent re-gates the
      // submit and can call reset() for a fresh challenge. Cloudflare passes an error code we don't need.
      'error-callback': () => this.resolved.emit(null),
      'expired-callback': () => this.resolved.emit(null),
      'timeout-callback': () => this.resolved.emit(null),
    });
  }
}

// Load Cloudflare's script once, shared across every widget instance.
let scriptPromise: Promise<void> | undefined;
function loadScript(): Promise<void> {
  if (window.turnstile) return Promise.resolve();
  scriptPromise ??= new Promise<void>((resolve, reject) => {
    const script = document.createElement('script');
    script.src = SCRIPT_SRC;
    script.async = true;
    script.defer = true;
    script.onload = () => resolve();
    script.onerror = () => reject(new Error('Failed to load Cloudflare Turnstile'));
    document.head.appendChild(script);
  });
  return scriptPromise;
}
