import { Component, computed, inject, input, output } from '@angular/core';
import { injectT, LANGUAGE_OPTIONS, LanguageManager, type SupportedLang } from '@core/i18n';
import { FlagSelect } from '../flag-select/flag-select';

/**
 * The language picker, shared by the auth card and the profile page.
 *
 * Everything visual lives in {@link FlagSelect}, which the display-currency picker also uses. What
 * stays here is the part only languages have: reading the active one from {@link LanguageManager}.
 * Applying the choice remains the caller's, because the two differ — the auth card switches straight
 * away, while the profile page saves to the server first and only then calls `setLanguage`.
 *
 * Here rather than under `core/i18n/`, where it used to sit: two features use it, which is the line
 * `.claude/rules/frontend.md` draws for `shared/`. It also cost a cycle — the `@core/i18n` barrel
 * exported it, it imported the `@shared/ui` barrel, and since practically every component reaches
 * for `injectT` that made all of `shared/ui` a dependency of all of `core/i18n`. Benign until one
 * `shared/ui` component depended on another at class-definition time, then the second one resolved
 * to `undefined`.
 */
@Component({
  selector: 'app-language-select',
  imports: [FlagSelect],
  template: `
    <app-flag-select
      [options]="options"
      [value]="selected()"
      [pending]="pending()"
      [label]="t('profilePage.languageSection')"
      (valueChange)="langChange.emit($event)"
    />
  `,
})
export class LanguageSelect {
  /** The language whose save is still in flight, or `null` when nothing is pending. */
  readonly pending = input<SupportedLang | null>(null);

  readonly langChange = output<SupportedLang>();

  private readonly language = inject(LanguageManager);

  protected readonly t = injectT();
  protected readonly options = LANGUAGE_OPTIONS;

  /**
   * What the control displays — `pending` first, per {@link FlagSelect}'s contract, so a failed save
   * cannot leave the group stuck on the rejected language. On success this never matters:
   * `setLanguage` reloads the app.
   */
  protected readonly selected = computed(() => this.pending() ?? this.language.currentLang());
}
