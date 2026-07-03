import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { AiStudioScenesClient, SceneFamilyDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { PageHeader } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { FileUpload, FileUploadHandlerEvent, FileUploadModule } from 'primeng/fileupload';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { TagModule } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { TooltipModule } from 'primeng/tooltip';
import { finalize } from 'rxjs';

/**
 * SuperAdmin scene tile catalog management (/platform/ai-studio-scenes): the operational side of the
 * AI Studio scene catalog — upload/replace/remove tile thumbnails and (de)activate tiles. The creative
 * content (scene sentence, prop/palette pools) is deliberately NOT editable here: it is authored in the
 * seeder and localized via AppTranslations, so a UI edit would only touch the DB fallback and silently
 * drift from the translations.
 */
@Component({
  selector: 'app-ai-studio-scenes',
  templateUrl: './ai-studio-scenes.html',
  imports: [
    FormsModule,
    PageHeader,
    ButtonModule,
    FileUploadModule,
    MessageModule,
    SkeletonModule,
    TagModule,
    ToggleSwitch,
    TooltipModule,
  ],
})
export class AiStudioScenes {
  private readonly api = inject(AiStudioScenesClient);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  /** Full catalog including deactivated tiles — the admin manages all of them. */
  readonly scenesResource = rxResource({ stream: () => this.api.getScenes(false) });

  /** Tile with an in-flight call (upload/toggle) — drives its spinner and disables its controls. */
  readonly busyId = signal<number | null>(null);
  /** Any tile busy at all — every OTHER tile's controls disable too (one mutation in flight at a time). */
  readonly busy = computed(() => this.busyId() !== null);

  /** Each tile owns its own `p-fileupload` (basic mode, auto + customUpload) — no shared hidden input or
   * staging field needed; the picker is per-tile like any other PrimeNG form control. */
  onFileUpload(event: FileUploadHandlerEvent, scene: SceneFamilyDto, fileUpload: FileUpload): void {
    const file = event.files[0];
    if (!file) return;

    this.busyId.set(scene.id);
    this.api
      .uploadSceneThumbnail(scene.id, { data: file, fileName: file.name })
      .pipe(finalize(() => this.busyId.set(null)))
      .subscribe({
        // Errors are toasted by the global interceptor; nothing to roll back on this path.
        next: (thumbnailUrl) => {
          fileUpload.clear(); // reset the widget so it's ready for the next pick, even on "replace"
          this.toast.success(this.t('aiStudioScenes.thumbnailUploaded', { name: scene.displayName }));
          this.patchScene(scene.id, { thumbnailUrl });
        },
      });
  }

  removeThumbnail(scene: SceneFamilyDto): void {
    this.confirm.confirmRemove(() => this.api.removeSceneThumbnail(scene.id), {
      header: this.t('aiStudioScenes.removeThumbnailHeader'),
      message: this.t('aiStudioScenes.removeThumbnailMessage', { name: scene.displayName }),
      successMessage: this.t('aiStudioScenes.thumbnailRemoved', { name: scene.displayName }),
      onSuccess: () => this.patchScene(scene.id, { thumbnailUrl: null }),
    });
  }

  /** ToggleSwitch is one-way bound (never mutates the DTO itself) — the local write happens only once the
   * server confirms it, and is reverted on failure (mirrors tenant-settings.ts's public-products toggle). */
  toggleActive(scene: SceneFamilyDto, isActive: boolean): void {
    this.busyId.set(scene.id);
    this.api
      .setSceneActive(scene.id, { isActive })
      .pipe(finalize(() => this.busyId.set(null)))
      .subscribe({
        next: () => {
          this.toast.success(
            this.t(isActive ? 'aiStudioScenes.activated' : 'aiStudioScenes.deactivated', {
              name: scene.displayName,
            }),
          );
          this.patchScene(scene.id, { isActive });
        },
        error: () => this.patchScene(scene.id, { isActive: !isActive }),
      });
  }

  /** Patches one tile in the resource's local list from an endpoint's own response — no round-trip
   * through a full catalog reload just to reflect a single field this call already told us. */
  private patchScene(id: number, changes: Partial<SceneFamilyDto>): void {
    this.scenesResource.update((scenes) => scenes?.map((s) => (s.id === id ? { ...s, ...changes } : s)));
  }
}
