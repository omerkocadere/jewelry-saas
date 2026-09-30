import { TestBed } from '@angular/core/testing';
import type { UserProfileDto } from '@core/api/models';
import { NotificationsService } from '@core/api/notifications/notifications.service';
import { SessionStore } from '@core/state';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { NotificationManager } from './notification-manager';

/** Records every stream opened, and whether it was closed. */
class FakeEventSource {
  static opened: FakeEventSource[] = [];
  closed = false;

  constructor(readonly url: string) {
    FakeEventSource.opened.push(this);
  }

  readonly addEventListener = vi.fn();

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

  it('keeps the stream when the same user is fetched again', () => {
    session.setUser(user(7));
    TestBed.tick();

    session.setUser(user(7));
    TestBed.tick();

    expect(FakeEventSource.opened).toHaveLength(1);
  });
});
