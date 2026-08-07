import {
  afterNextRender,
  computed,
  DOCUMENT,
  effect,
  inject,
  Service,
  signal,
} from '@angular/core';
import { Meta } from '@angular/platform-browser';
import { injectLocalStorage } from '@core/utils/local-storage';
import { mediaQuerySignal } from '@core/utils/media-query.signal';

/** Persisted preference. `system` follows the OS and keeps following it as the OS changes. */
export type ThemePreference = 'light' | 'dark' | 'system';

/**
 * Icon per preference, for controls that surface the theme switch. Lives here so the app shell menu
 * and the kiosk (which renders outside the shell) can't drift apart.
 */
export const THEME_ICONS: Record<ThemePreference, string> = {
  light: 'pi pi-sun',
  dark: 'pi pi-moon',
  system: 'pi pi-desktop',
};

/** Cycle order for {@link ThemeManager.cycle} — hoisted so it isn't rebuilt on every tap. */
const NEXT_PREFERENCE: Record<ThemePreference, ThemePreference> = {
  light: 'dark',
  dark: 'system',
  system: 'light',
};

const STORAGE_KEY = 'ks-theme';
const DARK_QUERY = '(prefers-color-scheme: dark)';

@Service()
export class ThemeManager {
  private readonly document = inject(DOCUMENT);

  /**
   * The one browsing context this service touches. Null outside a browser (SSR, some test
   * environments), which is why `getComputedStyle` is reached through it rather than a global.
   */
  private readonly window = this.document.defaultView;

  private readonly storage = injectLocalStorage();
  private readonly meta = inject(Meta);

  readonly #preference = signal<ThemePreference>(this.restore());

  /**
   * What the user chose. `system` is the default — we only store an explicit override.
   *
   * Read-only on purpose: {@link set} also persists, so a direct `.set()` on the signal would
   * change the theme for this page load only and silently lose it on the next.
   */
  readonly preference = this.#preference.asReadonly();

  /** Tracks the OS setting so `system` stays live instead of freezing at boot. */
  private readonly systemPrefersDark = mediaQuerySignal(DARK_QUERY);

  /** Last scheme written to the DOM, so {@link apply} can skip a no-op re-application. */
  #appliedDark: boolean | undefined;

  /** The scheme actually in effect, after resolving `system`. */
  readonly isDark = computed(() =>
    this.preference() === 'system' ? this.systemPrefersDark() : this.preference() === 'dark',
  );

  constructor() {
    // Applied synchronously here rather than waiting for the first effect run: an app initializer
    // instantiates this service before the first render specifically to avoid a light-theme flash.
    this.apply(this.isDark());

    // `apply` above ran inside the app initializer, before PrimeNG's theme provider had injected its
    // token stylesheet — so the background it read resolved to nothing and the meta tag got a
    // transparent colour. Re-read once the first render is done and the tokens exist.
    afterNextRender(() => this.syncBrowserChrome());

    // Subsequent changes — user toggling, or the OS flipping while on `system`.
    // The OS query feeds `isDark` through `systemPrefersDark`, so this covers both.
    effect(() => this.apply(this.isDark()));
  }

  /** Cycles light → dark → system, so "follow the OS" stays reachable from the same control. */
  cycle(): void {
    this.set(NEXT_PREFERENCE[this.preference()]);
  }

  set(preference: ThemePreference): void {
    this.#preference.set(preference);

    // `system` is the default, so storing it would only pin a value we'd otherwise infer.
    if (preference === 'system') this.storage.remove(STORAGE_KEY);
    else this.storage.set(STORAGE_KEY, preference);
  }

  /**
   * `.dark` is the only switch we own: PrimeNG's `darkModeSelector` emits `.dark { color-scheme:
   * dark }`, and every theme token is a native `light-dark()` that reads `color-scheme` — so PrimeNG
   * tokens, Tailwind's `dark:` variant and native form controls all flip from this one class. Don't
   * set `color-scheme` here too; PrimeNG owns it.
   */
  private apply(isDark: boolean): void {
    // The constructor applies once, then the effect's first run applies the same value again.
    // Skipping the repeat matters because `syncBrowserChrome` reads a computed style right after
    // writing the class — a forced style recalculation, and the effect's run lands after the shell
    // has rendered, so it would flush over the whole tree. Also makes an OS change that resolves to
    // the scheme already in effect free.
    if (isDark === this.#appliedDark) return;

    this.#appliedDark = isDark;
    this.document.documentElement.classList.toggle('dark', isDark);
    this.syncBrowserChrome();
  }

  /**
   * Points `<meta name="theme-color">` at whatever the page background currently resolves to, so the
   * mobile browser chrome and PWA status bar match the app instead of staying stuck on one scheme.
   *
   * Reads the *computed* background off <body> rather than the custom property: a custom property
   * holding `light-dark(…)` reports its declared text, not the resolved colour.
   */
  private syncBrowserChrome(): void {
    if (!this.window) return;

    const content = this.window.getComputedStyle(this.document.body).backgroundColor;
    this.meta.updateTag({ name: 'theme-color', content });
  }

  private restore(): ThemePreference {
    const stored = this.storage.get(STORAGE_KEY);
    return stored === 'dark' || stored === 'light' ? stored : 'system';
  }
}
