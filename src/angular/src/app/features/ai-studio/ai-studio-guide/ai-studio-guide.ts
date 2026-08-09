import { Component, model } from '@angular/core';
import { injectT } from '@core/i18n';
import { DrawerScrollBlocker, injectModalHistory } from '@core/ui';
import { DrawerModule } from 'primeng/drawer';

/**
 * The "?" help drawer of the create page — a compact, always-reachable guide instead of an onboarding tour
 * (tours interrupt and get skipped; a drawer is read on demand and never blocks work). Four short sections:
 * how it works, how to shoot a good source photo (the single biggest output-quality lever — the A/B-1
 * lesson), what a generated set of variations gives you, and how credits behave. There is no
 * "variety mode" section any more — the engine always plans a purpose-built set itself (design spec §6);
 * the user only ever chooses a creative direction and, optionally, a free-text sentence. Pure presentation;
 * all copy lives in i18n.
 */
@Component({
  selector: 'app-ai-studio-guide',
  imports: [DrawerModule, DrawerScrollBlocker],
  templateUrl: './ai-studio-guide.html',
})
export class AiStudioGuide {
  /** Two-way visibility — the host's "?" header button opens it. */
  readonly visible = model(false);
  protected readonly t = injectT();

  constructor() {
    // Back closes this drawer — see {@link injectModalHistory}.
    injectModalHistory(this.visible);
  }

  protected readonly photoTips = [1, 2, 3, 4, 5] as const;
}
