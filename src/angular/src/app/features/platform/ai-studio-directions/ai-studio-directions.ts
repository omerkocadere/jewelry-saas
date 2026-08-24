import { HttpContext } from '@angular/common/http';
import { Component, computed, ElementRef, inject, viewChild } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AiStudioDirectionsService } from '@core/api/ai-studio-directions/ai-studio-directions.service';
import type { DirectionDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { SUPPRESS_ERRORS } from '@core/interceptors';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { createBusyTracker } from '@shared/utils/busy-tracker';
import { ButtonModule } from 'primeng/button';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { TagModule } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { Tooltip } from 'primeng/tooltip';
import { lastValueFrom } from 'rxjs';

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
    ButtonModule,
    EmptyState,
    FormsModule,
    LoadError,
    MessageModule,
    PageHeader,
    SkeletonModule,
    TagModule,
    ToggleSwitch,
    Tooltip,
  ],
})
export class AiStudioDirections {
  private readonly api = inject(AiStudioDirectionsService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  /**
   * Full catalog including deactivated directions — the admin manages all of them.
   *
   * The toast is suppressed because the template surfaces a failure inline off `error()`; without it
   * the same failure hits the user twice. Same call, same reason, as the storefront-side
   * `ai-studio-direction-catalog`.
   */
  readonly directionsResource = rxResource({
    stream: () =>
      this.api.getDirections(
        { activeOnly: false },
        { context: new HttpContext().set(SUPPRESS_ERRORS, 'all') },
      ),
  });

  // `hasValue()` and never a bare `value()`: reading the value of an errored resource THROWS
  // (ResourceValueError), and this is read while the template renders — see the same guard on the
  // storefront-side catalog in `ai-studio-direction-catalog.ts`.
  protected readonly directions = computed(() =>
    this.directionsResource.hasValue()
      ? [...this.directionsResource.value()].sort((a, b) => a.sortOrder - b.sortOrder)
      : [],
  );

  /** Placeholder cards for the first load. A field, not an array literal in the template — that
   *  allocated a fresh array on every change detection just to be thrown away. */
  protected readonly skeletons = Array.from({ length: 8 });

  /** Direction key with an in-flight call (upload/toggle) — drives its spinner and disables its controls. */
  private readonly busyTracker = createBusyTracker<string>();
  readonly busyKey = this.busyTracker.busyId;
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

  protected async onThumbnailChange(event: Event): Promise<void> {
    const inputEl = event.target as HTMLInputElement;
    const file = inputEl.files?.[0];
    inputEl.value = ''; // allow re-picking the same file (e.g. replace with an edited version)
    const key = this.pendingKey;
    this.pendingKey = null;
    if (!file || !key) return;

    await this.busyTracker.run(key, async () => {
      try {
        const thumbnailUrl = await lastValueFrom(this.api.uploadDirectionThumbnail(key, { file }));
        this.toast.success(this.t('aiStudioDirections.thumbnailUploaded', { key }));
        this.patchDirection(key, { thumbnailUrl });
      } catch {
        // Toasted by the global interceptor; nothing to roll back on this path.
      }
    });
  }

  protected removeThumbnail(direction: DirectionDto): void {
    this.confirm.confirmRemove(() => this.api.removeDirectionThumbnail(direction.key), {
      header: this.t('aiStudioDirections.removeThumbnailHeader'),
      message: this.t('aiStudioDirections.removeThumbnailMessage', { name: direction.displayName }),
      successMessage: this.t('aiStudioDirections.thumbnailRemoved', {
        name: direction.displayName,
      }),
      onSuccess: () => this.patchDirection(direction.key, { thumbnailUrl: null }),
    });
  }

  /**
   * The switch is one-way bound to the DTO, so **the DTO has to move for the control to follow** —
   * and it has to move on the way in, not only on the way out.
   *
   * Writing only after the server confirms looks like the safe order, but it silently breaks the
   * failure path: the DTO still holds the old value while the control is already flipped, so
   * writing the old value back changes no boolean, `ngModel` never calls `writeValue`, and the
   * switch keeps showing the state the server just refused. Applying first makes both writes real.
   */
  protected toggleActive(direction: DirectionDto, isActive: boolean): Promise<void> {
    return this.busyTracker.run(direction.key, async () => {
      this.patchDirection(direction.key, { isActive });

      try {
        await lastValueFrom(this.api.setDirectionActive(direction.key, { isActive }));
        this.toast.success(
          this.t(isActive ? 'aiStudioDirections.activated' : 'aiStudioDirections.deactivated', {
            name: direction.displayName,
          }),
        );
      } catch {
        // Toasted by the global interceptor; the switch snapping back carries the rest.
        this.patchDirection(direction.key, { isActive: !isActive });
      }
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
