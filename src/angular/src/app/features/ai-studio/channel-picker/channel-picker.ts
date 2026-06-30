import { Component, input, model } from '@angular/core';
import { AiStudioChannel, AiStudioChannelDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';

/**
 * Presentational publishing-channel selector: answers "where will you use this image?" — the single output-shape
 * choice. Each tile shows a proportional aspect preview, the aspect label, and the exact per-variation credit
 * cost (read from the backend channel catalog, so the cost shown never drifts from the charge). The catalog DTO
 * also carries the quality tier, available for a Social/Premium badge — not surfaced in the tile yet.
 * The selected channel is a two-way `model`; the host owns the data.
 */
@Component({
  selector: 'app-channel-picker',
  templateUrl: './channel-picker.html',
})
export class ChannelPicker {
  readonly channels = input.required<AiStudioChannelDto[]>();
  readonly selected = model<AiStudioChannel | null>(null);
  protected readonly t = injectT();

  protected select(channel: AiStudioChannelDto): void {
    this.selected.set(channel.channel);
  }

  /** Simplified aspect ratio label, e.g. 1080×1350 → "4:5". */
  protected aspectLabel(channel: AiStudioChannelDto): string {
    const divisor = this.gcd(channel.width, channel.height);
    return `${channel.width / divisor}:${channel.height / divisor}`;
  }

  /** Width (px) of the proportional preview box, normalized to a 32px-tall frame and clamped for layout. */
  protected previewWidth(channel: AiStudioChannelDto): number {
    const width = Math.round(32 * (channel.width / channel.height));
    return Math.min(44, Math.max(12, width));
  }

  protected wrapperClass(channel: AiStudioChannelDto): string {
    const base =
      'w-full bg-transparent p-0 text-left rounded-xl cursor-pointer transition-all focus:outline-none focus-visible:ring-2 focus-visible:ring-primary-400';
    return this.selected() === channel.channel
      ? `${base} ring-2 ring-primary-500 bg-primary-50`
      : `${base} ring-1 ring-surface-200 hover:ring-primary-300`;
  }

  private gcd(a: number, b: number): number {
    return b === 0 ? a : this.gcd(b, a % b);
  }
}
