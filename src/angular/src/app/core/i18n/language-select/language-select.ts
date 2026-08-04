import { Component, computed, inject, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { SelectButton } from 'primeng/selectbutton';
import { injectT } from '../inject-t';
import { LANGUAGE_OPTIONS, LanguageManager, type SupportedLang } from '../language-manager';

/**
 * The language picker, shared by the auth card and the profile page.
 *
 * It renders the choice and reports it; applying it stays with the caller, because the two differ:
 * the auth card switches straight away, while the profile page saves to the server first and only
 * then calls `setLanguage`. `pending` covers that second case — pass the language being saved and
 * the control disables itself and shows a spinner on that segment.
 */
@Component({
  selector: 'app-language-select',
  imports: [FormsModule, SelectButton],
  templateUrl: './language-select.html',
})
export class LanguageSelect {
  /** The language whose save is still in flight, or `null` when nothing is pending. */
  readonly pending = input<SupportedLang | null>(null);

  readonly langChange = output<SupportedLang>();

  private readonly language = inject(LanguageManager);

  protected readonly t = injectT();
  protected readonly options = LANGUAGE_OPTIONS;

  /**
   * What the control displays. Not `currentLang()` directly: SelectButton keeps its own copy of the
   * value once clicked, and binding a signal that never changed leaves it showing a language whose
   * save failed — with no way back, because it refuses to re-emit for the already-selected option
   * (`onOptionSelect` early-returns when `allowEmpty` is false). Following `pending` back to `null`
   * pushes the real language in and unsticks it. On success this never runs: `setLanguage` reloads.
   */
  protected readonly selected = computed(() => this.pending() ?? this.language.currentLang());
}
