import { Component, computed, input, model } from '@angular/core';
import { AiStudioChannel, AiStudioPresetDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';
import { Card } from 'primeng/card';
import { TabsModule } from 'primeng/tabs';
import type { PresetGroupView } from '../ai-studio.store';

/**
 * Presentational, grouped preset selector. Groups are shown as p-tabs; presets as p-card tiles.
 * DisplayName and Description arrive pre-localized from the backend (ILocalizer resolves per Accept-Language).
 * The selected preset id is a two-way `model`. When a `selectedChannel` is set, presets designed for that
 * channel get a "Recommended" badge so the jeweler can spot the best fit at a glance. Purely visual — the host
 * owns the data.
 */
@Component({
  selector: 'app-preset-picker',
  imports: [TabsModule, Card],
  templateUrl: './preset-picker.html',
})
export class PresetPicker {
  readonly groups = input.required<PresetGroupView[]>();
  readonly selectedId = model<number | null>(null);
  /** When set, presets recommending this channel are badged. Null → no recommendation bias. */
  readonly selectedChannel = input<AiStudioChannel | null>(null);
  protected readonly t = injectT();
  protected readonly activeTab = computed(() => this.groups()[0]?.category ?? null);

  protected select(preset: AiStudioPresetDto): void {
    this.selectedId.set(preset.id);
  }

  /** True when a channel is chosen and this preset lists it among its recommended channels. */
  protected isRecommended(preset: AiStudioPresetDto): boolean {
    const channel = this.selectedChannel();
    return channel != null && preset.recommendedChannels.includes(channel);
  }

  protected wrapperClass(preset: AiStudioPresetDto): string {
    // Reset native <button> chrome; cursor-pointer is explicit because some resets clear it.
    const base =
      'w-full bg-transparent p-0 text-left rounded-xl cursor-pointer transition-all focus:outline-none focus-visible:ring-2 focus-visible:ring-primary-400';
    return this.selectedId() === preset.id
      ? `${base} ring-2 ring-primary-500`
      : `${base} ring-1 ring-surface-200 hover:ring-primary-300`;
  }

  protected cardClass(preset: AiStudioPresetDto): string {
    return this.selectedId() === preset.id ? 'h-full bg-primary-50' : 'h-full';
  }
}
