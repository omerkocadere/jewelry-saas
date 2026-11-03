import { TestBed } from '@angular/core/testing';
import type { UserProfileDto } from '@core/api/models';
import { NotificationsService } from '@core/api/notifications/notifications.service';
import { SessionStore } from '@core/state';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { NotificationManager } from './notification-manager';

/** Records every stream opened, and whether it was closed, and lets a test send what the server would. */
class FakeEventSource {
  static opened: FakeEventSource[] = [];
  closed = false;
  private readonly listeners = new Map<string, ((event: MessageEvent<string>) => void)[]>();

  constructor(readonly url: string) {
    FakeEventSource.opened.push(this);
  }

  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }

  /** An event of the stream; `error` is the stream ending, as the browser reports it. */
  send(type: string, data?: unknown): void {
    for (const listener of this.listeners.get(type) ?? [])
      listener({ data: JSON.stringify(data) } as MessageEvent<string>);
  }

  close(): void {
    this.closed = true;
  }
}

const user = (id: number) => ({ id, email: `user${id}@example.com` }) as UserProfileDto;

describe('NotificationManager', () => {
  let session: SessionStore;

  beforeEach(() => {
    FakeEventSource.opened = [];
    vi.stubGlobal('EventSource', FakeEventSource);

    TestBed.configureTestingModule({
      providers: [{ provide: NotificationsService, useValue: {} }],
    });
    session = TestBed.inject(SessionStore);
    TestBed.inject(NotificationManager);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('opens a stream on sign-in and closes it on sign-out', () => {
    session.setUser(user(7));
    TestBed.tick();
    expect(FakeEventSource.opened).toHaveLength(1);

    session.clearSession();
    TestBed.tick();
    expect(FakeEventSource.opened[0].closed).toBe(true);
  });

  /** Impersonation swaps the cookie and the profile without a sign-out in between. */
  it('reopens the stream when the signed-in user changes under it', () => {
    session.setUser(user(1));
    TestBed.tick();

    session.setUser(user(42));
    TestBed.tick();

    expect(FakeEventSource.opened).toHaveLength(2);
    expect(FakeEventSource.opened[0].closed).toBe(true);
    expect(FakeEventSource.opened[1].closed).toBe(false);
  });

  // The stream opens beside the page's own first reads: what it seeds is what they just asked, and every order page and
  // badge asking again a second later doubled the load's requests.
  it('does not say it resynced on the tab\'s first stream', () => {
    const resynced = vi.fn();
    TestBed.inject(NotificationManager).streamResynced$.subscribe(resynced);
    session.setUser(user(7));
    TestBed.tick();

    FakeEventSource.opened[0].send('initial-state', []);

    expect(resynced).not.toHaveBeenCalled();
  });

  // Whoever the stream was opened for before, the new user's pages have seen nothing of it: impersonation swaps the
  // profile under pages whose own inputs did not change.
  it('says it resynced when the stream is opened again for another user', () => {
    const resynced = vi.fn();
    TestBed.inject(NotificationManager).streamResynced$.subscribe(resynced);
    session.setUser(user(1));
    TestBed.tick();
    FakeEventSource.opened[0].send('initial-state', []);

    session.setUser(user(42));
    TestBed.tick();
    FakeEventSource.opened[1].send('initial-state', []);

    expect(resynced).toHaveBeenCalledTimes(1);
  });

  // The server ends a tab's stream when the tab fell too far behind to trust what it was sent (the change bus let it
  // go): the tab opens the stream again, and the new stream's first event has every page read anew. A first stream that
  // failed before it seeded anything counts too — the pages read, and nothing reached them since.
  it('opens a stream the server ended again, and says it resynced on its first event', async () => {
    vi.useFakeTimers();
    try {
      const resynced = vi.fn();
      TestBed.inject(NotificationManager).streamResynced$.subscribe(resynced);
      session.setUser(user(7));
      TestBed.tick();

      FakeEventSource.opened[0].send('error');
      await vi.advanceTimersByTimeAsync(5_000);
      expect(FakeEventSource.opened).toHaveLength(2);
      expect(resynced).not.toHaveBeenCalled();

      FakeEventSource.opened[1].send('initial-state', []);
      expect(resynced).toHaveBeenCalledTimes(1);
    } finally {
      vi.useRealTimers();
    }
  });

  it('keeps the stream when the same user is fetched again', () => {
    session.setUser(user(7));
    TestBed.tick();

    session.setUser(user(7));
    TestBed.tick();

    expect(FakeEventSource.opened).toHaveLength(1);
  });
});
