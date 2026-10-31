import { HttpErrorResponse } from '@angular/common/http';
import { signal, type WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { submit, type FieldTree } from '@angular/forms/signals';
import { UsersService } from '@core/api/users/users.service';
import { AuthManager } from '@core/auth';
import { LanguageManager } from '@core/i18n';
import { provideTranslocoTesting } from '@core/i18n/transloco-testing';
import { SessionStore } from '@core/state/session.store';
import { ToastHelper } from '@core/ui';
import { type Observable, of, throwError } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { UserProfile } from './user-profile';

interface PasswordDraft {
  currentPassword: string;
  newPassword: string;
  confirmPassword: string;
}

/** The password card's draft and form, as its template binds them. */
interface PasswordSeams {
  passwordChange: WritableSignal<PasswordDraft>;
  passwordForm: FieldTree<PasswordDraft>;
}

function open(answer: () => Observable<unknown> = () => of(undefined)) {
  const changePassword = vi.fn(answer);
  const success = vi.fn();
  const logout = vi.fn();
  TestBed.configureTestingModule({
    imports: [UserProfile],
    providers: [
      provideTranslocoTesting(),
      { provide: UsersService, useValue: { changePassword } },
      { provide: ToastHelper, useValue: { success, error: vi.fn() } },
      { provide: AuthManager, useValue: { logout, refreshSession: vi.fn() } },
      { provide: SessionStore, useValue: { user: signal(null) } },
      { provide: LanguageManager, useValue: {} },
    ],
  }).overrideComponent(UserProfile, { set: { template: '', imports: [] } });
  const fixture = TestBed.createComponent(UserProfile);
  fixture.detectChanges();
  const seams = fixture.componentInstance as unknown as PasswordSeams;
  return { changePassword, success, logout, draft: seams.passwordChange, form: seams.passwordForm };
}

describe('UserProfile — password change', () => {
  // The account's own endpoint: the current password proves it is theirs, the new one replaces it.
  it('sends the current and the new password, then signs this device out', async () => {
    const { changePassword, success, logout, draft, form } = open();
    draft.set({ currentPassword: 'eski-sifre', newPassword: 'yeni-sifre', confirmPassword: 'yeni-sifre' });

    await submit(form);

    expect(changePassword).toHaveBeenCalledWith(
      { currentPassword: 'eski-sifre', newPassword: 'yeni-sifre' },
      expect.anything(),
    );
    expect(success).toHaveBeenCalledWith('profilePage.passwordChanged');
    expect(logout).toHaveBeenCalledTimes(1);
  });

  // The server refuses a wrong current password on that field, as a 400 — the session goes on.
  it('puts a wrong current password under its own box and keeps the session', async () => {
    const refusal = new HttpErrorResponse({
      status: 400,
      error: { errors: { currentPassword: ['Mevcut şifreniz hatalı.'] } },
    });
    const { success, logout, draft, form } = open(() => throwError(() => refusal));
    draft.set({ currentPassword: 'bu-degil', newPassword: 'yeni-sifre', confirmPassword: 'yeni-sifre' });

    await submit(form);

    expect(form.currentPassword().errors()).toEqual([
      expect.objectContaining({ kind: 'server', message: 'Mevcut şifreniz hatalı.' }),
    ]);
    expect(form().errors()).toEqual([]);
    expect(success).not.toHaveBeenCalled();
    expect(logout).not.toHaveBeenCalled();
  });

  it('sends nothing until the confirmation matches', async () => {
    const { changePassword, draft, form } = open();
    draft.set({ currentPassword: 'eski-sifre', newPassword: 'yeni-sifre', confirmPassword: 'baska' });

    await submit(form);

    expect(changePassword).not.toHaveBeenCalled();
    expect(form.confirmPassword().invalid()).toBe(true);
  });

  // The login refuses a longer one, so the account could never sign in with it.
  it('holds the new password to what the login accepts', () => {
    const { draft, form } = open();

    draft.set({ currentPassword: 'eski', newPassword: 'a'.repeat(256), confirmPassword: '' });
    expect(form.newPassword().invalid()).toBe(false);

    draft.set({ currentPassword: 'eski', newPassword: 'a'.repeat(257), confirmPassword: '' });
    expect(form.newPassword().invalid()).toBe(true);
  });
});
