import { Component, computed, input, model, signal } from '@angular/core';
import { AiStudioChannel, SceneCategory, SceneFamilyDto } from '@core/api/api-client';
import { injectT } from '@core/i18n';

/** Gallery shelf order — mirrors the backend SceneCategory enum's declared order (Studio → Seasonal). Object
 * key order follows declaration order for string keys, so this doubles as the canonical sort order with no
 * separate sort needed. Keyed by the full SceneCategory union so a new backend category is a compile error
 * here until given a shelf position, instead of silently vanishing from the tab bar (same guard as
 * ROLE_ICONS in the library). */
const CATEGORY_ORDER: Record<SceneCategory, true> = {
  Studio: true,
  Premium: true,
  Natural: true,
  Context: true,
  Seasonal: true,
};

/**
 * The scene GALLERY — the visual heart of the create page (competitor-standard pattern: Pebblely/CreatorKit
 * make the theme gallery the screen itself, not a form field). Each tile is a clean, unobstructed cover photo
 * with the name and description in a caption below it (never a hover tooltip for the description —
 * unreachable on touch/tablet). The catalog is still one FLAT list (playbook §5.5 — no nested groups); the
 * tabs only filter the view. When a `selectedChannel` is set, recommended tiles float to the front of the
 * current shelf and get a star badge.
 * The selected scene id is a two-way `model`; the host owns the data (and reads the selected tile's
 * description + compatible light modes off its own catalog copy).
 */
@Component({
  selector: 'app-scene-picker',
  templateUrl: './scene-picker.html',
})
export class ScenePicker {
  readonly scenes = input.required<SceneFamilyDto[]>();
  readonly selectedId = model<number | null>(null);
  /** When set, tiles recommending this channel are badged and float to the front. Null → no bias. */
  readonly selectedChannel = input<AiStudioChannel | null>(null);
  protected readonly t = injectT();

  /** Active category tab; null = the "all" shelf. */
  protected readonly activeCategory = signal<SceneCategory | null>(null);

  /** Only the shelves that actually have tiles, in canonical order. */
  protected readonly categories = computed(() => {
    const present = new Set(this.scenes().map((s) => s.category));
    return (Object.keys(CATEGORY_ORDER) as SceneCategory[]).filter((c) => present.has(c));
  });

  /** Ids of scenes recommended for the current channel — the single source both `visibleScenes` (ordering)
   * and `isRecommended` (badge) read from, instead of each re-scanning `recommendedChannels` independently. */
  protected readonly recommendedIds = computed<Set<number> | null>(() => {
    const channel = this.selectedChannel();
    if (channel == null) return null;
    return new Set(
      this.scenes()
        .filter((s) => s.recommendedChannels.includes(channel))
        .map((s) => s.id),
    );
  });

  /** The current shelf: category-filtered, recommended-first when a channel is chosen (server sort within
   * each partition — a stable partition, not a general sort, since membership is the only ordering key). */
  protected readonly visibleScenes = computed(() => {
    const category = this.activeCategory();
    const shelf = category == null ? this.scenes() : this.scenes().filter((s) => s.category === category);
    const ids = this.recommendedIds();
    if (ids == null) return shelf;
    return [...shelf.filter((s) => ids.has(s.id)), ...shelf.filter((s) => !ids.has(s.id))];
  });

  protected select(scene: SceneFamilyDto): void {
    this.selectedId.set(scene.id);
  }

  /** True when a channel is chosen and this tile is among its recommended scenes. */
  protected isRecommended(scene: SceneFamilyDto): boolean {
    return this.recommendedIds()?.has(scene.id) ?? false;
  }
}
