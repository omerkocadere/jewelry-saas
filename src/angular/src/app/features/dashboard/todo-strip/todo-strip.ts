import { DOCUMENT, formatNumber } from '@angular/common';
import { Component, computed, inject, input, LOCALE_ID, signal } from '@angular/core';
import type { SalesReportDto, TenantReportDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { mediaQuerySignal } from '@core/utils/media-query.signal';
import { Panel } from 'primeng/panel';
import { buildTodoList, TodoItem, TodoKind, TodoTarget, urgencyOf } from '../todo-items';

/** One icon per kind. */
const KIND_ICON: Record<TodoKind, string> = {
  runningOut: 'pi-exclamation-triangle',
  slowdown: 'pi-chart-line',
  stalled: 'pi-hourglass',
  deadStock: 'pi-box',
  overstocked: 'pi-inbox',
};

/**
 * Colour marks urgency, not kind. An emptying shelf has a deadline; stock that is merely sitting
 * costs money but can wait, and painting it the same amber would teach the reader to skip the
 * colour — the mistake the ranking table's own arrows were fixed for.
 */
const KIND_TONE: Record<TodoKind, string> = {
  runningOut: 'text-accent-warn',
  slowdown: 'text-accent-warn',
  stalled: 'text-muted-color',
  deadStock: 'text-muted-color',
  overstocked: 'text-muted-color',
};

/** The `id` on the section each target scrolls to. Set in `tenant-dashboard.html`. */
const TARGET_ANCHOR: Record<TodoTarget, string> = {
  stock: 'stock-health',
  sales: 'sales-section',
};

/**
 * The first thing on the dashboard: what needs doing, if anything.
 *
 * **It replaces the alert strip rather than joining it.** That strip counted ("4 kategoride stok
 * azalıyor") where this one names, and it stood ungrouped in two different sections. The rule this
 * card is held to — and the reason it earns the top of the page where the strip did not — is four
 * things at once: every line is **specific** (a category, not a count), **ranked** (soonest first),
 * **grouped** (what has a deadline, then what merely ties up money), and **linked** (it lands on the
 * card that explains it). Drop any one and it is a banner again.
 *
 * Grouping is where a three-row cap used to be. That cap was protecting a card that was always
 * open; once it collapses to a single line carrying its count, length costs nothing until someone
 * asks for it, and truncating a list of things to do was only ever a second-best answer.
 *
 * Thresholds and ordering are not here — {@link buildTodoList} owns them and is unit-tested. This
 * component turns a fired item into a sentence, an icon and a link.
 */
@Component({
  selector: 'app-todo-strip',
  // A component host is inline by default, so a vertical margin on it is silently dropped — see
  // `PulseStrip` for the full note. Set here because this is a page section wherever it is placed.
  host: { class: 'block' },
  imports: [Panel],
  templateUrl: './todo-strip.html',
})
export class TodoStrip {
  readonly inventory = input.required<TenantReportDto | null>();
  readonly sales = input.required<SalesReportDto | null>();

  /**
   * Starts closed, every time.
   *
   * The count in the header is the answer to the question the page is opened with — "is there
   * anything" — and it reads without opening anything. Opening is for "which ones". Deliberately not
   * remembered across visits: a strip that reopens itself is a strip that has to be closed again.
   */
  protected readonly collapsed = signal(true);

  protected readonly t = injectT();
  private readonly locale = inject(LOCALE_ID);
  private readonly document = inject(DOCUMENT);

  /** Through the shared helper, which carries the SSR and old-webview fallbacks this needs too. */
  private readonly stillMotion = mediaQuerySignal('(prefers-reduced-motion: reduce)');

  private readonly list = computed(() => buildTodoList(this.inventory(), this.sales()));

  /**
   * Whether there is enough behind the card to say anything at all — including to say that nothing
   * needs doing.
   *
   * "Şu an acil bir şey yok" is a real answer and the most valuable one on a good day, but only from
   * a shop with figures behind it. On a tenant whose first report has not arrived, it would be a
   * claim about data nobody has read.
   */
  protected readonly known = computed(
    () => (this.inventory()?.totalProducts ?? 0) > 0 || this.sales() !== null,
  );

  /**
   * The list split into its two urgency groups, empty groups dropped.
   *
   * Grouped rather than capped: the card starts collapsed, so length costs nothing until it is
   * opened, and a heading separating what has a deadline from what merely ties up money does the
   * job the old three-row cut was reaching for. Order inside a group is left exactly as
   * `buildTodoList` sorted it — soonest first.
   */
  protected readonly groups = computed(() => {
    const rows = this.list().map((item) => ({
      urgency: urgencyOf(item.kind),
      icon: KIND_ICON[item.kind],
      tone: KIND_TONE[item.kind],
      text: this.sentence(item),
      anchor: TARGET_ANCHOR[item.target],
    }));

    return (['urgent', 'later'] as const)
      .map((urgency) => ({ urgency, rows: rows.filter((row) => row.urgency === urgency) }))
      .filter((group) => group.rows.length > 0);
  });

  /** Everything on the list — the one figure the collapsed header carries. */
  protected readonly total = computed(() => this.list().length);

  /**
   * The header count's tone, by the same rule the rows follow: amber only where something has a
   * deadline. A shop whose whole list is stock that has merely been sitting is not having an
   * emergency, and a badge that says otherwise is the amber-everywhere habit this dashboard has
   * already been corrected for twice.
   */
  protected readonly urgent = computed(() =>
    this.list().some((item) => urgencyOf(item.kind) === 'urgent'),
  );

  /**
   * Scrolls to the section that explains a row.
   *
   * **A button and an explicit scroll, not `href="#id"`.** The plain anchor was tried and does not
   * work here: the router takes the fragment, `withViewTransitions` re-renders on the way through,
   * and the target — which lives inside the inventory half's `@if` — is torn down and rebuilt while
   * the browser is still looking for it. The page ended up at `/home#stock-health` without moving.
   * Configuring `anchorScrolling` globally would not fix the race and would change navigation for
   * every route to serve one card. This is an in-page action rather than navigation, so it takes the
   * element it wants directly, at a moment it is guaranteed to exist.
   */
  protected scrollTo(anchor: string): void {
    const target = this.document.getElementById(anchor);

    target?.scrollIntoView({ behavior: this.stillMotion() ? 'auto' : 'smooth', block: 'start' });
  }

  /**
   * One line per item, with its figures formatted for the reader's locale.
   *
   * The name rides in as an interpolation rather than being concatenated on, so a language that puts
   * it elsewhere in the sentence can. `months` is given one decimal: the difference between 0.3 and
   * 1.4 months is the difference between this week and next month, and rounding it to whole months
   * would collapse every urgent row to "0".
   */
  private sentence(item: TodoItem): string {
    const params: Record<string, string> = { name: item.label ?? '' };

    for (const [key, value] of Object.entries(item.params)) {
      params[key] = formatNumber(value, this.locale, key === 'months' ? '1.0-1' : '1.0-0');
    }

    return this.t(`reports.todo.${item.kind}`, params);
  }
}
