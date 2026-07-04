import { Component, model } from '@angular/core';
import { injectT } from '@core/i18n';
import { DrawerModule } from 'primeng/drawer';

/**
 * The "?" help drawer of the create page — a compact, always-reachable guide instead of an onboarding tour
 * (tours interrupt and get skipped; a drawer is read on demand and never blocks work). Five short sections:
 * how it works, how to shoot a good source photo (the single biggest output-quality lever — the A/B-1
 * lesson), what the image types are, the two variety modes, and how credits behave. Pure presentation;
 * all copy lives in i18n.
 */
@Component({
  selector: 'app-ai-studio-guide',
  imports: [DrawerModule],
  templateUrl: './ai-studio-guide.html',
})
export class AiStudioGuide {
  /** Two-way visibility — the host's "?" header button opens it. */
  readonly visible = model(false);
  protected readonly t = injectT();

  /** Image types: reuse the chip labels so the guide teaches the exact words the UI uses. */
  protected readonly roles = [
    { icon: 'pi-star', key: 'Main' },
    { icon: 'pi-search-plus', key: 'Detail' },
    { icon: 'pi-arrows-alt', key: 'Scale' },
    { icon: 'pi-sparkles', key: 'Styled' },
  ] as const;

  protected readonly photoTips = [1, 2, 3, 4, 5] as const;
}
