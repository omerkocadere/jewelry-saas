import { Directive, model, type OnDestroy } from '@angular/core';

/**
 * Reveals something while the element is held, and hides it the moment it is let go.
 *
 * <p><b>No affordance, on purpose.</b> The product screen is the one screen a customer standing at
 * the counter can read, and what this uncovers is the tenant's cost. A button labelled "show cost", or
 * an eye icon, or a pointer cursor, each announces that there is a figure worth asking about. There
 * is nothing to see and nothing to notice: the owner is told the gesture once, and the screen's guide
 * says it.</p>
 *
 * <p><b>Held, not toggled.</b> A toggle can be left on, and the state it is left in is the one a
 * customer leans over to read. Letting go is not a thing anyone has to remember to do.</p>
 *
 * <p><b>One gesture across devices.</b> Pointer events give the finger, the mouse and the pen the
 * same code, so there is one thing to learn rather than one per device. Desktop gets `Alt` as well —
 * holding a mouse button while nothing appears feels broken, and nobody watches a keyboard.</p>
 *
 * <p>The delay is what makes it a hold rather than a tap: 250 ms of contact before anything appears,
 * so scrolling past, or tapping the price to dismiss a keyboard, uncovers nothing. The fade that
 * follows is CSS on the revealed element — by the time it is legible the finger has been down long
 * enough that it was deliberate, and the person holding sees it start while a bystander does not.</p>
 */
@Directive({
  selector: '[appPressToReveal]',
  host: {
    '(pointerdown)': 'hold()',
    '(pointerup)': 'release()',
    '(pointercancel)': 'release()',
    '(pointerleave)': 'release()',
    // Held anywhere on the page: the price is not focusable and giving it focus would put a ring
    // around it, which is the affordance this exists to avoid.
    '(document:keydown)': 'onKey($event, true)',
    '(document:keyup)': 'onKey($event, false)',
    // The window losing focus never fires keyup, so Alt would stay stuck down after alt-tab.
    '(window:blur)': 'release()',
  },
})
export class PressToReveal implements OnDestroy {
  /** True while the gesture is held past the threshold. */
  readonly revealed = model(false, { alias: 'appPressToReveal' });

  private static readonly HoldMs = 250;

  private timer?: ReturnType<typeof setTimeout>;

  protected hold(): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.revealed.set(true), PressToReveal.HoldMs);
  }

  protected release(): void {
    clearTimeout(this.timer);
    this.revealed.set(false);
  }

  /** Navigating away mid-press must not leave a timer that uncovers a figure nobody is holding. */
  ngOnDestroy(): void {
    clearTimeout(this.timer);
  }

  /**
   * Alt, held — and held to the same threshold the finger is.
   *
   * <p><b>The threshold is what makes alt-tab safe.</b> `keydown` fires before the window loses
   * focus, so revealing on the keystroke itself uncovered the cost for as long as the switch took, on
   * the screen a customer is standing in front of. Routed through {@link hold} it never gets there:
   * the blur arrives first and cancels the timer.</p>
   */
  protected onKey(event: KeyboardEvent, down: boolean): void {
    if (event.key !== 'Alt') return;

    if (!down) {
      this.release();
      return;
    }

    // Auto-repeat, where a browser sends one keydown after another while the key is held. Each would
    // restart the timer, and the reveal that is 250 ms away would stay 250 ms away for as long as the
    // key is down.
    if (event.repeat) return;

    // Ignored while typing, or the key uncovers the figure behind whatever dialog is open. `input`
    // and `textarea` are the fields anyone actually types in and neither is contentEditable — testing
    // only that flag left the guard doing nothing at all.
    if (isTyping(event.target)) return;

    this.hold();
  }
}

/** Whether the keystroke belongs to a field somebody is writing in. */
function isTyping(target: EventTarget | null): boolean {
  return (
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    target instanceof HTMLSelectElement ||
    (target instanceof HTMLElement && target.isContentEditable)
  );
}
