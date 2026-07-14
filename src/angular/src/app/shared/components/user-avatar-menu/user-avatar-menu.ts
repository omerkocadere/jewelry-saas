import { Component, computed, input, viewChild } from '@angular/core';
import { UserProfileDto } from '@core/api/api-client';
import { MenuItem } from 'primeng/api';
import { AvatarModule } from 'primeng/avatar';
import { Menu, MenuModule } from 'primeng/menu';
import { Ripple } from 'primeng/ripple';

/** Avatar button that opens a popup menu — used for the user profile dropdown in
 *  both the topbar (name + chevron shown) and the compact sidebar footer (icon-only). */
@Component({
  selector: 'app-user-avatar-menu',
  imports: [AvatarModule, MenuModule, Ripple],
  templateUrl: './user-avatar-menu.html',
})
export class UserAvatarMenu {
  readonly user = input<UserProfileDto | null>(null);
  /** Rendered avatar label — SessionStore.userInitials, derived separately from the user DTO. */
  readonly initials = input<string | null>(null);
  readonly menuItems = input.required<MenuItem[]>();
  /** Shows the name + chevron next to the avatar. Off for icon-only contexts (compact sidebar footer). */
  readonly showName = input(false);

  private readonly menu = viewChild.required<Menu>('menu');

  /** Icon-only usage still needs an accessible/hover name — DESIGN-SYSTEM.md requires
   *  an aria-label on icon-only interactive elements. */
  protected readonly iconOnlyLabel = computed(() => (this.showName() ? null : (this.user()?.fullName ?? '')));

  protected readonly buttonClass = computed(() =>
    this.showName()
      ? 'flex items-center gap-2.5 px-2 py-1.5 rounded-lg hover:bg-surface-100 cursor-pointer border border-transparent hover:border-surface-200 transition-colors'
      : 'flex items-center p-1.5 rounded-lg hover:bg-surface-100 cursor-pointer border border-transparent hover:border-surface-200 transition-colors',
  );

  protected readonly avatarClass = computed(() =>
    this.initials()
      ? 'bg-linear-to-br from-surface-100 to-surface-300 border border-surface-200/50 text-surface-800 font-semibold shadow-sm shrink-0'
      : 'bg-surface-200 text-surface-600 shrink-0',
  );

  toggle(event: Event): void {
    this.menu().toggle(event);
  }
}
