import { inject, Injectable } from '@angular/core';
import { AiStudioService } from '@core/api/ai-studio/ai-studio.service';
import { FileDownloadHelper } from '@core/ui';
import { lastValueFrom } from 'rxjs';

/**
 * Saves a rendered variation to the jeweler's machine. Feature-scoped (injects {@link AiStudioService}
 * directly), shared by the AI Studio create page and its library — two consumers of the same six lines, and
 * the one place the saved filename is decided.
 *
 * <p>This replaced a `<app-download-menu>` popup that offered six export sizes. One action now: the export is
 * always the full-resolution JPEG, because every place a jeweler sends it — Instagram, WhatsApp, a marketplace
 * listing, the print shop — resizes on its own, so a smaller choice could only ever cost them detail. The
 * rationale in full is on `DownloadAiStudioAssetQuery`.</p>
 */
@Injectable({ providedIn: 'root' })
export class AiStudioDownload {
  private readonly client = inject(AiStudioService);
  private readonly fileDownload = inject(FileDownloadHelper);

  /**
   * The saved file is branded plus the `AiStudioAssets` row id and nothing else, so a jeweler can hand a
   * downloaded image back and have it resolve to exactly one library row. The backend stamps the same name on
   * `Content-Disposition` for anyone hitting the URL directly.
   */
  async download(assetId: number): Promise<void> {
    try {
      const blob = await lastValueFrom(this.client.downloadAsset(assetId));
      this.fileDownload.saveAs(blob, `kuyumsmart-ai-${assetId}.jpg`);
    } catch {
      // Toasted by the global interceptor.
    }
  }
}
