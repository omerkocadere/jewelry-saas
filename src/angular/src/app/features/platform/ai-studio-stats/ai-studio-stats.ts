import { DecimalPipe } from '@angular/common';
import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import {
  AiStudioLikeStatRow,
  AiStudioStatsClient,
  JewelryType,
  StatsDimension,
} from '@core/api/api-client';
import { JEWELRY_TYPES } from '@core/constants';
import { injectT } from '@core/i18n';
import { PageHeader } from '@shared/ui/page-header/page-header';
import { ButtonModule } from 'primeng/button';
import { Message } from 'primeng/message';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';

/** The analytics lenses in display order — scene first (the most actionable view, user decision). */
const DIMENSIONS: StatsDimension[] = [
  'Scene',
  'Placement',
  'Role',
  'Props',
  'Palette',
  'Lighting',
  'Channel',
  'JewelryType',
];

/** The shared composer type list plus 'Unknown' — the honest bucket for events logged before this enum
 * existed (never a user choice, only ever seen in historical data), relevant here but not in the composer. */
const STATS_JEWELRY_TYPES: JewelryType[] = [...JEWELRY_TYPES, 'Unknown'];

/**
 * SuperAdmin like-rate analytics: which scenes / poses / cards actually earn positive signals (favorite,
 * link-to-product, download, paid 4K, edit, reproduce) relative to how often they are produced. Reads the
 * append-only asset event log via the stats endpoint. The Pose lens is type-scoped by nature (a ring pose
 * and a necklace pose never compare), so switching to it forces a jewelry-type filter (default: Ring).
 */
@Component({
  selector: 'app-ai-studio-stats',
  imports: [
    DecimalPipe,
    FormsModule,
    PageHeader,
    ButtonModule,
    Message,
    SelectButton,
    Skeleton,
    TableModule,
    Tag,
    TooltipModule,
  ],
  templateUrl: './ai-studio-stats.html',
})
export class AiStudioStats {
  private readonly client = inject(AiStudioStatsClient);
  protected readonly t = injectT();

  protected readonly dimension = signal<StatsDimension>('Scene');

  /** Type filter: null = "all types". The Pose lens requires one, so entering it defaults to Ring;
   * `linkedSignal` re-derives on lens change while staying user-overridable within the lens. */
  protected readonly jewelryType = linkedSignal<JewelryType | null>(() =>
    this.dimension() === 'Placement' ? 'Ring' : null,
  );

  protected readonly dimensionOptions = computed(() =>
    DIMENSIONS.map((value) => ({ label: this.t('platform.aiStats.dimension.' + value), value })),
  );

  protected readonly jewelryTypeOptions = computed(() => {
    const typeOptions = STATS_JEWELRY_TYPES.map((value) => ({
      label: this.t('aiStudio.jewelryType.' + value) as string,
      value: value as JewelryType | null,
    }));
    // "All" is only offered outside the Pose lens (poses of different types never compare).
    if (this.dimension() === 'Placement') return typeOptions;
    return [{ label: this.t('platform.aiStats.allTypes'), value: null as JewelryType | null }, ...typeOptions];
  });

  private readonly statsResource = rxResource({
    params: () => ({ dimension: this.dimension(), jewelryType: this.jewelryType() }),
    stream: ({ params }) =>
      this.client.getAiStudioLikeStats(params.dimension, params.jewelryType ?? undefined),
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
