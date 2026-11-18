import { DecimalPipe, formatNumber } from '@angular/common';
import { Component, computed, ElementRef, inject, LOCALE_ID } from '@angular/core';
import type {
  DhlUploadDto,
  GetDhlUploadsParams,
  PaginatedListOfDhlUploadDto,
} from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { problemMessage } from '@core/interceptors/error/http-utils';
import { NavigationStore } from '@core/state';
import { InfiniteScroll, TableState, TableStateDirective, ViewportFit } from '@core/ui';
import { EmptyState, InfiniteScrollFooter, LoadError } from '@shared/ui';
import { Card } from 'primeng/card';
import { TableModule } from 'primeng/table';
import { reportRange, uploadedAt } from './dhl-upload-text';

/** What became of an upload's rows, in the journal's order: the counts beside the file's rows. */
const COUNTS = ['tied', 'updated', 'waiting', 'dismissed', 'skipped', 'unreadable'] as const;

/**
 * "Yüklemeler" — every upload of DHL's report, newest first: when and by whom, the days the report covered (its title's,
 * else its rows' first and last ship day), the file, and what became of its rows. A table on a desk, a row of its own per
 * upload on a phone, as the parcels are.
 *
 * <p>Drawn only while its tab is open, so it reads the journal afresh each time; an upload made while it is open reads it
 * again through {@link reload}.</p>
 */
@Component({
  selector: 'app-dhl-upload-journal',
  imports: [
    Card,
    DecimalPipe,
    EmptyState,
    InfiniteScroll,
    InfiniteScrollFooter,
    LoadError,
    TableModule,
    TableStateDirective,
    ViewportFit,
  ],
  providers: [TableState],
  templateUrl: './dhl-upload-journal.html',
  host: { class: 'block' },
})
export class DhlUploadJournal {
  /** The end of what the journal draws: the desk table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly api = inject(OrderTrackingService);
  private readonly locale = inject(LOCALE_ID);
  protected readonly nav = inject(NavigationStore);
  protected readonly t = injectT();
  protected readonly uploads = inject(TableState<DhlUploadDto, PaginatedListOfDhlUploadDto>);

  constructor() {
    this.uploads
      .withInfiniteScroll(() => this.nav.isMobile())
      .withPageSize(25)
      .connectSource({
        params: (_, page): GetDhlUploadsParams => ({ ...page }),
        // Suppressed: the journal draws its own failure, with a retry.
        fetch: (params) => this.api.getDhlUploads(params, suppressErrors()),
      });
  }

  /** The journal from its first page — after an upload made while it is open. */
  reload(): void {
    this.uploads.reload();
  }

  protected readonly counts = COUNTS;

  private number(value: number): string {
    return formatNumber(value, this.locale);
  }

  protected readonly rows = computed(() =>
    this.uploads.visibleItems().map((upload) => ({
      upload,
      at: uploadedAt(upload.uploadedAt, this.locale),
      range: reportRange(upload.rangeFrom, upload.rangeTo, this.locale) ?? '—',
      // The phone's one line of counts: the file's rows, then each count that is not nought.
      tally: [
        this.t('orderTracking.dhl.journal.rowsCount', { count: this.number(upload.rows) }),
        ...COUNTS.filter((key) => upload[key] > 0).map(
          (key) => `${this.t(`orderTracking.dhl.journal.${key}`)} ${this.number(upload[key])}`,
        ),
      ].join(' · '),
    })),
  );

  protected readonly failure = computed(() =>
    this.uploads.viewFailed()
      ? problemMessage(this.uploads.error(), this.t('orderTracking.dhl.journal.loadFailed'))
      : null,
  );
}
