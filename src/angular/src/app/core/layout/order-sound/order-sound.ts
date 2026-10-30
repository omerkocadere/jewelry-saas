import { Component, inject } from '@angular/core';
import { injectT } from '@core/i18n';
import { OrderArrivals } from '@core/services/order-arrivals';
import { ButtonDirective } from 'primeng/button';

/**
 * The switch for the order panel's "cıng", beside the bell. The ring is the site's — it sounds on whatever page is
 * open, for a user of a tenant with the order panel — so its switch is in the topbar, where every page has one, and
 * not only on the order list. Drawn for such a session alone; for any other it is nothing.
 *
 * <p>Injecting {@link OrderArrivals} here is also what starts the service: the shell is the one thing that is always
 * on screen once someone is signed in, and a service nobody has asked for opens no stream.</p>
 */
@Component({
  selector: 'app-order-sound',
  imports: [ButtonDirective],
  template: `
    @if (arrivals.available()) {
      <!-- The button's whole content is an icon, so its name is stated. "On" is the warn colour and the loud
           glyph both: colour alone does not carry it. -->
      <button
        pButton
        type="button"
        iconOnly
        size="large"
        rounded
        severity="secondary"
        variant="text"
        [attr.aria-label]="t('orderTracking.sound.label')"
        [attr.aria-pressed]="arrivals.soundOn()"
        (click)="arrivals.toggleSound()"
      >
        <i
          [class]="
            arrivals.soundOn()
              ? 'pi pi-volume-up text-accent-warn text-lg'
              : 'pi pi-volume-off text-lg'
          "
          aria-hidden="true"
        ></i>
      </button>
    }
  `,
})
export class OrderSound {
  protected readonly arrivals = inject(OrderArrivals);
  protected readonly t = injectT();
}
