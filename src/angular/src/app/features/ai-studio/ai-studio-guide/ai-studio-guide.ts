import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectT } from '@core/i18n';
import { GuideDrawer } from '@shared/ui';

/**
 * How to photograph a piece so the render keeps it — the create page's guide.
 *
 * <p><b>Content only.</b> The drawer itself is {@link GuideDrawer}: this screen arrived at that shape
 * first and then kept its own copy of it — the same `position`, `blockScroll`, `styleClass`, close
 * icon, scroll blocker and back-button handling, written twice. Twelve screens got the shared shell
 * and this one got a clone, so the next drawer-width or back-button fix would have landed on twelve of
 * thirteen. The words stay here; the box does not.</p>
 *
 * <p><b>Its topics are projected rather than listed.</b> `GuideDrawer`'s `sections` input renders a
 * heading and a paragraph, which is what a guide about a *figure* needs. These are shooting
 * instructions: each is a short list, and the last one carries a link. Projecting them keeps the
 * drawer's abstraction honest instead of widening it until it can express anything.</p>
 *
 * <p><b>The trigger is labelled, and that is the point.</b> A "?" is found by whoever goes looking;
 * this is advice a jeweler does not know they need until their silver comes back blown out. See
 * `GuideDrawer.label`.</p>
 *
 * <para>The "how it works" section is deliberately gone: three steps that restate the three visible
 * controls on the page behind them earned nothing, and every line it occupied pushed the shooting
 * advice — the only part a jeweler cannot work out by looking — below the fold.</para>
 *
 * <para>Order is by how much each one moves the output. Angle leads because it is the only one the
 * jeweler has to DECIDE rather than merely do well: both angle clauses in <c>DirectionComposer</c>
 * anchor every frame to the piece's own photograph and forbid inventing geometry it does not show, so
 * the shot angle IS the output angle for every render and every variation. Permanence is not what
 * makes it first — the intro states once that nothing about the piece is recoverable downstream, and
 * repeating that per section is the patch this ordering exists instead of.</para>
 */
@Component({
  selector: 'app-ai-studio-guide',
  imports: [GuideDrawer, RouterLink],
  templateUrl: './ai-studio-guide.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AiStudioGuide {
  protected readonly t = injectT();

  /**
   * Whether to show the way to the credit page at all.
   *
   * Required rather than defaulted: the rule is the host's (the tab is TenantAdmin-only, so a
   * StockOfficer's click would land on a guard), and a default here would be a second, silent answer to
   * a question this drawer cannot see the inputs for.
   */
  readonly canOpenCreditPage = input.required<boolean>();

  // Deliberately NOT a per-type prescription list. An earlier version named a shot angle for rings, necklaces,
  // earrings and bracelets, which reads as "any other angle is wrong" — and that is false: a ring shot upright
  // is the standard hero for a solitaire, it just trades the band for the stone's face. Nothing downstream
  // breaks at any angle. What IS true, and what a jeweler cannot guess, is that the output angle IS the input
  // angle: the composer anchors every frame to the piece's own photograph and will not invent geometry it does
  // not show. So the section states the consequence and leaves the choice alone, with 45° offered only as a
  // default for whoever has no opinion.
  // Three parallel facts, so three bullets. The first one used to be a lead paragraph, which read as a second
  // heading under the section title — it is not a general rule the others specialise (contrast the metal
  // section, where the intro genuinely governs the three lines beneath it), just the most important fact.
  protected readonly angleTips = ['Matches', 'Hidden', 'Default'] as const;

  // The boundary is SATURATION, not a colour name. This listed "white or light grey", then "white, off-white,
  // warm grey, light grey" — both send a jeweler hunting for a specific surface, and beige or pale sand are
  // perfectly fine. The background is removed anyway; its only two jobs are separating the piece cleanly and
  // not tinting the metal. A vivid ground does tint it (the piece is a mirror, and the metal colour read from
  // this photo is locked for the whole render — the reason white balance is code-owned), a dark one makes the
  // phone raise exposure and blows the metal out. Everything pale and muted is in.
  //
  // One metal-specific fact survives as the single bullet, because it is the one that actually bit: white gold
  // and silver sit at the same tonal value as paper white, so their edges and the chain vanish on it. Yellow
  // gold is darker than white and has no such problem — which is why a per-metal list of three was two lines
  // of noise around one real exception.
  protected readonly metalTips = ['White'] as const;

  // Light HARDNESS was the rule this guide never had, and its absence is what produced blown-out silver in
  // daylight: polished metal is a mirror, so direct sun records as clipped white hotspots no matter what the
  // background is. Hardness first, then colour (mixed sources leave a cast no white balance can undo, and the
  // metal colour detected from this photo is locked for the whole render).
  //
  // Stated as two bans on the light already in the room, never as a light to go find. A reference for an edit
  // has to be bright and evenly lit, so window-side or open shade — the studio answer — is the wrong advice
  // here, and naming it even to wave it off teaches a jeweler it was an option.
  protected readonly lightTips = [1, 2, 3] as const;

  // What is left of the original list. Every tip has to be something a shop owner can do while holding a phone
  // — the ones that needed a rig (fold a white card around the piece, add a black card so silver keeps its
  // edge) are correct and stay cut, because a jeweler photographing stock will not build a setup per item. The
  // light box is the one purchase worth naming: it replaces all of them at once. "One piece in the frame" is
  // folded into the framing tip rather than standing alone — same subject, and length is what stops this
  // drawer being read.
  protected readonly photoTips = [1, 2, 3] as const;
}
