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

  // Ordered by how much each one moves the output, and every tip has to be one thing a shop owner can do while
  // holding a phone — the ones that needed a setup (fold white card around the piece, add a black card so
  // silver keeps its edge) were correct and got cut anyway, because a jeweler photographing stock will not
  // build a rig per item. What survived: shoot close (a distant piece has no detail for the render to keep),
  // shoot on white or light grey (a dark surface makes the phone raise exposure and blow the metal out; white
  // metal mirrors a pure-white ground from every side and loses its edges, so tip 2 names grey for that case —
  // it is the one negative-fill lesson that needs no rig), one kind of light (mixed lamps leave a cast no
  // white balance can undo, and the metal colour detected here is locked for the whole render), and a point
  // light for stones (a diffuse room gives facets nothing to flash from).
  protected readonly photoTips = [1, 2, 3, 4, 5, 6] as const;
}
