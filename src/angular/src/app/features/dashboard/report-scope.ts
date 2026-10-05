import { computed, inject, Injectable, signal } from '@angular/core';
import { LookupData } from '@core/data/lookup-data';

/**
 * Which store the owner's reports are narrowed to — one answer for the three screens that ask.
 *
 * The panel, the sales analysis and the stock report are one report read in three places, and a
 * reader who narrows the panel to a branch and then opens the stock report is still asking about
 * that branch. Held per screen, the filter reset on every move between them, and two screens open
 * one after the other answered for two different shops without saying so.
 *
 * Root-provided so it outlives a screen; it holds an id and nothing fetched.
 */
@Injectable({ providedIn: 'root' })
export class ReportScope {
  private readonly lookup = inject(LookupData);

  /**
   * What the picker wrote. `undefined` is "every store" — the option's own value — and a `null` from
   * any other writer means the same.
   */
  readonly selected = signal<number | null | undefined>(undefined);

  /**
   * The store the reports ask for, or `undefined` for all of them.
   *
   * **Only ever a store this session can name.** The service outlives a sign-out, and an id carried
   * into another shop's session would narrow its reports to a store it does not have — every figure
   * nought, and nothing on screen to say why. A stale id reads as "every store" instead.
   */
  readonly storeId = computed(() => {
    const selected = this.selected();

    return selected != null && this.lookup.stores().some((store) => store.id === selected)
      ? selected
      : undefined;
  });

  /** True while the reports are narrowed to one store — which leaves a store breakdown one row long. */
  readonly isFiltered = computed(() => this.storeId() !== undefined);
}
