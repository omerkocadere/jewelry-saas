import { booleanAttribute, Component, computed, input } from '@angular/core';
import { injectT } from '@core/i18n';

/** Fixed KuyumSmart support number (wa.me format: country code + number, no leading + or 0). */
const SUPPORT_WHATSAPP_NUMBER = '905523409795';

/** Icon-only WhatsApp support link. `sm` fits inline in the app-shell menubar; `lg` is for
 *  standalone floating placements (auth/landing/public product pages with no menubar). */
@Component({
  selector: 'app-whatsapp-button',
  templateUrl: './whatsapp-button.html',
  styleUrl: './whatsapp-button.css',
})
export class WhatsappButton {
  readonly size = input<'sm' | 'lg'>('sm');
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
    let dimensions = 'w-10 h-10';
    if (this.floating()) dimensions = 'w-16 h-16';
    else if (this.size() === 'lg') dimensions = 'w-14 h-14';

    const position = this.floating()
      ? 'fixed bottom-4 right-4 sm:bottom-6 sm:right-6 z-50'
      : 'relative';

    const appearance = this.floating()
      ? 'bg-whatsapp hover:bg-whatsapp-hover text-white shadow-lg'
      : 'text-whatsapp hover:bg-whatsapp/20';

    return `${position} ${dimensions} inline-flex items-center justify-center rounded-full ${appearance} transition-colors cursor-pointer`;
  });

  protected readonly iconClass = computed(() => {
    // `relative` keeps the icon above the absolute pulse ring (which paints after
    // non-positioned siblings), so the ring emanates around it instead of washing over it.
    if (this.floating()) return 'relative pi pi-whatsapp text-3xl';
    return this.size() === 'lg' ? 'pi pi-whatsapp text-2xl' : 'pi pi-whatsapp text-lg';
  });
}
