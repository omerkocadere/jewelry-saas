import { Location, NgTemplateOutlet } from '@angular/common';
import {
  booleanAttribute,
  ChangeDetectionStrategy,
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

const ROW_BASE = 'flex flex-col items-start justify-between gap-3';
const ACTIONS_BASE = 'flex flex-wrap items-center gap-2 w-full mt-2';

/**
 * The title block every screen opens with, and the one place the shape of a header is decided.
 *
 * <p><b>Its action row is a row of buttons of one shape.</b> Same size, same radius, sitting on one
 * centre line; only fill and severity vary — filled for the one thing the screen is for, outlined
 * secondary for everything else, the "?" included. A borderless control beside an outlined one reads
 * as a different kind of thing, which is what the row looked like when the guide trigger and the
 * export button each picked their own dress.</p>
 */
@Component({
  selector: 'app-page-header',
  imports: [NgTemplateOutlet, ButtonDirective, RouterLink],
  templateUrl: './page-header.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class PageHeader {
  private readonly router = inject(Router);
  private readonly location = inject(Location);

  protected readonly t = injectT();

  readonly title = input.required<string>();
  readonly subtitle = input<string>();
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
   * Steps back through history instead, falling back to {@link backTo} when there is nowhere to step.
   *
   * <p>For the screen reachable from more than one place — AI Studio's inspirations, opened from both
   * the create page and the library — where a fixed link strands whoever came from the other one.
   * Everywhere else the parent is a fact about the route and the plain link is the better control.</p>
   */
  readonly preferHistory = input(false, { transform: booleanAttribute });

  /**
   * Viewport at which the title and the actions stop sharing a row. `sm` (default) suits one or two
   * short actions. Pass `lg` when the action row is long enough that sharing a 640px row would squeeze
   * it — the actions then take their own full-width row until 1024px instead of being crushed.
   */
  readonly stackUntil = input<'sm' | 'lg'>('sm');

  /**
   * Only the responsive half varies, and every prefixed class name is written out whole: Tailwind scans
   * source text, so one assembled from a breakpoint variable (`${bp}:flex-row`) is never generated and
   * silently does nothing. The unprefixed half is shared, so the two variants cannot drift apart.
   */
  protected readonly rowClass = computed(
    () =>
      `${ROW_BASE} ${this.stackUntil() === 'lg' ? 'lg:flex-row lg:items-center' : 'sm:flex-row sm:items-center'}`,
  );

  protected readonly actionsClass = computed(
    () =>
      `${ACTIONS_BASE} ${this.stackUntil() === 'lg' ? 'lg:w-auto lg:mt-0' : 'sm:w-auto sm:mt-0'}`,
  );

  protected goBack(fallback: BackTarget): void {
    if (globalThis.history.length > 1) {
      this.location.back();
      return;
    }

    void this.router.navigate(Array.isArray(fallback) ? [...fallback] : [fallback]);
  }
}
