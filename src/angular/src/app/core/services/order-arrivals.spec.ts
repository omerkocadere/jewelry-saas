import { TestBed } from '@angular/core/testing';
import type { OrderArrival, OrdersChanged, UserProfileDto } from '@core/api/models';
import { NotificationsService } from '@core/api/notifications/notifications.service';
import { SessionStore } from '@core/state';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { OrderArrivals } from './order-arrivals';

/** Records every stream opened, and lets a test send what it would have carried. */
class FakeEventSource {
  static opened: FakeEventSource[] = [];
  private readonly listeners = new Map<string, ((event: MessageEvent<string>) => void)[]>();

  constructor(readonly url: string) {
    FakeEventSource.opened.push(this);
  }

  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  close(): void {
    // Nothing to release.
  }

  send(type: string, data: unknown): void {
    for (const listener of this.listeners.get(type) ?? [])
      listener({ data: JSON.stringify(data) } as MessageEvent<string>);
  }
}

/** The audio: how many tones were drawn, and whether the browser lets it run (it does once the page was touched). */
class FakeAudioContext {
  static running = true;
  static tones = 0;
  state: 'running' | 'suspended' = FakeAudioContext.running ? 'running' : 'suspended';
  currentTime = 0;
  readonly destination = {};

  resume(): Promise<void> {
    // An untouched page leaves resume() pending for good.
    return this.state === 'running' ? Promise.resolve() : new Promise<void>(() => undefined);
  }

  close(): Promise<void> {
    return Promise.resolve();
  }

  createOscillator() {
    FakeAudioContext.tones++;
    return {
      type: 'sine',
      frequency: { value: 0 },
      connect: vi.fn((node: unknown) => node),
      start: vi.fn(),
      stop: vi.fn(),
    };
  }

  createGain() {
    return {
      gain: { setValueAtTime: vi.fn(), exponentialRampToValueAtTime: vi.fn() },
      connect: vi.fn(),
    };
  }
}

/** Web Locks, as far as the ring uses them: `ifAvailable`, and a name another tab may already hold. */
class FakeLocks {
  readonly granted: string[] = [];
  private readonly held = new Set<string>();

  async request(
    name: string,
    _options: { ifAvailable: true },
    callback: (lock: object | null) => Promise<void>,
  ): Promise<void> {
    if (this.held.has(name)) return callback(null);
    this.held.add(name);
    this.granted.push(name);
    try {
      await callback({});
    } finally {
      this.held.delete(name);
    }
  }

  /** Another tab already holds it. */
  hold(name: string): void {
    this.held.add(name);
  }
}

const arrival: OrderArrival = { orderId: 41, enteredBy: null };

const tenantUser = {
  id: 7,
  email: 'user7@example.com',
  roles: ['TenantAdmin'],
  enabledModules: ['OrderTracking'],
} as UserProfileDto;

/** Flushes the promises a ring awaits (the audio's start, the claim), and the timers it sets. */
const settle = () => vi.advanceTimersByTimeAsync(400);

describe('OrderArrivals', () => {
  let locks: FakeLocks;

  beforeEach(() => {
    vi.useFakeTimers();
    FakeEventSource.opened = [];
    FakeAudioContext.running = true;
    FakeAudioContext.tones = 0;
    locks = new FakeLocks();
    localStorage.setItem('order-tracking.sound', '1');
    vi.stubGlobal('EventSource', FakeEventSource);
    vi.stubGlobal('AudioContext', FakeAudioContext);
    Object.defineProperty(navigator, 'locks', { configurable: true, value: locks });

    TestBed.configureTestingModule({
      providers: [{ provide: NotificationsService, useValue: {} }],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
    localStorage.clear();
  });

  /** Signs a tenant user in and answers the stream the bell opens — the one this tab holds. */
  const signIn = () => {
    const arrivals = TestBed.inject(OrderArrivals);
    TestBed.inject(SessionStore).setUser(tenantUser);
    TestBed.tick();
    return { arrivals, stream: FakeEventSource.opened[0] };
  };

  const ringLocks = () => locks.granted.filter((name) => name.startsWith('order-ring-'));

  it('opens no stream of its own: the orders ride the bell’s, one per tab', () => {
    signIn();

    expect(FakeEventSource.opened.map((source) => source.url)).toEqual([
      expect.stringContaining('/api/Notifications/stream'),
    ]);
  });

  it('passes an order from the stream on to the pages that show orders', () => {
    const { arrivals, stream } = signIn();
    const seen: OrderArrival[] = [];
    arrivals.arrived$.subscribe((order) => seen.push(order));

    stream.send('order-arrived', arrival);

    expect(seen).toEqual([arrival]);
  });

  // ikas shipped an order, a colleague cancelled one: the list asks again, and nothing rings — no order is new. The
  // change comes as the server said it, so the duplicate count can tell whether it is its business.
  it('passes a change to the tenant’s orders on to the pages as the server said it, with no ring', async () => {
    const { arrivals, stream } = signIn();
    const seen: OrdersChanged[] = [];
    arrivals.changed$.subscribe((change) => seen.push(change));

    stream.send('order-changed', { orderIds: [41, 42], duplicatesMayChange: true });
    await settle();

    expect(seen).toEqual([{ orderIds: [41, 42], duplicatesMayChange: true }]);
    expect(FakeAudioContext.tones).toBe(0);
  });

  it('passes on every order of a burst, though the ring sounds for the first only', () => {
    const { arrivals, stream } = signIn();
    const seen: number[] = [];
    arrivals.arrived$.subscribe((order) => seen.push(order.orderId));

    for (const orderId of [41, 42, 43]) stream.send('order-arrived', { ...arrival, orderId });

    expect(seen).toEqual([41, 42, 43]);
  });

  describe('the ring', () => {
    const arrive = async () => {
      signIn().stream.send('order-arrived', arrival);
      await settle();
    };

    it('plays the two tones once, and claims the order so the browser rings it once', async () => {
      await arrive();

      expect(FakeAudioContext.tones).toBe(2);
      expect(ringLocks()).toEqual(['order-ring-41']);
    });

    it('rings once for a burst — an import publishes hundreds at once — and again after the gap', async () => {
      const { stream } = signIn();
      for (const orderId of [41, 42, 43]) stream.send('order-arrived', { ...arrival, orderId });
      await settle();

      expect(FakeAudioContext.tones).toBe(2);
      expect(ringLocks()).toEqual(['order-ring-41']);

      await vi.advanceTimersByTimeAsync(2_000);
      stream.send('order-arrived', { ...arrival, orderId: 44 });
      await settle();

      expect(FakeAudioContext.tones).toBe(4);
      expect(ringLocks()).toEqual(['order-ring-41', 'order-ring-44']);
    });

    it('stays silent when another tab of the browser has the order', async () => {
      locks.hold('order-ring-41');

      await arrive();

      expect(FakeAudioContext.tones).toBe(0);
    });

    it('stays silent for an order the reader typed, though the pages still hear of it', async () => {
      const { arrivals, stream } = signIn();
      const seen: number[] = [];
      arrivals.arrived$.subscribe((order) => seen.push(order.orderId));

      stream.send('order-arrived', { ...arrival, enteredBy: tenantUser.id });
      await settle();

      expect(seen).toEqual([41]);
      expect(FakeAudioContext.tones).toBe(0);
      expect(ringLocks()).toEqual([]);
    });

    it('rings for an order a colleague typed', async () => {
      signIn().stream.send('order-arrived', { ...arrival, enteredBy: tenantUser.id + 1 });
      await settle();

      expect(FakeAudioContext.tones).toBe(2);
    });

    it('stays silent while the sound is off', async () => {
      localStorage.setItem('order-tracking.sound', '0');

      await arrive();

      expect(FakeAudioContext.tones).toBe(0);
      expect(ringLocks()).toEqual([]);
    });

    it('does not ring for an order that arrives before the page has been touched', async () => {
      FakeAudioContext.running = false;

      await arrive();

      expect(FakeAudioContext.tones).toBe(0);
      expect(ringLocks()).toEqual([]);
    });
  });
});
