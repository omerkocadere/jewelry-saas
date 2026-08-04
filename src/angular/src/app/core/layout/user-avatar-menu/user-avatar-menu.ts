import { booleanAttribute, Component, computed, input } from '@angular/core';
import type { UserProfileDto } from '@core/api/models';
import { ThemeSwitcher } from './theme-switcher/theme-switcher';
import { MenuItem } from 'primeng/api';
import { Avatar } from 'primeng/avatar';
import { Menu } from 'primeng/menu';
import { Ripple } from 'primeng/ripple';
import { Tooltip } from 'primeng/tooltip';

/** Avatar button that opens a popup menu — used for the user profile dropdown in
 *  both the topbar (name + chevron shown) and the compact sidebar footer (icon-only). */
@Component({
  selector: 'app-user-avatar-menu',
  imports: [Avatar, Menu, Ripple, ThemeSwitcher, Tooltip],
  templateUrl: './user-avatar-menu.html',
})
export class UserAvatarMenu {
  readonly user = input<UserProfileDto | null>(null);
  /** Rendered avatar label — SessionStore.userInitials, derived separately from the user DTO. */
  readonly initials = input<string | null>(null);
  readonly menuItems = input.required<MenuItem[]>();
  /** Shows the name + chevron next to the avatar. Off for icon-only contexts (compact sidebar footer). */
  readonly showName = input(false, { transform: booleanAttribute });

  /** The button's accessible name in *both* modes. With `showName` the visible first/last name
   *  block is `hidden sm:block`, so below the `sm` breakpoint the button would otherwise be
   *  announced as the two-letter initials alone. `null` rather than `''` — an empty `aria-label`
   *  still renders the attribute, and AXE reads that as a missing accessible name. */
  protected readonly accessibleName = computed(() => this.user()?.fullName ?? null);

  /** Only the emphasis differs between the initials badge and the placeholder; every layout class
   *  the two share stays on the element in the template. No gradient: DESIGN-SYSTEM.md principle 2
   *  puts depth in the shadow, and a numbered palette stop can't follow the colour scheme — a fixed
   *  light fill under `text-color` would lose its contrast the moment the theme flips to dark. */
  protected readonly avatarClass = computed(() =>
    this.initials()
      ? 'bg-emphasis border border-surface text-color font-semibold shadow-sm'
      : 'bg-emphasis text-muted-color',
  );
}
