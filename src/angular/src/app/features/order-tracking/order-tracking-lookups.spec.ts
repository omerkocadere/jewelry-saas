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
    session.setUser(owner(1));
    return { api, session };
  }

  /** A tenant's user whose plan holds the panel. */
  const owner = (id: number) =>
    ({
      id,
      email: `owner${id}@tenant.test`,
      roles: ['TenantAdmin'],
      tenantId: 7,
      enabledModules: ['OrderTracking'],
    }) as UserProfileDto;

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

  it('reads the other tenant’s when an impersonation starts', async () => {
    const { api, session } = setup();
    TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    session.setUser(owner(2));
    await TestBed.inject(ApplicationRef).whenStable();

    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(2);
  });

  it('asks nothing after a sign-out, nor for a tenantless SuperAdmin', async () => {
    const { api, session } = setup();
    TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    session.clearSession();
    await TestBed.inject(ApplicationRef).whenStable();
    session.setUser({
      id: 3,
      email: 'admin@platform.test',
      roles: ['SuperAdmin'],
      tenantId: null,
      enabledModules: [],
    } as unknown as UserProfileDto);
    await TestBed.inject(ApplicationRef).whenStable();

    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(1);
    expect(api.getTurkeyPlaces).toHaveBeenCalledTimes(1);
  });

  it('takes a setup a page read itself, without asking again', async () => {
    const { api } = setup();
    const lookups = TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    lookups.put({ kinds: [{ id: 5 }], stages: [] } as never);

    expect(lookups.setup()?.kinds).toEqual([{ id: 5 }]);
    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(1);
  });
});
