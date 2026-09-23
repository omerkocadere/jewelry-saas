import { computed, inject, linkedSignal, Service } from '@angular/core';
import { SessionStore } from '@core/state/session.store';
import { injectLocalStorage } from '@core/utils/local-storage';

const KEY_PREFIX = 'ks-counter-drawer:';

/**
 * The drawer this person last sold from, on this device — what the counter starts on when nothing
 * else decides (see `defaultDrawerId`).
 *
 * <p><b>Per device</b>, because a device stands at one counter: the tablet in Avcılar remembers
 * Avcılar's kasa and the one in Kuyumcukent remembers its own, for the same admin. <b>Per person</b>,
 * because two admins share a tablet and neither should start on the other's drawer.</p>
 *
 * <p>Browser storage is a convenience and nothing more: when it is empty or blocked the counter starts
 * with no drawer and asks, which is exactly what it did before anything was remembered.</p>
 */
@Service()
export class RememberedDrawer {
  private readonly storage = injectLocalStorage();
  private readonly session = inject(SessionStore);

  private readonly key = computed(() => {
    const userId = this.session.user()?.id;

    return userId ? `${KEY_PREFIX}${userId}` : null;
  });

  /**
   * What storage holds for whoever is signed in: read again when that person changes, and written
   * through by {@link remember}, so what was just stored is what the next read says.
   */
  private readonly stored = linkedSignal(() => {
    const key = this.key();
    const stored = key === null ? Number.NaN : Number(this.storage.get(key));

    return Number.isInteger(stored) && stored > 0 ? stored : null;
  });

  /** The remembered drawer's id, or null when nothing is remembered for whoever is signed in. */
  readonly id = this.stored.asReadonly();

  remember(vaultId: number | null): void {
    const key = this.key();
    if (key === null || vaultId === null) return;

    this.storage.set(key, String(vaultId));
    this.stored.set(vaultId);
  }
}
