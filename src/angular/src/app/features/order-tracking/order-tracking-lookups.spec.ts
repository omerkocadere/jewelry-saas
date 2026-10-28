import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { UserProfileDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderTrackingLookups } from './order-tracking-lookups';

describe('OrderTrackingLookups', () => {
  function setup() {
    const api = {
      getOrderTrackingSetup: vi.fn(() => of({ kinds: [], stages: [] })),
      getTurkeyPlaces: vi.fn(() => of([{ city: 'İstanbul', districts: ['Avcılar'] }])),
    };
    TestBed.configureTestingModule({
      providers: [{ provide: OrderTrackingService, useValue: api }],
    });
    const session = TestBed.inject(SessionStore);
    session.setUser({ id: 1 } as UserProfileDto);
    return { api, session };
  }

  it('asks once however many pages read it', async () => {
    const { api } = setup();

    // The list, then the customers, then an order — each page injects and reads.
    for (let page = 0; page < 3; page++) {
      const lookups = TestBed.inject(OrderTrackingLookups);
      lookups.setup();
      lookups.places();
      await TestBed.inject(ApplicationRef).whenStable();
    }

    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(1);
    expect(api.getTurkeyPlaces).toHaveBeenCalledTimes(1);
    expect(TestBed.inject(OrderTrackingLookups).places()[0].city).toBe('İstanbul');
  });

  it('asks the setup again after a change, and the places not', async () => {
    const { api } = setup();
    const lookups = TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    lookups.reloadSetup();
    await TestBed.inject(ApplicationRef).whenStable();

    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(2);
    expect(api.getTurkeyPlaces).toHaveBeenCalledTimes(1);
  });

  it('reads the other shop’s when an impersonation starts', async () => {
    const { api, session } = setup();
    TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    session.setUser({ id: 2 } as UserProfileDto);
    await TestBed.inject(ApplicationRef).whenStable();

    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(2);
  });
});
