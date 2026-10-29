import { computed, signal, type Signal } from '@angular/core';
import { injectLocalStorage } from '@core/utils/local-storage';

/** A column the person may show or hide, under the name its heading reads. */
export interface ColumnOption {
  readonly key: string;
  readonly label: string;
}

/** Which of a table's optional columns are shown — ticked in a `ColumnPicker`, kept in this browser. */
export interface ColumnChoice {
  /** The columns offered, in the table's order. */
  readonly options: Signal<ColumnOption[]>;
  /** What is ticked, as saved — the picker's value. May name a column no longer offered. */
  readonly ticked: Signal<readonly string[]>;
  /** What is ticked, narrowed to what is offered — what the table draws. */
  readonly shown: Signal<ReadonlySet<string>>;
  /** Ticks these, and keeps them for the next visit. */
  set(keys: readonly string[]): void;
}

export interface ColumnChoiceConfig {
  /** The `localStorage` key — one per table. */
  readonly storageKey: string;
  /** What a first visit shows, and what a saved choice that cannot be read falls back to. */
  readonly defaults: readonly string[];
  readonly options: Signal<ColumnOption[]>;
  /**
   * Keys a column was saved under before it was renamed. Migrated rather than dropped: an unknown key is filtered out
   * of {@link ColumnChoice.shown}, so a saved layout would silently lose the column on the release that renamed it.
   */
  readonly renamed?: Readonly<Record<string, string>>;
}

/**
 * A table's column choice, restored from this browser. Must be called from an injection context.
 *
 * <p><b>{@link ColumnChoice.shown} is filtered, not trusted:</b> the choice is restored from storage, so a layout saved
 * by someone who was offered more — a shop owner on a shared browser, a demotion — never draws a column this person is
 * not offered.</p>
 */
export function injectColumnChoice(config: ColumnChoiceConfig): ColumnChoice {
  const storage = injectLocalStorage();
  const ticked = signal<readonly string[]>(restore());

  function restore(): readonly string[] {
    const saved = storage.get(config.storageKey);
    if (!saved) return config.defaults;
    // The stored value is user-editable and can outlive a column-set change, so a bad parse falls back rather than
    // throwing. `storage` already absorbs storage-level failures; JSON is ours.
    try {
      const parsed: unknown = JSON.parse(saved);
      // An empty choice falls back too: a table of its fixed columns only is a choice nobody keeps on purpose.
      if (Array.isArray(parsed) && parsed.length > 0)
        return (parsed as string[]).map((key) => config.renamed?.[key] ?? key);
    } catch {
      /* malformed JSON — fall through to the defaults */
    }
    return config.defaults;
  }

  return {
    options: config.options,
    ticked: ticked.asReadonly(),
    shown: computed(() => {
      const offered = new Set(config.options().map((c) => c.key));
      return new Set(ticked().filter((key) => offered.has(key)));
    }),
    set: (keys) => {
      ticked.set(keys);
      storage.set(config.storageKey, JSON.stringify(keys));
    },
  };
}
