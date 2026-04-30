import { Injectable, signal } from '@angular/core';

/**
 * Communicates with Zebra Browser Print — a small desktop service that bridges
 * the browser to USB/network Zebra printers via a local HTTP API on port 9100.
 * Must be installed separately: zebra.com/browserprint
 */

// Browser Print listens on HTTP :9100 and HTTPS :9101 (HTTPS uses a self-signed cert).
// Browsers treat http://127.0.0.1 as a secure context and exempt loopback from
// mixed-content blocking, so we always use plain HTTP — no cert prompt, no warnings.
const ZEBRA_BASE_URL = 'http://127.0.0.1:9100';
const FETCH_TIMEOUT_MS = 3000;

export type ZebraPrintStatus = 'idle' | 'checking' | 'ready' | 'unavailable' | 'error';

export interface ZebraDevice {
  name: string;
  uid: string;
  connection: 'usb' | 'network' | 'driver';
  deviceType: 'printer';
  version?: number;
  provider?: string;
  manufacturer?: string;
}

@Injectable({ providedIn: 'root' })
export class ZebraPrintService {
  readonly status = signal<ZebraPrintStatus>('idle');
  readonly availablePrinters = signal<ZebraDevice[]>([]);
  readonly selectedPrinter = signal<ZebraDevice | null>(null);
  readonly lastError = signal<string | null>(null);

  reset(): void {
    this.status.set('idle');
    this.availablePrinters.set([]);
    this.selectedPrinter.set(null);
    this.lastError.set(null);
  }

  async detect(): Promise<void> {
    this.status.set('checking');
    this.lastError.set(null);
    try {
      const reachable = await this.fetchReachablePrinters();
      if (reachable.length === 0) {
        this.markUnavailable();
        return;
      }
      // Pre-select the system default printer so the user doesn't have to pick manually.
      // Falls back to the first reachable printer if the default isn't in our list.
      const def = await this.fetchDefaultPrinter();
      const preSelected = reachable.find((p) => p.uid === def?.uid) ?? reachable[0];
      this.availablePrinters.set(reachable);
      this.selectedPrinter.set(preSelected);
      this.status.set('ready');
    } catch {
      this.markUnavailable();
    }
  }

  async sendZpl(zpl: string): Promise<void> {
    let device = this.selectedPrinter();
    if (!device) {
      // Dialog opened before detect() finished — auto-detect on first send.
      await this.detect();
      device = this.selectedPrinter();
      if (!device) throw new Error('Zebra printer not available.');
    }

    const response = await fetch(`${ZEBRA_BASE_URL}/write`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ device, data: zpl }),
      signal: AbortSignal.timeout(FETCH_TIMEOUT_MS),
    });

    if (!response.ok) {
      const text = await response.text().catch(() => '');
      this.lastError.set(text || `HTTP ${response.status}`);
      this.status.set('error');
      throw new Error('Zebra write failed', { cause: text || `HTTP ${response.status}` });
    }

    // Successful write — clear any stale error state from a previous attempt.
    this.lastError.set(null);
    this.status.set('ready');
  }

  private async fetchReachablePrinters(): Promise<ZebraDevice[]> {
    const res = await fetch(`${ZEBRA_BASE_URL}/available`, {
      signal: AbortSignal.timeout(FETCH_TIMEOUT_MS),
    });
    if (!res.ok) return [];
    // Zebra uses the singular key "printer" for the array.
    const { printer: printers = [] } = (await res.json()) as { printer?: ZebraDevice[] };
    const candidates = printers.filter((d) => d.deviceType === 'printer');
    // /available includes manually-added network printers that may not be reachable.
    // Probe each one — only printers that accept the write make it through.
    return (
      await Promise.all(candidates.map(async (p) => ((await this.probeDevice(p)) ? p : null)))
    ).filter((p): p is ZebraDevice => p !== null);
  }

  private async fetchDefaultPrinter(): Promise<ZebraDevice | null> {
    try {
      const res = await fetch(`${ZEBRA_BASE_URL}/default?type=printer`, {
        signal: AbortSignal.timeout(FETCH_TIMEOUT_MS),
      });
      if (!res.ok) return null;
      const dev = (await res.json()) as ZebraDevice;
      // Browser Print returns an empty object when no default is configured.
      return dev?.uid ? dev : null;
    } catch {
      return null;
    }
  }

  private async probeDevice(device: ZebraDevice): Promise<boolean> {
    // Sends a no-op ZPL batch (^XA^XZ starts and immediately ends a label — prints nothing).
    // Used to filter unreachable network printers from the available list at detect() time.
    //
    // WHY RETRY ONCE: Browser Print Agent initializes its USB/TCP handle lazily on the very
    // first /write call after startup. That initialization causes the first call to return an
    // error even though the printer is physically connected and working. The second call finds
    // the handle ready and succeeds. Retrying here — rather than in sendZpl() — is safe because
    // ^XA^XZ prints nothing, so there is zero duplicate-label risk.
    const attempt = async (): Promise<boolean> => {
      try {
        const res = await fetch(`${ZEBRA_BASE_URL}/write`, {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ device, data: '^XA^XZ' }),
          signal: AbortSignal.timeout(FETCH_TIMEOUT_MS),
        });
        return res.ok;
      } catch {
        return false;
      }
    };

    return (await attempt()) || attempt();
  }

  private markUnavailable(): void {
    this.availablePrinters.set([]);
    this.selectedPrinter.set(null);
    this.status.set('unavailable');
  }
}
