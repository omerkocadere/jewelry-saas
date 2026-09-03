import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { injectT } from '@core/i18n';
import { CLOSE_BUTTON_PROPS, DrawerScrollBlocker, injectModalHistory } from '@core/ui';
import { ButtonDirective } from 'primeng/button';
import { DrawerModule } from 'primeng/drawer';

/**
 * The "?" in a screen's header — what this screen is for, read on demand.
 *
 * <p><b>A drawer rather than an onboarding tour.</b> Tours interrupt the one thing the user came to
 * do and get dismissed on the first run, taking their content with them; a drawer is still there in
 * six months when somebody finally asks what a figure means.</p>
 *
 * <p><b>Text comes from i18n, never from the call site</b> — the rule {@link Explain} already
 * follows, for the same reason: a screen cannot quietly ship a Turkish sentence a German user will
 * read. One {@link key} resolves the heading, the opening line, and every section beneath it.</p>
 *
 * <p><b>The shell is shared; the words are not.</b> Sixteen screens wrote out the same four-line
 * `section / h3 / p` block once per topic — sixty-five of them — and a seventeenth kept an entire
 * second copy of the drawer itself. There is no useful abstraction over *what a screen does*, which is
 * why the copy stays in i18n per screen; the shell is the part that is simply wrong when it differs.</p>
 *
 * @example A guide of plain topics — the ordinary case.
 * ```html
 * <app-guide-drawer key="vaultPosition.guide" [sections]="['scale', 'cost', 'unit']" />
 * ```
 * resolves `vaultPosition.guide.title`, `.intro`, then `.scaleTitle` / `.scaleBody` and so on.
 *
 * @example A guide whose topics carry more than a paragraph, projecting its own sections.
 * ```html
 * <app-guide-drawer key="aiStudio.guide" [label]="t('aiStudio.guide.open')">
 *   <section>…</section>
 * </app-guide-drawer>
 * ```
 */
@Component({
  selector: 'app-guide-drawer',
  imports: [ButtonDirective, DrawerModule, DrawerScrollBlocker],
  templateUrl: './guide-drawer.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GuideDrawer {
  protected readonly t = injectT();
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  /** The i18n prefix. `{key}.title` heads the drawer; `{key}.intro` opens it. */
  readonly key = input.required<string>();

  /**
   * The topics, in reading order. Each resolves `{key}.{section}Title` and `{key}.{section}Body`.
   *
   * <p>A plain array rather than one entry per `<section>` tag, so a screen whose guide depends on the
   * reader — the earnings topics a seller must not be shown — builds it in a `computed()` and the
   * template keeps no opinion about who is looking.</p>
   *
   * <p>A guide whose topics need more than a paragraph — a list, a link — projects them as content
   * instead and leaves this empty. The two combine: projected sections follow these.</p>
   */
  readonly sections = input<readonly string[]>([]);

  /**
   * Names the trigger instead of leaving it a bare icon.
   *
   * <p><b>Two kinds of guide, not a per-screen style.</b> A guide that answers "what is this figure"
   * is found when somebody goes looking, and an icon in the header is the whole of what it needs. A
   * guide that carries advice the user does not yet know they want — how to photograph a ring so the
   * render keeps its stones — has to say so, or it is never opened once.</p>
   *
   * <p>Mobile-first: the label is what survives at 375&nbsp;px and the icon is what drops, because the
   * word is the part that does the announcing. Never the reverse.</p>
   */
  readonly label = input<string | null>(null);

  /** What the drawer is headed with, and what an unlabelled trigger announces to a screen reader. */
  protected readonly title = computed(() => this.t(`${this.key()}.title`));

  protected readonly intro = computed(() => this.t(`${this.key()}.intro`));

  protected readonly resolved = computed(() =>
    this.sections().map((section) => ({
      section,
      title: this.t(`${this.key()}.${section}Title`),
      body: this.t(`${this.key()}.${section}Body`),
    })),
  );

  /**
   * Open state.
   *
   * <p>Private, because the trigger lives here: no screen has to hold a signal to open its own guide,
   * and an input nothing binds is surface that drifts. A `model()` is one line away the day a screen
   * genuinely needs to open this from somewhere else — an empty state pointing at it, say.</p>
   */
  protected readonly visible = signal(false);

  constructor() {
    // Back closes the drawer instead of leaving the screen behind it. Without this, a phone user
    // reading the guide taps back once and loses the page they were trying to understand.
    injectModalHistory(this.visible);
  }
}
