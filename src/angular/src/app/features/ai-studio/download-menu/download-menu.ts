import { Component, computed, DestroyRef, inject, signal, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AiStudioClient, AiStudioExportFormat } from '@core/api/api-client';
import { CoreContext } from '@core/context/core.context';
import { injectT } from '@core/i18n';
import { MenuItem } from 'primeng/api';
import { Menu } from 'primeng/menu';

const EXPORT_FORMATS: readonly AiStudioExportFormat[] = [
  'Original',
  'Web2048',
  'Web1024',
  'Social1080',
  'Preview512',
  'Thumbnail256',
];

/** "Download as…" popup shared by the AI Studio create page and its library — feature-scoped (injects
 *  {@link AiStudioClient} directly, not generic), so it lives here rather than in the app-wide `shared/ui`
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
  private readonly client = inject(AiStudioClient);
  private readonly core = inject(CoreContext);
  private readonly destroyRef = inject(DestroyRef);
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

  private download(format: AiStudioExportFormat): void {
    const assetId = this.activeAssetId();
    if (assetId == null) return; // open() always sets this first

    this.client
      .downloadAsset(assetId, format)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (file) => this.core.fileDownload.saveAs(file.data, `${this.activeFilenameStem()}-${format}.webp`),
      });
  }
}
