import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, computed, debounced, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form } from '@angular/forms/signals';
import type { FreezeListEntryDto, FreezeListSection } from '@core/api/models';
import { PlatformFreezeListService } from '@core/api/platform-freeze-list/platform-freeze-list.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import { runBusy, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM } from '@shared/forms';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { SECTION_LABEL } from '@shared/compliance/compliance-labels';

/** The shortest search worth sending: one letter matches a third of the list. */
const MIN_TERM = 2;

/** Long enough that a typist is not sending a request per key. */
const SEARCH_DEBOUNCE_MS = 400;

/**
 * The platform's copy of MASAK's freeze list, for the KuyumSmart team: whether it is being kept current, what each
 * version held, and a search over it — the first thing to reach for when a tenant asks "why was this customer held".
 *
 * <p>SuperAdmin only. Search names are the list's own and are read here; they never reach a tenant.</p>
 */
@Component({
  selector: 'app-freeze-list-page',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    DecimalPipe,
    EmptyState,
    InputText,
    LoadError,
    Message,
    PageHeader,
    SIGNAL_FORM,
    Skeleton,
    TableModule,
  ],
  templateUrl: './freeze-list-page.html',
})
export class FreezeListPage {
  private readonly api = inject(PlatformFreezeListService);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();

  protected readonly sectionLabel = SECTION_LABEL;
  // A method as well: a `p-table` row is untyped in its template, and a method asks for the enum.
  protected sectionText = (section: FreezeListSection): string => this.t(SECTION_LABEL[section]);
  protected readonly minTerm = MIN_TERM;

  // Suppressed: the page draws its own failure, so a toast would say it twice.
  protected readonly overviewResource = rxResource({
    stream: () => this.api.getFreezeListOverview(suppressErrors()),
  });
  protected readonly overview = valueOr(this.overviewResource, null);

  /** The newest version: what the list is made of now. */
  protected readonly current = computed(() => this.overview()?.versions[0] ?? null);

  protected readonly refreshing = signal(false);

  // A single-field Signal Form, so the box binds the way every other does.
  private readonly criteria = signal({ term: '' });
  protected readonly searchForm = form(this.criteria);

  private readonly term = computed(() => this.criteria().term.trim());
  private readonly debouncedTerm = debounced(this.term, SEARCH_DEBOUNCE_MS);

  /** Idle until the term is long enough: `undefined` params fetch nothing. */
  protected readonly results = rxResource({
    params: () => {
      const term = this.debouncedTerm.hasValue() ? this.debouncedTerm.value() : '';
      return term.length >= MIN_TERM ? term : undefined;
    },
    stream: ({ params }) => this.api.searchFreezeList({ term: params }, suppressErrors()),
  });

  protected readonly found = valueOr(this.results, [] as FreezeListEntryDto[]);

  /** Whether there is a term to show an empty answer for — not before anything was asked. */
  protected readonly searched = computed(() => this.results.hasValue());

  protected async refresh(): Promise<void> {
    await runBusy(this.refreshing, async () => {
      const overview = await lastValueFrom(this.api.refreshPlatformFreezeList());
      this.overviewResource.set(overview);
      if (overview.consecutiveFailures === 0)
        this.toast.success(this.t('compliance.listRefreshed'));
      else this.toast.warn(this.t('compliance.refreshFailed'));
    });
  }

  /** The first twelve characters of a version's hash: enough to tell two apart on a screen. */
  protected shortHash(hash: string): string {
    return hash.slice(0, 12);
  }
}
