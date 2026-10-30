import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type { UserProfileDto } from '@core/api/models';
import { AppRoles } from '@core/constants';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { UpcomingDatesCard } from './upcoming-dates-card';

async function render(role: string) {
  const getUpcomingSpecialDates = vi.fn(() => of([]));

  await TestBed.configureTestingModule({
    imports: [UpcomingDatesCard],
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      { provide: CounterpartiesService, useValue: { getUpcomingSpecialDates } },
    ],
  }).compileComponents();

  TestBed.inject(SessionStore).setUser({
    id: 1,
    email: 'someone@example.com',
    roles: [role],
  } as UserProfileDto);

  const fixture = TestBed.createComponent(UpcomingDatesCard);
  fixture.detectChanges();
  await fixture.whenStable();

  return getUpcomingSpecialDates;
}

describe('UpcomingDatesCard', () => {
  it("asks for the tenant's upcoming dates for a tenant's own people", async () => {
    expect(await render(AppRoles.StoreStaff)).toHaveBeenCalledOnce();
  });

  /** The endpoint is AnyTenantRolePolicy: asked by a SuperAdmin, it was a 403 toast on every home visit. */
  it('asks nothing for a SuperAdmin, who has no tenant', async () => {
    expect(await render(AppRoles.SuperAdmin)).not.toHaveBeenCalled();
  });
});
