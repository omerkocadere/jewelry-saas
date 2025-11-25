import { Injectable, computed, signal } from '@angular/core';
import { User } from '../models';

@Injectable({
  providedIn: 'root',
})
export class SessionStore {
  readonly #user = signal<User | null>(null);

  readonly user = this.#user.asReadonly();

  // With cookie-based auth, we just check if user object exists
  // No need to check tokens - they're in HttpOnly cookies managed by the browser
  readonly isAuthenticated = computed(() => !!this.#user()?.email);

  readonly permissions = computed(() => this.#user()?.permissions ?? []);
  readonly roles = computed(() => this.#user()?.roles ?? []);

  // Public Actions (State Mutation)
  // Only these methods can update the signal
  setUser(user: User) {
    this.#user.set(user);
  }

  clearSession() {
    this.#user.set(null);
  }

  // Helpers (Utility)

  // Check if the current user has a specific permission
  hasPermission(permission: string): boolean {
    return this.permissions().includes(permission);
  }

  // Check if the current user has any of the specified permissions
  hasAnyPermission(permissions: string[]): boolean {
    return permissions.some((permission) => this.hasPermission(permission));
  }

  // Check if the current user has all of the specified permissions
  hasAllPermissions(permissions: string[]): boolean {
    return permissions.every((permission) => this.hasPermission(permission));
  }

  // Check if the current user has a specific role
  hasRole(role: string): boolean {
    return this.roles().includes(role);
  }

  // Check if the current user has any of the specified roles
  hasAnyRole(roles: string[]): boolean {
    return roles.some((role) => this.hasRole(role));
  }
}
