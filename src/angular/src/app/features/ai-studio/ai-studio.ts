import { DecimalPipe } from '@angular/common';
import { Component, computed, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AiStudioChannel, AiStudioShotType, SeasonalTheme } from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { injectT } from '@core/i18n';
import {
  compressImageToWebp,
  IMAGE_MAX_FILE_SIZE,
  IMAGE_VALID_TYPES,
} from '@core/utils/image-compression';
import { PageHeader } from '@shared/ui/page-header/page-header';
import { ButtonModule } from 'primeng/button';
import { Card } from 'primeng/card';
import { FileSelectEvent, FileUploadModule } from 'primeng/fileupload';
import { ImageModule } from 'primeng/image';
import { Message } from 'primeng/message';
import { ProgressBar } from 'primeng/progressbar';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { Skeleton } from 'primeng/skeleton';
import { Textarea } from 'primeng/textarea';
import { AiStudioStore } from './ai-studio.store';
import { ChannelPicker } from './channel-picker/channel-picker';
import { PresetPicker } from './preset-picker/preset-picker';

/** The two creation experiences. One-click trades control for speed; advanced exposes every lever. */
type CreateMode = 'oneClick' | 'advanced';

/** One-click always produces a full, balanced listing set; the composer spreads these across distinct roles. */
const ONE_CLICK_VARIATIONS = 4;
const VARIATION_OPTIONS = [1, 2, 3, 4];
const SHOT_TYPES: AiStudioShotType[] = ['Auto', 'Hero', 'FlatLay', 'Macro', 'Floating'];
const SEASONAL_THEMES: SeasonalTheme[] = [
  'GeneralGift',
  'Religious',
  'Bridal',
  'Winter',
  'Valentines',
  'MothersDay',
  'Autumn',
];

/**
 * AI Studio "create & view" page. Two modes:
 *  • One-click — upload + pick a channel; the system auto-selects a fitting style and renders a balanced 4-up set.
 *  • Advanced — full control: style, variation count, camera framing, free-text direction, seasonal occasion.
 * Both share one create call; the mode only decides which inputs the user fills. Library, exports and
 * product-linking live in the library page (S4).
 */
@Component({
  selector: 'app-ai-studio',
  imports: [
    RouterLink,
    FormsModule,
    DecimalPipe,
    PageHeader,
    ButtonModule,
    Card,
    FileUploadModule,
    ImageModule,
    Message,
    ProgressBar,
    Select,
    SelectButton,
    Skeleton,
    Textarea,
    ChannelPicker,
    PresetPicker,
  ],
  providers: [AiStudioStore],
  templateUrl: './ai-studio.html',
})
export class AiStudio {
  protected readonly store = inject(AiStudioStore);
  private readonly core = inject(CoreContext);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  protected readonly variationOptions = VARIATION_OPTIONS;

  /**
   * Recipe-reuse: set when the user arrives from the library's "use this style" action. Carries the source asset
   * id whose recipe is reproduced on a freshly uploaded product. Bound from the `?recipeFrom=` query param via
   * withComponentInputBinding, so it survives a page refresh.
   */
  readonly recipeFrom = input<string>();

  // ─── User inputs ──────────────────────────────────────────────────────────
  protected readonly mode = signal<CreateMode>('oneClick');
  protected readonly selectedFile = signal<File | null>(null);
  protected readonly previewUrl = signal<string | null>(null);
  protected readonly channel = signal<AiStudioChannel | null>(null);
  protected readonly presetId = signal<number | null>(null);
  protected readonly variationCount = signal(1);
  protected readonly shotType = signal<AiStudioShotType>('Auto');
  protected readonly userDirection = signal('');
  protected readonly seasonalTheme = signal<SeasonalTheme>('GeneralGift');
  /** True while the selected file is being compressed to WebP — blocks generate and drives a spinner. */
  protected readonly processing = signal(false);

  // ─── i18n-reactive option lists (recompute on language change) ──────────────
  protected readonly modeOptions = computed(() => [
    { label: this.t('aiStudio.mode.oneClick'), value: 'oneClick' },
    { label: this.t('aiStudio.mode.advanced'), value: 'advanced' },
  ]);
  protected readonly shotTypeOptions = computed(() =>
    SHOT_TYPES.map((value) => ({ label: this.t('aiStudio.shotType.' + value), value })),
  );
  protected readonly seasonalOptions = computed(() =>
    SEASONAL_THEMES.map((value) => ({ label: this.t('aiStudio.seasonal.' + value), value })),
  );

  // ─── Recipe-reuse derived state ─────────────────────────────────────────────
  /** Parsed source asset id (a positive integer) or null when not reproducing a style. */
  protected readonly recipeFromAssetId = computed(() => {
    const id = Number(this.recipeFrom());
    return Number.isInteger(id) && id > 0 ? id : null;
  });
  
  protected readonly isReproducing = computed(() => this.recipeFromAssetId() != null);
  /** Best-effort source thumbnail for the banner (passed via navigation state; absent after a hard refresh). */
  protected readonly recipeThumb = signal<string | null>(null);

  // ─── Derived state ──────────────────────────────────────────────────────────
  protected readonly isAdvanced = computed(() => this.mode() === 'advanced');

  /** The chosen channel's catalog definition (aspect/tier/cost), or null until a channel is picked. */
  protected readonly channelDef = computed(
    () => this.store.channels().find((c) => c.channel === this.channel()) ?? null,
  );

  /** One-click renders a fixed balanced set; advanced and recipe-reuse honor the user's count. */
  protected readonly effectiveCount = computed(() =>
    this.isAdvanced() || this.isReproducing() ? this.variationCount() : ONE_CLICK_VARIATIONS,
  );

  /** Total credits = variations × the channel's per-variation cost (Premium costs more). 0 until a channel is set. */
  protected readonly creditCost = computed(() => {
    const def = this.channelDef();
    return def ? this.effectiveCount() * def.creditCost : 0;
  });

  /** One-click auto-style: the first active preset that recommends the chosen channel, else the first preset. */
  protected readonly autoPreset = computed(() => {
    const presets = this.store.presets();
    const channel = this.channel();
    if (presets.length === 0 || channel == null) return null;
    return presets.find((p) => p.recommendedChannels.includes(channel)) ?? presets[0];
  });

  /** Advanced uses the explicitly picked style; one-click uses the auto-selected one. */
  protected readonly effectivePresetId = computed(() =>
    this.isAdvanced() ? this.presetId() : (this.autoPreset()?.id ?? null),
  );

  /** Seasonal occasion only applies to the "Campaign / Special Day" preset (the sole Seasonal-group style). */
  protected readonly showSeasonal = computed(
    () =>
      this.isAdvanced() &&
      this.store.presets().find((p) => p.id === this.effectivePresetId())?.group === 'Seasonal',
  );

  protected readonly hasEnoughCredits = computed(
    () => this.store.totalCredits() >= this.creditCost(),
  );

  protected readonly canGenerate = computed(
    () =>
      this.selectedFile() != null &&
      this.channel() != null &&
      // Recipe-reuse derives the preset from the source asset, so no preset selection is required there.
      (this.isReproducing() || this.effectivePresetId() != null) &&
      this.creditCost() > 0 &&
      this.hasEnoughCredits() &&
      !this.processing() &&
      !this.store.busy() &&
      // While a lost-poll state is shown, force "start over" rather than a re-submit (the prior render may
      // have succeeded server-side — a blind re-submit would double-charge).
      !this.store.pollLost(),
  );

  constructor() {
    // The source thumbnail rides along in navigation state (best-effort, for the banner). Reading it once at
    // construction is enough — the component is recreated on each navigation into the create page.
    this.recipeThumb.set((history.state?.['recipeThumb'] as string | undefined) ?? null);
    this.destroyRef.onDestroy(() => this.revokePreview());
  }

  protected async onFileSelect(event: FileSelectEvent): Promise<void> {
    const file = event.currentFiles?.[0];
    if (!file) return;

    // Validate the original before compression — reject oversized/wrong-format input immediately.
    if (file.size > IMAGE_MAX_FILE_SIZE) {
      this.core.msg.error(this.t('aiStudio.fileTooLarge'));
      return;
    }
    if (!IMAGE_VALID_TYPES.has(file.type)) {
      this.core.msg.error(this.t('aiStudio.invalidFormat'));
      return;
    }

    // Compress to WebP in the browser before upload. Falls back to the original if compression fails.
    this.processing.set(true);
    let compressed: File;
    try {
      compressed = await compressImageToWebp(file);
    } catch {
      compressed = file;
    } finally {
      this.processing.set(false);
    }

    this.revokePreview();
    this.selectedFile.set(compressed);
    this.previewUrl.set(URL.createObjectURL(compressed));
  }

  protected generate(): void {
    if (!this.canGenerate()) return;

    // Recipe-reuse: reproduce the source asset's style on the new product. The preset is derived server-side
    // (presetId is ignored) and the advanced levers (framing/direction/seasonal) don't apply.
    if (this.isReproducing()) {
      this.store
        .submit({
          file: this.selectedFile()!,
          presetId: 0,
          channel: this.channel()!,
          variationCount: this.effectiveCount(),
          sourceRecipeAssetId: this.recipeFromAssetId()!,
        })
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe();
      return;
    }

    const advanced = this.isAdvanced();
    const direction = this.userDirection().trim();
    // submit() owns the full lifecycle (busy flag + polling chain) — no wiring needed here.
    // Advanced-only levers are omitted in one-click so the composer uses its balanced defaults (Auto framing).
    this.store
      .submit({
        file: this.selectedFile()!,
        presetId: this.effectivePresetId()!,
        channel: this.channel()!,
        variationCount: this.effectiveCount(),
        shotType: advanced ? this.shotType() : undefined,
        userDirection: advanced && direction.length > 0 ? direction : undefined,
        seasonalTheme: advanced && this.showSeasonal() ? this.seasonalTheme() : undefined,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe();
  }

  /** Clears the finished job and the chosen source so the user can render another (keeps mode/channel/style). */
  protected startOver(): void {
    this.store.reset();
    this.revokePreview();
    this.selectedFile.set(null);
    this.previewUrl.set(null);
  }

  /** Exit recipe-reuse: drop the ?recipeFrom query param so the page returns to the normal create flow. */
  protected clearReproduce(): void {
    this.router.navigate(['/ai-studio']);
  }

  private revokePreview(): void {
    const url = this.previewUrl();
    if (url) URL.revokeObjectURL(url);
  }
}
