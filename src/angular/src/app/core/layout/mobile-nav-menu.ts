import { Component, input, output } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { injectT } from '@core/i18n';
import { Ripple } from 'primeng/ripple';
import { TooltipModule } from 'primeng/tooltip';
import { isNavItemExpanded, NAV_ACTIVE_CLASS, NavMenuItem } from './menu-items';

@Component({
  selector: 'app-mobile-nav-menu',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, Ripple, TooltipModule],
  templateUrl: './mobile-nav-menu.html',
  // 'display: contents' makes the host element invisible to the layout engine,
  // so the inner <nav> participates directly in the parent flex/grid container
  // instead of being wrapped by an extra DOM node.
  host: { class: 'contents' },
})
export class MobileNavMenuComponent {
  readonly menuItems = input.required<NavMenuItem[]>();
  readonly expandedItems = input<Set<string>>(new Set());

  readonly itemToggled = output<NavMenuItem>();
  readonly navigated = output<string>();

  readonly t = injectT();
  readonly routerLinkActiveClass = NAV_ACTIVE_CLASS;

  isExpanded(item: NavMenuItem): boolean {
    return isNavItemExpanded(item, this.expandedItems());
  }
}
