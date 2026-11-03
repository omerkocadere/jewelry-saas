import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router, UrlTree } from '@angular/router';
import { firstValueFrom, isObservable, type Observable } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { dhlOnGuard } from './dhl-on.guard';

function setUp(setup: unknown, settled = true) {
  const lookups = { setup: signal(setup), setupSettled: signal(settled) };
  TestBed.configureTestingModule({
    providers: [provideRouter([]), { provide: OrderTrackingLookups, useValue: lookups }],
  });
  const answer = TestBed.runInInjectionContext(() =>
    // The guard reads neither the route nor the URL.
    dhlOnGuard(...([] as unknown as Parameters<typeof dhlOnGuard>)),
  ) as Observable<boolean | UrlTree>;
  expect(isObservable(answer)).toBe(true);
  return { lookups, answer: firstValueFrom(answer) };
}

const dhl = (on: boolean) => ({
  dhl: { on, lastRefusedShipDay: '2026-10-15', matchWindowDays: 60 },
});

describe('dhlOnGuard', () => {
  it('opens the page while DHL is on', async () => {
    expect(await setUp(dhl(true)).answer).toBe(true);
  });

  it('sends a tenant with DHL off to the order list', async () => {
    const answer = await setUp(dhl(false)).answer;

    expect(TestBed.inject(Router).serializeUrl(answer as UrlTree)).toBe('/order-tracking');
  });

  // A page opened cold asks before the setup has come back: "not read yet" is not "off".
  it('waits for the setup before it decides', async () => {
    const { lookups, answer } = setUp(null, false);
    lookups.setup.set(dhl(true));
    lookups.setupSettled.set(true);
    TestBed.tick();

    expect(await answer).toBe(true);
  });
});
