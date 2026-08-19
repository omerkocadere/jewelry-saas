import { booleanAttribute, Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';

/** Fixed KuyumSmart support number (wa.me format: country code + number, no leading + or 0). */
const SUPPORT_WHATSAPP_NUMBER = '905523409795';

/**
 * Icon-only WhatsApp support link. Two placements: inline in the app-shell menubar, or floating
 * bottom-right on the pages that have no menubar to anchor into.
 *
 * There used to be a `size` input as well. It never did anything: all three `size="lg"` call sites
 * also passed `floating`, and `floating` wins in both `linkClass` and `iconClass`, so the `lg`
 * branches were unreachable at every call site in the app.
 */
@Component({
  selector: 'app-whatsapp-button',
  templateUrl: './whatsapp-button.html',
  styleUrl: './whatsapp-button.css',
})
export class WhatsappButton {
  /** Fixed bottom-right placement, for pages with no menubar to anchor into. */
  readonly floating = input(false, { transform: booleanAttribute });

  protected readonly t = injectT();

  protected readonly href = computed(
    () =>
      `https://wa.me/${SUPPORT_WHATSAPP_NUMBER}?text=${encodeURIComponent(this.t('app.whatsappSupportMessage'))}`,
  );

  // The anchor is the button itself. When floating it also anchors the pulse ring (absolute
  // inset-0), so it must establish a positioning context — `fixed` does that; otherwise `relative`.
  protected readonly linkClass = computed(() => {
    const position = this.floating()
      ? 'fixed bottom-4 right-4 sm:bottom-6 sm:right-6 z-50'
      : 'relative';

    const dimensions = this.floating() ? 'w-16 h-16' : 'w-10 h-10';

    const appearance = this.floating()
      ? 'bg-whatsapp hover:bg-whatsapp-hover text-white shadow-lg'
      : 'text-whatsapp hover:bg-whatsapp/20';

    return `${position} ${dimensions} inline-flex items-center justify-center rounded-full ${appearance} transition-colors cursor-pointer`;
  });

  protected readonly iconClass = computed(() =>
    // `relative` keeps the icon above the absolute pulse ring (which paints after non-positioned
    // siblings), so the ring emanates around it instead of washing over it.
    //
    // Two steps above `pi-bell` and `pi-chevron-left` beside it, and deliberately so: those two open
    // something inside the app, this one hands the conversation to WhatsApp, and it is the control
    // people reach for from a phone. The glyph is the whole target — the button paints no fill until
    // hover — so it is sized as a target rather than to match the topbar's rhythm.
    this.floating() ? 'relative pi pi-whatsapp text-3xl' : 'pi pi-whatsapp text-2xl',
  );
}
