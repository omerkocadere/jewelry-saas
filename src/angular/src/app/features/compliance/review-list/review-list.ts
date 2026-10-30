import { DatePipe } from '@angular/common';
import { Component, computed, ElementRef, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { ComplianceService } from '@core/api/compliance/compliance.service';
import type {
  FreezeListMatchKind,
  FreezeListMatchListItemDto,
  FreezeListMatchStatus,
  FreezeListSection,
  GetFreezeListMatchesParams,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { suppressErrors } from '@core/interceptors';
import { NavigationStore } from '@core/state';
import {
  InfiniteScroll,
  runBusy,
  TableState,
  TableStateDirective,
  ToastHelper,
  ViewportFit,
} from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, InfiniteScrollFooter, LoadError, PageHeader } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import {
  KIND_LABEL,
  SECTION_LABEL,
  STATUS_LABEL,
  STATUS_SEVERITY,
} from '@shared/compliance/compliance-labels';

type ReviewView = 'Pending' | 'All';

/**
 * The owner's reviews: cards that matched MASAK's freeze list, the ones waiting first. TenantAdmin only — the
 * route sits behind `adminGuard`, and the server refuses everyone else.
 *
 * <p>Cards on a phone, a table on a desk, as the customer list is. The tab is the list's own and not a
 * filter, so it is read in `params` rather than kept in a criteria model: a tap asks at once.</p>
 */
@Component({
  selector: 'app-review-list',
  imports: [
    ButtonDirective,
    Card,
    DatePipe,
    EmptyState,
    FormsModule,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    Message,
    PageHeader,
    RouterLink,
    SelectButton,
    TableModule,
    TableStateDirective,
    Tag,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './review-list.html',
  host: { class: 'block' },
})
export class ReviewList {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  private readonly api = inject(ComplianceService);
  private readonly router = inject(Router);
  private readonly toast = inject(ToastHelper);
  protected readonly nav = inject(NavigationStore);
  protected readonly table = inject(TableState<FreezeListMatchListItemDto>);
  protected readonly t = injectT();

  // Methods over the label tables: a `p-table` row is untyped in its template, and a method asks for the enum.
  protected kindText = (kind: FreezeListMatchKind): string => this.t(KIND_LABEL[kind]);
  protected sectionText = (section: FreezeListSection): string => this.t(SECTION_LABEL[section]);
  protected statusText = (status: FreezeListMatchStatus): string => this.t(STATUS_LABEL[status]);
  protected statusSeverity = (status: FreezeListMatchStatus) => STATUS_SEVERITY[status];

  protected readonly view = signal<ReviewView>('Pending');

  protected readonly viewOptions = computed(() => [
    { label: this.t('compliance.status.Pending'), value: 'Pending' satisfies ReviewView },
    { label: this.t('compliance.all'), value: 'All' satisfies ReviewView },
  ]);

  // Suppressed: a failure is drawn on the page — its own retry, or the list's error when both failed (a session the
  // server refuses is refused the two at once) — so the toast would say it twice.
  protected readonly stateResource = rxResource({
    stream: () => this.api.getFreezeListState(suppressErrors()),
  });
  protected readonly state = valueOr(this.stateResource, null);
  protected readonly refreshing = signal(false);

  /** The server's own sentence when it has one — a refused session is told why it may not read this. */
  protected readonly loadError = computed(() =>
    problemMessage(this.table.error(), this.t('compliance.loadError')),
  );

  /** What the current viewport renders: one page, or everything scrolled so far. */
  protected readonly rows = this.table.visibleItems;
  protected readonly isEmpty = this.table.isEmpty;

  constructor() {
    this.table
      .withInfiniteScroll(() => this.nav.isMobile())
      .connectSource({
        params: (_, page): GetFreezeListMatchesParams => ({
          ...page,
          // "All" asks for no status: the server lists the waiting ones first either way.
          Status: this.view() === 'Pending' ? 'Pending' : undefined,
        }),
        fetch: (params) => this.api.getFreezeListMatches(params, suppressErrors()),
      });
  }

  protected open(id: number): void {
    void this.router.navigate(['/admin/compliance', id]);
  }

  protected async refresh(): Promise<void> {
    await runBusy(this.refreshing, async () => {
      const state = await lastValueFrom(this.api.refreshFreezeList());
      this.stateResource.set(state);
      if (state.unavailable) this.toast.warn(this.t('compliance.refreshFailed'));
      else this.toast.success(this.t('compliance.listRefreshed'));
    });
  }
}
