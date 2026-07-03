import { Component, input, model } from '@angular/core';
import { AiStudioChannel, AiStudioChannelDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';

/**
 * Presentational publishing-channel selector: answers "where will you use this image?" — the single output-shape
 * choice. Each tile shows the channel name, its aspect label, and the exact per-image credit cost (read from the
 * backend channel catalog, so the cost shown never drifts from the charge). The catalog DTO also carries the
 * quality tier, available for a Social/Premium badge — not surfaced in the tile yet.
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

  private gcd(a: number, b: number): number {
    return b === 0 ? a : this.gcd(b, a % b);
  }
}
