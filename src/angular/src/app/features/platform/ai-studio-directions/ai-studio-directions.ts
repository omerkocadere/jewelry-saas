import { Component, computed, ElementRef, inject, signal, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AiStudioDirectionsClient, DirectionDto } from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { injectT } from '@core/i18n';
import { PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { TagModule } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { TooltipModule } from 'primeng/tooltip';
import { finalize } from 'rxjs';

/**
 * SuperAdmin creative-direction catalog management (/platform/ai-studio-directions): the operational side
 * of the 8 AI Studio creative directions — upload/replace/remove thumbnails and (de)activate a direction.
 * The creative content (`directionSentence`/`avoid`) is deliberately NOT editable here: it is seeder-authored
 * and localized via AppTranslations, mirroring how the retired scene catalog kept its prompt content out of
 * the admin UI (so a UI edit can't silently drift from the translations).
 *
 * One hidden native file input is shared across every tile (there are only 8, all in one small grid) rather
 * than one `p-fileupload` per card — `pendingKey` remembers which tile is being uploaded to between the click
 * and the native picker's `change` event.
 */
@Component({
  selector: 'app-ai-studio-directions',
  templateUrl: './ai-studio-directions.html',
  imports: [
    FormsModule,
    PageHeader,
    ButtonModule,
    MessageModule,
    SkeletonModule,
    TagModule,
    ToggleSwitch,
    TooltipModule,
  ],
})
export class AiStudioDirections {
  private readonly api = inject(AiStudioDirectionsClient);
  private readonly core = inject(CoreContext);
  protected readonly t = injectT();

  /** Full catalog including deactivated directions — the admin manages all of them. */
  readonly directionsResource = rxResource({ stream: () => this.api.getDirections(false) });

  protected readonly directions = computed(() =>
    [...(this.directionsResource.value() ?? [])].sort((a, b) => a.sortOrder - b.sortOrder),
  );

  /** Direction key with an in-flight call (upload/toggle) — drives its spinner and disables its controls. */
  readonly busyKey = signal<string | null>(null);
  /** Any direction busy at all — every OTHER tile's controls disable too (one mutation in flight at a time). */
  readonly busy = computed(() => this.busyKey() !== null);

  // ── Shared hidden file input ────────────────────────────────────────────
  private readonly fileInput = viewChild.required<ElementRef<HTMLInputElement>>('thumbnailInput');
  /** The direction the next `change` event on the shared input belongs to. */
  private pendingKey: string | null = null;

  protected pickThumbnail(direction: DirectionDto): void {
    this.pendingKey = direction.key;
    this.fileInput().nativeElement.click();
  }

  protected onThumbnailChange(event: Event): void {
    const inputEl = event.target as HTMLInputElement;
    const file = inputEl.files?.[0];
    inputEl.value = ''; // allow re-picking the same file (e.g. replace with an edited version)
    const key = this.pendingKey;
    this.pendingKey = null;
    if (!file || !key) return;

    this.busyKey.set(key);
    this.api
      .uploadDirectionThumbnail(key, { data: file, fileName: file.name })
      .pipe(finalize(() => this.busyKey.set(null)))
      .subscribe({
        // Errors are toasted by the global interceptor; nothing to roll back on this path.
        next: (thumbnailUrl) => {
          this.core.msg.success(this.t('aiStudioDirections.thumbnailUploaded', { key }));
          this.patchDirection(key, { thumbnailUrl });
        },
      });
  }

  protected removeThumbnail(direction: DirectionDto): void {
    this.core.confirm.confirmRemove(() => this.api.removeDirectionThumbnail(direction.key), {
      header: this.t('aiStudioDirections.removeThumbnailHeader'),
      message: this.t('aiStudioDirections.removeThumbnailMessage', { name: direction.displayName }),
      successMessage: this.t('aiStudioDirections.thumbnailRemoved', { name: direction.displayName }),
      onSuccess: () => this.patchDirection(direction.key, { thumbnailUrl: null }),
    });
  }

  /** ToggleSwitch is one-way bound (never mutates the DTO itself) — the local write happens only once the
   * server confirms it, and is reverted on failure (mirrors the retired scenes-admin's toggle). */
  protected toggleActive(direction: DirectionDto, isActive: boolean): void {
    this.busyKey.set(direction.key);
    this.api
      .setDirectionActive(direction.key, { isActive })
      .pipe(finalize(() => this.busyKey.set(null)))
      .subscribe({
        next: () => {
          this.core.msg.success(
            this.t(isActive ? 'aiStudioDirections.activated' : 'aiStudioDirections.deactivated', {
              name: direction.displayName,
            }),
          );
          this.patchDirection(direction.key, { isActive });
        },
        error: () => this.patchDirection(direction.key, { isActive: !isActive }),
      });
  }

  /** Patches one direction in the resource's local list from an endpoint's own response — no round-trip
   * through a full catalog reload just to reflect a single field this call already told us. */
  private patchDirection(key: string, changes: Partial<DirectionDto>): void {
    this.directionsResource.update((directions) =>
      directions?.map((d) => (d.key === key ? { ...d, ...changes } : d)),
    );
  }
}
