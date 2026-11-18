import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { UserProfileDto } from '@core/api/models';
import { SubscriptionsService } from '@core/api/subscriptions/subscriptions.service';
import { UsersService } from '@core/api/users/users.service';
import { ImpersonationManager } from '@core/auth';
import { LookupData } from '@core/data/lookup-data';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { provideEnvironmentNgxMask } from 'ngx-mask';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { UserManagement } from './user-management';

const OWNER = { id: 1, firstName: 'Ada', lastName: 'Yılmaz', roles: ['TenantAdmin'] } as UserProfileDto;
const COLLEAGUE = { id: 2, firstName: 'Can', lastName: 'Demir', roles: ['StoreStaff'] } as UserProfileDto;

/** The tenant's user list as its owner sees it, rendered. */
async function render() {
  TestBed.configureTestingModule({
    imports: [UserManagement],
    providers: [
      provideTranslocoTesting(),
      provideRouter([]),
      // The phone column's mask pipe, as `app.config` provides it.
      provideEnvironmentNgxMask(),
      { provide: UsersService, useValue: { getUsersByTenant: vi.fn(), deleteUser: vi.fn() } },
      { provide: SubscriptionsService, useValue: { getUsage: vi.fn(() => of(null)) } },
      { provide: ConfirmDialogHelper, useValue: { confirmDelete: vi.fn() } },
      { provide: ToastHelper, useValue: { success: vi.fn(), error: vi.fn() } },
      { provide: ImpersonationManager, useValue: { impersonate: vi.fn() } },
      {
        provide: LookupData,
        useValue: {
          users: signal([OWNER, COLLEAGUE]),
          usersLoading: signal(false),
          stores: signal([]),
          storesLoading: signal(false),
          getStoreById: () => undefined,
          refreshUsers: vi.fn(),
        },
      },
      {
        provide: SessionStore,
        useValue: {
          user: signal({ id: OWNER.id }),
          isSuperAdmin: signal(false),
          canManageStore: signal(true),
        },
      },
    ],
  });
  const fixture = TestBed.createComponent(UserManagement);
  fixture.detectChanges();
  await fixture.whenStable();
  fixture.detectChanges();

  const rows = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr'));
  const actionsOf = (firstName: string) =>
    Array.from(rows.find((row) => row.textContent?.includes(firstName))!.querySelectorAll('button')).map(
      (button) => button.getAttribute('aria-label'),
    );
  return { actionsOf };
}

describe('UserManagement — what each row offers', () => {
  // The server refuses both on the caller's own account: a password is changed from the profile,
  // with the current one, and nobody deletes themselves.
  it('offers no password reset and no delete on the signed-in user’s own row', async () => {
    const { actionsOf } = await render();

    expect(actionsOf('Ada')).toEqual(['users.editTooltip']);
  });

  it('still offers both on a colleague’s row', async () => {
    const { actionsOf } = await render();

    expect(actionsOf('Can')).toEqual([
      'users.editTooltip',
      'users.resetPasswordTooltip',
      'users.deleteTooltip',
    ]);
  });
});
