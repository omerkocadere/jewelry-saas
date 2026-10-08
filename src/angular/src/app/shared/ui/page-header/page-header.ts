import { Location, NgTemplateOutlet } from '@angular/common';
import {
  booleanAttribute,
  Component,
  computed,
  contentChild,
  inject,
  input,
  TemplateRef,
} from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/** Where a back arrow points — anything `routerLink` accepts. */
export type BackTarget = string | readonly unknown[];

const ROW_BASE = 'flex justify-between gap-3';
const ACTIONS_BASE = 'flex flex-wrap items-center gap-2';

/** Whole class strings per `stackUntil` — see {@link PageHeader.rowClass} for why none is assembled. */
const ROW_CLASS = {
  sm: `${ROW_BASE} flex-col items-start sm:flex-row sm:items-center`,
  lg: `${ROW_BASE} flex-col items-start lg:flex-row lg:items-center`,
  never: `${ROW_BASE} flex-row items-center`,
} as const;
const ACTIONS_CLASS = {
  sm: `${ACTIONS_BASE} w-full mt-2 sm:w-auto sm:mt-0`,
  lg: `${ACTIONS_BASE} w-full mt-2 lg:w-auto lg:mt-0`,
  never: `${ACTIONS_BASE} shrink-0 flex-nowrap`,
} as const;

/**
 * The title block every screen opens with, and the one place the shape of a header is decided.
 *
 * <p><b>Its action row is a row of buttons of one size.</b> Same box, same radius, one centre line;
 * only the dress varies. The one thing the screen is for is filled, everything else, the "?"
 * included, is a `text` button with no border or fill, the way ChatGPT and Claude draw their corner
 * icons. Three outlined or filled 48px boxes in a row is what made a phone header look like a row of
 * tiles.</p>
 *
 * <p>A `tagline` subtitle stays off a phone. It says what the title already says, and on a 667px
 * screen it costs a row the reader scrolls past on every visit. A subtitle that carries data (a
 * customer's name, a category) is not a tagline and always shows.</p>
 */
@Component({
  selector: 'app-page-header',
  imports: [NgTemplateOutlet, ButtonDirective, RouterLink],
  templateUrl: './page-header.html',
})
export class PageHeader {
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly subtitle = input<string>();

  /** The subtitle is a fixed line about the screen, not data — so it is dropped below `sm`. */
  readonly tagline = input(false, { transform: booleanAttribute });
  readonly actionsTemplate = contentChild<TemplateRef<unknown>>('actions');

  /**
   * Where the arrow beside the title goes — the parent this screen hangs under. Omitted, no arrow is
   * drawn.
   *
   * <p><b>Here and not in the actions template.</b> Six screens wrote their own and put it in four
   * different places: two on a row of their own above the header, three on the right among the
   * actions, one of those filled primary. The right-hand row answers "what can I do to this thing",
   * and leaving is not one of those; a back control belongs at the start of the line it leaves.</p>
   *
   * <p>An anchor, so the middle-click and the long-press a link owes the reader still work — a
   * `(click)` handler on a button silently takes both away.</p>
   */
  readonly backTo = input<BackTarget>();

  /**
   * Steps back through history instead, falling back to {@link backTo} when the app has no earlier
   * screen to step to — a link opened cold, or a reload.
   *
   * <p>For the screen reachable from more than one place — AI Studio's inspirations, opened from both
   * the create page and the library; the customer card, opened from five lists — where a fixed link
   * strands whoever came from the other one. Everywhere else the parent is a fact about the route and
   * the plain link is the better control.</p>
   */
  readonly preferHistory = input(false, { transform: booleanAttribute });

  /**
   * Viewport at which the title and the actions stop sharing a row. `sm` (default) suits one or two
   * short actions. Pass `lg` when the action row is long enough that sharing a 640px row would squeeze
   * it — the actions then take their own full-width row until 1024px instead of being crushed. Pass
   * `never` when the actions are icon-only on a phone and fit beside the title. They then sit on the
   * title's own row the way a phone app's corner icons do, and the page saves a row.
   */
  readonly stackUntil = input<'sm' | 'lg' | 'never'>('sm');

  /**
   * Only the responsive half varies, and every prefixed class name is written out whole: Tailwind scans
   * source text, so one assembled from a breakpoint variable (`${bp}:flex-row`) is never generated and
   * silently does nothing. The unprefixed half is shared, so the two variants cannot drift apart.
   */
  protected readonly subtitleClass = computed(() =>
    this.tagline()
      ? 'text-muted-color mt-1 hidden text-sm sm:block'
      : 'text-muted-color mt-1 text-sm',
  );

  protected readonly rowClass = computed(() => ROW_CLASS[this.stackUntil()]);

  protected readonly actionsClass = computed(() => ACTIONS_CLASS[this.stackUntil()]);

  protected goBack(fallback: BackTarget): void {
    if (this.hasEarlierScreen()) {
      this.location.back();
      return;
    }

    void this.router.navigate(Array.isArray(fallback) ? [...fallback] : [fallback]);
  }

  /**
   * Whether this page load has an earlier screen of the app to step back to.
   *
   * <p>The router stamps every entry it creates with a `navigationId` that counts from 1 on each page
   * load, so an id above 1 means the user has moved inside the app. `history.length` cannot say that:
   * it counts entries from before the app too — a new tab's blank page, the site a link was followed
   * from — and stepping back onto one of those leaves the app. A reload starts the count over, which
   * lands on the parent link: the safe side of the same question.</p>
   */
  private hasEarlierScreen(): boolean {
    const state = this.location.getState() as { navigationId?: number } | null;
    return (state?.navigationId ?? 0) > 1;
  }
}
