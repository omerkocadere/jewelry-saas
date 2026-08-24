import { DecimalPipe } from '@angular/common';
import { HttpContext } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AiStudioStatsService } from '@core/api/ai-studio-stats/ai-studio-stats.service';
import type { AiStudioLikeStatRow, JewelryType, StatsDimension } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { EmptyState, PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';

/** The analytics lenses in display order — direction first (the most actionable view, user decision). */
const DIMENSIONS: StatsDimension[] = ['Direction', 'Channel', 'JewelryType'];

/** The filterable jewelry types, including 'Unknown' — the honest bucket for events logged before this
 * enum existed. 'Unknown' is never a user choice: the composer derives the type server-side, so it only
 * ever appears in historical data, which makes this list meaningful to analytics and nowhere else. */
const JEWELRY_TYPES: JewelryType[] = ['Ring', 'Necklace', 'Earring', 'Bracelet', 'Set', 'Unknown'];

/**
 * SuperAdmin like-rate analytics: which creative directions / channels / jewelry types actually earn
 * positive signals (favorite, link-to-product, download, paid 4K, edit, reproduce) relative to how often
 * they are produced. Reads the append-only asset event log via the stats endpoint. No lens is type-scoped
 * here (unlike the retired Pose lens), so the jewelry-type filter is a free, always-optional "all types" toggle.
 */
@Component({
  selector: 'app-ai-studio-stats',
  imports: [
    DecimalPipe,
    FormsModule,
    EmptyState,
    PageHeader,
    ButtonModule,
    Message,
    SelectButton,
    Skeleton,
    TableModule,
    Tag,
    Tooltip,
  ],
  templateUrl: './ai-studio-stats.html',
})
export class AiStudioStats {
  private readonly client = inject(AiStudioStatsService);
  protected readonly t = injectT();

  protected readonly dimension = signal<StatsDimension>('Direction');

  /** Type filter: null = "all types". No lens forces a value (unlike the retired Pose lens). */
  protected readonly jewelryType = signal<JewelryType | null>(null);

  protected readonly dimensionOptions = computed(() =>
    DIMENSIONS.map((value) => ({ label: this.t('platform.aiStats.dimension.' + value), value })),
  );

  protected readonly jewelryTypeOptions = computed(() => {
    const typeOptions = JEWELRY_TYPES.map((value) => ({
      label: this.t('aiStudio.jewelryType.' + value) as string,
      value: value as JewelryType | null,
    }));
    return [
      { label: this.t('platform.aiStats.allTypes'), value: null as JewelryType | null },
      ...typeOptions,
    ];
  });

  // Toast suppressed: the template surfaces a failure inline off `error()`, and without this the same
  // failure would hit the user twice — once as a global toast, once as the inline message.
  private readonly statsResource = rxResource({
    params: () => ({ dimension: this.dimension(), jewelryType: this.jewelryType() }),
    stream: ({ params }) =>
      this.client.getAiStudioLikeStats(
        {
          dimension: params.dimension,
          jewelryType: params.jewelryType ?? undefined,
        },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  protected readonly rows = computed<AiStudioLikeStatRow[]>(() =>
    this.statsResource.hasValue() ? this.statsResource.value() : [],
  );
  protected readonly loading = computed(() => this.statsResource.isLoading());
  protected readonly error = computed(() => this.statsResource.error() != null);

  protected reload(): void {
    this.statsResource.reload();
  }
}
