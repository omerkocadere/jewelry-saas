import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ProductionStageDto, UserProfileDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { SessionStore } from '@core/state';
import { of, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { OrderTrackingLookups } from './order-tracking-lookups';

describe('OrderTrackingLookups', () => {
  function setup(stages: ProductionStageDto[] = []) {
    const api = {
      getOrderTrackingSetup: vi.fn(() => of({ kinds: [], stages })),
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

  const stage = (id: number, name: string): ProductionStageDto => ({
    id,
    name,
    sortOrder: 0,
    color: 'Orange',
  });
  const names = (lookups: OrderTrackingLookups) => lookups.setup()?.stages.map((s) => s.name);

  // The picker adds a stage on the spot: the panel's other pages must see it with no second read of the setup.
  it('takes a stage added on the spot, in Turkish order, without asking again', async () => {
    // Fails if: addStage reloads the setup, or appends the stage at the end of the list.
    const { api } = setup([stage(1, 'Cila'), stage(2, 'Sevke hazır')]);
    const lookups = TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    lookups.addStage(stage(3, 'Çizim'));

    expect(names(lookups)).toEqual(['Cila', 'Çizim', 'Sevke hazır']);
    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(1);
  });

  it('leaves a stage added before the setup is here to the read on its way', async () => {
    // Fails if: addStage writes a setup of its own over the one the server is about to answer.
    const { api } = setup([stage(1, 'Cila')]);
    const lookups = TestBed.inject(OrderTrackingLookups);

    lookups.addStage(stage(3, 'Çizim'));
    await TestBed.inject(ApplicationRef).whenStable();

    expect(names(lookups)).toEqual(['Cila']);
    expect(api.getOrderTrackingSetup).toHaveBeenCalledTimes(1);
  });

  it('does not throw for a stage added after the setup failed to load', async () => {
    // Fails if: addStage reads a failed resource's value, which throws, instead of asking whether it has one.
    const { api } = setup();
    api.getOrderTrackingSetup.mockReturnValue(throwError(() => new Error('down')) as never);
    const lookups = TestBed.inject(OrderTrackingLookups);
    await TestBed.inject(ApplicationRef).whenStable();

    expect(() => lookups.addStage(stage(3, 'Çizim'))).not.toThrow();
    expect(lookups.setup()).toBeNull();
  });
});
