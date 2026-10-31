import { Component, input, model, output, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import type { PaginatedListOfUserProfileDto, UserProfileDto } from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { ImpersonationManager } from '@core/auth';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { UserFormDialog } from '@features/admin/user-management/user-form-dialog/user-form-dialog';
import { ResetPasswordDialog } from '@features/admin/user-management/reset-password-dialog/reset-password-dialog';
import { providePrimeNG } from 'primeng/config';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { PlatformUserManagement } from './platform-user-management';
import { SuperAdminFormDialog } from './super-admin-form-dialog/super-admin-form-dialog';

// jsdom has no `ResizeObserver`, which the table's `ViewportFit` asks for as it is drawn. Nothing here is resized, so
// one that never reports is the whole of it.
vi.stubGlobal(
  'ResizeObserver',
  class {
    readonly observe = vi.fn();
    readonly unobserve = vi.fn();
    readonly disconnect = vi.fn();
  },
);

// The page's dialogs are their own specs' business: here they stand in by selector.
@Component({ selector: 'app-super-admin-form-dialog', template: '' })
class SuperAdminDialogStub {
  readonly visible = model(false);
  readonly saved = output();
}

@Component({ selector: 'app-user-form-dialog', template: '' })
class UserDialogStub {
  readonly visible = model(false);
  readonly user = input<unknown>();
  readonly usage = input<unknown>();
  readonly saved = output();
}

@Component({ selector: 'app-reset-password-dialog', template: '' })
class ResetDialogStub {
  readonly visible = model(false);
  readonly user = input<unknown>();
  readonly saved = output();
}

const ME = { id: 1, firstName: 'Ada', lastName: 'Platform', roles: ['SuperAdmin'] } as UserProfileDto;
const PEER = { id: 2, firstName: 'Bora', lastName: 'Platform', roles: ['SuperAdmin'] } as UserProfileDto;
const STAFF = { id: 3, firstName: 'Can', lastName: 'Demir', roles: ['StoreStaff'] } as UserProfileDto;

/** Every account on the platform, as a SuperAdmin sees the list, rendered. */
async function render() {
  const page = {
    items: [ME, PEER, STAFF],
    pageNumber: 1,
    totalPages: 1,
    totalCount: 3,
    hasPreviousPage: false,
    hasNextPage: false,
  } as PaginatedListOfUserProfileDto;
  TestBed.overrideComponent(PlatformUserManagement, {
    remove: { imports: [UserFormDialog, ResetPasswordDialog, SuperAdminFormDialog] },
    add: { imports: [SuperAdminDialogStub, UserDialogStub, ResetDialogStub] },
  });
  TestBed.configureTestingModule({
    providers: [
      providePrimeNG({}),
      provideRouter([]),
      provideTranslocoTesting(),
      { provide: UsersService, useValue: { getAllUsers: vi.fn(() => of(page)), deleteUser: vi.fn() } },
      { provide: ImpersonationManager, useValue: { impersonate: vi.fn() } },
      { provide: ConfirmDialogHelper, useValue: { confirmDelete: vi.fn() } },
      { provide: ToastHelper, useValue: {} },
      { provide: SessionStore, useValue: { user: signal({ id: ME.id }), isSuperAdmin: signal(true) } },
    ],
  });
  const fixture = TestBed.createComponent(PlatformUserManagement);
  const host = fixture.nativeElement as HTMLElement;
  await vi.waitFor(async () => {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(host.textContent).toContain('Can Demir');
  });

  const actionsOf = (firstName: string) =>
    Array.from(
      Array.from(host.querySelectorAll('tbody tr'))
        .find((row) => row.textContent?.includes(firstName))!
        .querySelectorAll('button'),
    ).map((button) => button.getAttribute('aria-label'));
  return { actionsOf };
}

describe('PlatformUserManagement — what each row offers', () => {
  // The server refuses a SuperAdmin's reset of their own password: they change it from the profile.
  it('offers no password reset on the signed-in SuperAdmin’s own row', async () => {
    const { actionsOf } = await render();

    expect(actionsOf('Ada')).not.toContain('users.resetPasswordTooltip');
  });

  it('still offers it on another SuperAdmin’s row and a tenant user’s', async () => {
    const { actionsOf } = await render();

    expect(actionsOf('Bora')).toContain('users.resetPasswordTooltip');
    expect(actionsOf('Can')).toContain('users.resetPasswordTooltip');
  });
});
