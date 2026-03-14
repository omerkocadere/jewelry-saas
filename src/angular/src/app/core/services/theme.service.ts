import { Injectable, signal } from '@angular/core';

// localStorage key for persisted theme preference.
const STORAGE_KEY = 'ks-theme';

@Injectable({ providedIn: 'root' })
export class ThemeService {
  // True => dark theme is active.
  readonly isDark = signal<boolean>(this.loadPreference());

  constructor() {
    // Apply initial theme class once service is created.
    document.documentElement.classList.toggle('dark', this.isDark());
  }

  // Toggle current theme, update reactive state and persist preference.
  toggle(): void {
    const next = !this.isDark();
    this.isDark.set(next);
    document.documentElement.classList.toggle('dark', next);
    localStorage.setItem(STORAGE_KEY, next ? 'dark' : 'light');
  }

  // 1) Use stored preference if present.
  // 2) Otherwise fallback to OS preference.
  private loadPreference(): boolean {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (stored === 'dark' || stored === 'light') return stored === 'dark';
    return matchMedia('(prefers-color-scheme: dark)').matches;
  }
}
