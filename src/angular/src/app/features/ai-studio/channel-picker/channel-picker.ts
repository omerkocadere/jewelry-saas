import { Component, input, model } from '@angular/core';
import type { AiStudioChannel, AiStudioChannelDto } from '@core/api/models';
import { injectT } from '@core/i18n';

/** Longest edge (px) of the proportional frame glyph on each tile. */
const GLYPH_MAX = 22;

/**
 * Presentational publishing-channel selector: answers "where will you use this image?" — the single output-shape
 * choice. Each tile shows a proportional frame glyph (the true output shape), the channel name, its aspect label,
 * and the exact per-image credit cost (read from the backend channel catalog, so the cost shown never drifts from
 * the charge). Every channel costs the same flat credit and renders the same 2K master, so the tile differs only
 * by shape — there is no quality badge to show. The host passes the whole catalog: every channel in it is
 * pickable, and a channel with the same aspect as another would be two tiles producing one image.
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

  /**
   * Pixel dimensions for the little proportional frame glyph — the true output shape at a glance (a wide box
   * for 16:9, a tall one for 4:5, a square for 1:1). The longer side is capped at {@link GLYPH_MAX}px and the
   * shorter side scaled to keep the exact aspect, so every glyph fits the same fixed slot without distortion.
   */
  protected glyphDims(channel: AiStudioChannelDto): { w: number; h: number } {
    const { width, height } = channel;
    return width >= height
      ? { w: GLYPH_MAX, h: Math.round((GLYPH_MAX * height) / width) }
      : { w: Math.round((GLYPH_MAX * width) / height), h: GLYPH_MAX };
  }

  private gcd(a: number, b: number): number {
    return b === 0 ? a : this.gcd(b, a % b);
  }
}
