import { Injectable, computed, signal } from '@angular/core';
import { UserProfileDto } from '../api/api-client';

/**
 * Session Store - Single source of truth for authentication state
 *
 * Architecture:
 * - AuthService: Manages tokens (access/refresh)
 * - SessionStore: Manages auth state (user info, roles, permissions)
 *
 * isAuthenticated Logic:
 * - User info must be loaded (not null)
 * - Email must exist (required field from Identity API)
 *
 * UserProfileDto contains: id, email, firstName, lastName, fullName, tenantName, roles, isEmailConfirmed
 */
@Injectable({
  providedIn: 'root',
})
export class SessionStore {
  // Private state
  readonly #user = signal<UserProfileDto | null>(null);
  readonly #roles = signal<string[]>([]);
  readonly #permissions = signal<string[]>([]);

  // Public readonly signals
  readonly user = this.#user.asReadonly();
  readonly roles = this.#roles.asReadonly();
  readonly permissions = this.#permissions.asReadonly();

  // Computed state
  readonly isAuthenticated = computed(() => {
    const user = this.#user();
    return user !== null && !!user.email;
  });

  readonly isEmailConfirmed = computed(() => this.#user()?.isEmailConfirmed ?? false);

  /**
   * Get user initials for avatar badge
   * Returns first letter of firstName + first letter of lastName
   * Returns null if both names are empty
   */
  readonly userInitials = computed(() => {
    const user = this.#user();
    if (!user) return null;

    const first = user.firstName;
    const last = user.lastName;

    if (!first && !last) return null;

    const firstInitial = first ? first.charAt(0).toUpperCase() : '';
    const lastInitial = last ? last.charAt(0).toUpperCase() : '';

    return `${firstInitial}${lastInitial}`.trim() || null;
  });

  // State mutations
  setUser(user: UserProfileDto): void {
    this.#user.set(user);
  }

  setRoles(roles: string[]): void {
    this.#roles.set(roles);
  }

  setPermissions(permissions: string[]): void {
    this.#permissions.set(permissions);
  }

  clearSession(): void {
    this.#user.set(null);
    this.#roles.set([]);
    this.#permissions.set([]);
  }

  // Role checks
  hasRole(role: string): boolean {
    return this.#roles().includes(role);
  }

  hasAnyRole(roles: string[]): boolean {
    const userRoles = this.#roles();
    return roles.some((role) => userRoles.includes(role));
  }

  hasAllRoles(roles: string[]): boolean {
    const userRoles = this.#roles();
    return roles.every((role) => userRoles.includes(role));
  }

  // Permission checks
  hasPermission(permission: string): boolean {
    return this.#permissions().includes(permission);
  }

  hasAnyPermission(permissions: string[]): boolean {
    const userPermissions = this.#permissions();
    return permissions.some((p) => userPermissions.includes(p));
  }

  hasAllPermissions(permissions: string[]): boolean {
    const userPermissions = this.#permissions();
    return permissions.every((p) => userPermissions.includes(p));
  }

  // Admin shorthand
  isAdmin(): boolean {
    return this.hasRole('Admin');
  }

  // SuperAdmin shorthand
  isSuperAdmin(): boolean {
    return this.hasRole('SuperAdmin');
  }
}
