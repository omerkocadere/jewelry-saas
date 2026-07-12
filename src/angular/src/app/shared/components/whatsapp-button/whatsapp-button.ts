import { Component, computed } from '@angular/core';
import { injectT } from '@core/i18n';
import { TooltipModule } from 'primeng/tooltip';

/** Fixed KuyumSmart support number (wa.me format: country code + number, no leading + or 0). */
const SUPPORT_WHATSAPP_NUMBER = '905523409795';

/** Icon-only WhatsApp support link, rendered in every nav-chrome mode (topbar + compact sidebar footer). */
@Component({
  selector: 'app-whatsapp-button',
  imports: [TooltipModule],
  templateUrl: './whatsapp-button.html',
})
export class WhatsappButton {
  protected readonly t = injectT();

  protected readonly href = computed(
    () =>
      `https://wa.me/${SUPPORT_WHATSAPP_NUMBER}?text=${encodeURIComponent(this.t('app.whatsappSupportMessage'))}`,
  );
}
