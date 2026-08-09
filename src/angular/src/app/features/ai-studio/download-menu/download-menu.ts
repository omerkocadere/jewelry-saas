import { Component, computed, inject, signal, viewChild } from '@angular/core';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import type { AiStudioExportFormat } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FileDownloadHelper } from '@core/ui';
import { MenuItem } from 'primeng/api';
import { Menu } from 'primeng/menu';
import { lastValueFrom } from 'rxjs';

const EXPORT_FORMATS: readonly AiStudioExportFormat[] = [
  'Original',
  'Web2048',
  'Web1024',
  'Social1080',
  'Preview512',
  'Thumbnail256',
];

/** "Download as…" popup shared by the AI Studio create page and its library — feature-scoped (injects
 *  {@link AiStudioService} directly, not generic), so it lives here rather than in the app-wide `shared/ui`
 *  tier. No visible trigger of its own — callers wire their own button to {@link open}. One instance serves
 *  a whole page, never one per row (the library grid is an unbounded infinite-scroll list). */
@Component({
  selector: 'app-download-menu',
  imports: [Menu],
  templateUrl: './download-menu.html',
  // p-menu renders nothing while closed and portals its popup to <body> when open — but the host tag itself
  // still sits in the caller's flex-gap row. display:none removes it from layout so it can't eat a gap slot.
  styles: ':host { display: none; }',
})
export class DownloadMenu {
  private readonly client = inject(AiStudioService);
  private readonly fileDownload = inject(FileDownloadHelper);
  protected readonly t = injectT();

  private readonly menu = viewChild.required<Menu>('menu');

  /** Set by {@link open} at click time — one instance serves every row, so this can't be an `@Input`. */
  private readonly activeAssetId = signal<number | null>(null);

  /** Filename stem for the active asset — defaults to the id alone; callers with richer identifiers
   *  (e.g. the library's job/variation pair) pass one in via {@link open}. */
  private readonly activeFilenameStem = signal('');

  protected readonly items = computed<MenuItem[]>(() =>
    EXPORT_FORMATS.map((format) => ({
      label: this.t('aiStudio.format.' + format),
      icon: 'pi pi-download',
      command: () => this.download(format),
    })),
  );

  /** Callers wire their trigger's click to this: `downloadMenu().open($event, asset.id)`, or pass a
   *  `filenameStem` when their DTO has a more descriptive identifier (e.g. `ai-studio-{jobId}-v{variationNumber}`). */
  open(event: Event, assetId: number, filenameStem?: string): void {
    this.activeAssetId.set(assetId);
    this.activeFilenameStem.set(filenameStem ?? `ai-studio-${assetId}`);
    this.menu().toggle(event);
  }

  /** Both fields are read up front, before anything awaits — one instance serves every row, so a second
   *  row's click mid-download overwrites them, and a later read would download one asset under another's
   *  name. Everything past this point is a function of the two locals. */
  private async download(format: AiStudioExportFormat): Promise<void> {
    const assetId = this.activeAssetId();
    const stem = this.activeFilenameStem();
    if (assetId == null) return;

    try {
      const blob = await lastValueFrom(this.client.downloadAsset(assetId, { format }));
      this.fileDownload.saveAs(blob, `${stem}-${format}.webp`);
    } catch {
      // Toasted by the global interceptor.
    }
  }
}
