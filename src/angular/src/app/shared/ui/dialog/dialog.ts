import {
  booleanAttribute,
  Component,
  computed,
  contentChild,
  DOCUMENT,
  inject,
  input,
  model,
  output,
  TemplateRef,
  type Signal,
} from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { injectT } from '@core/i18n';
import { CLOSE_BUTTON_PROPS, injectModalHistory } from '@core/ui';
import { ButtonDirective } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import type { ButtonSeverity } from 'primeng/types/button';
import { DialogEscapeGuard } from './dialog-escape-guard.directive';
import { DialogHeader } from './dialog-header';
import { DialogSubmitShortcut } from './dialog-submit-shortcut.directive';

/**
 * Every dialog in the app, and the only place `p-dialog` appears. The centred alert/confirm panel
 * (`AlertDialog`) is not a second one — it is a layout built on this component, passing `headerless`
 * and owning the panel's inside while everything about being a dialog stays here.
 *
 * PrimeNG's defaults run against everything this app wants — `draggable` and `resizable` default to
 * **true**, `modal` to **false** — so a plain `<p-dialog>` has to opt out of three things before it
 * behaves. Nothing errors when one is forgotten, it just quietly behaves differently, and it had:
 * 5 of 23 dialogs were draggable and 11 were resizable, none of them deliberately. Add the header
 * (two designs), the width (`styleClass` in eleven, `[style]` in twelve) and the Back button (wired
 * in some, not others), and no two dialogs were the same.
 *
 * A directive could not fix it — it cannot write another component's `input()`, and PrimeNG has no
 * global default-props config (`providePrimeNG` covers ripple, zIndex, `pt`, translation; `pt`
 * reaches inner DOM, not inputs). So the house rules live here, in a component, where they are not
 * defaults to be overridden but simply the way a dialog is:
 *
 * - modal, never draggable, never resizable
 * - the backdrop is not a button — an accidental click outside cannot discard typed input
 * - one header (`DialogHeader`), one width vocabulary (Tailwind `max-w-*` over `w-full`)
 * - **every dialog closes the same four ways**: the X, Escape, Back, and the footer's Cancel
 * - `busy` locks all four at once ({@link DialogEscapeGuard} covers Escape), and nothing else does
 * - `dismissable` opts a single dialog out of Escape only — the X, Back and Cancel stay open, so it
 *   cannot recreate the trap `busy` avoids. Escape is the one gesture a stray keypress fires by
 *   accident on a form full of typed data; the other three are deliberate clicks and stay available
 *   on every dialog. Ten of twenty-one used to have a `dismissable="false"` that took the X and
 *   Escape both, with no rule for which ten and no comment saying why — that shape is gone.
 *
 * ```html
 * <app-dialog [(visible)]="visible" [title]="t('store.editTitle')" [editMode]="true"
 *             [busy]="form().submitting()" width="max-w-lg">
 *   …fields…
 *   <ng-template #dialogFooter>…</ng-template>
 * </app-dialog>
 * ```
 */
@Component({
  selector: 'app-dialog',
  imports: [
    Dialog,
    DialogEscapeGuard,
    DialogSubmitShortcut,
    DialogHeader,
    ButtonDirective,
    NgTemplateOutlet,
  ],
  templateUrl: './dialog.html',
})
export class AppDialog {
  protected readonly closeButtonProps = CLOSE_BUTTON_PROPS;

  protected readonly t = injectT();
  private readonly document = inject(DOCUMENT);

  readonly visible = model.required<boolean>();

  constructor() {
    // Back is one of the four exits and answers to the same rule: it closes, unless an operation is
    // in flight. Returning false there re-arms it instead of spending the press on nothing.
    //
    // In the constructor rather than a field: `injectModalHistory` hands back the signal it was
    // given, which only helps when wrapping one inline, and a field holding that return reads as
    // state this class does not have.
    injectModalHistory(this.visible, () => {
      if (this.busy()) return false;
      this.visible.set(false);
      return true;
    });
  }

  readonly title = input.required<string>();
  readonly subtitle = input<string>();

  /** Overrides what `editMode` would pick. Required on a dialog that is neither create nor edit. */
  readonly icon = input<string>();
  /** Picks the icon when none is given: a pencil for edit, a plus for create. */
  readonly editMode = input(false);

  /**
   * The width ceiling, as a Tailwind `max-w-*` token — the vocabulary `docs/DESIGN-SYSTEM.md`
   * already uses. `w-full` sits under it, so the phone gets the full gutter-to-gutter width and the
   * token only caps how far the panel may grow. A fixed pixel width would be wider than a phone.
   */
  readonly width = input('max-w-lg');

  /**
   * A height the panel keeps, as a Tailwind `h-*` token — for a dialog whose content changes length
   * under the user. A dialog of tabs is as tall as the tab that is open, so it jumped at every tab;
   * given a height it stays put and PrimeNG scrolls the content inside, the header where it was.
   *
   * Unset, the panel is as tall as what it holds, which is right for every form. PrimeNG caps the
   * panel at 90% of the viewport either way, so a token taller than a phone is simply the cap there.
   */
  readonly height = input<string>();

  /**
   * An operation is in flight. Locks **every** exit — the X, Escape, Back and the footer's Cancel —
   * until it finishes.
   *
   * All four, because a half-locked dialog is worse than either extreme: a create that is closed
   * before its response comes back leaves the user with no idea whether it landed, and the obvious
   * next move is to fill the form in again. Two products.
   *
   * The lock is bounded by {@link REQUEST_TIMEOUT_MS} — silence past that fails the request and
   * releases it. Without that guarantee this would be a trap, and it was: `dismissable="false"`
   * plus `busy` used to leave a dialog with no way out at all.
   */
  readonly busy = input(false);

  /**
   * `false` blocks Escape, independent of `busy` — the one exit worth an opt-out on a dialog full of
   * typed data, since it is the one a stray keypress fires by accident. The X, Back and Cancel are
   * deliberate clicks and are unaffected, which is what keeps this from being the old
   * `dismissable="false"`: that one also took the X, and combined with `busy` left no exit at all.
   *
   * Default `true`. Set `false` only where losing typed input to one keypress is a real cost —
   * `product-form-dialog` today.
   */
  readonly dismissable = input(true);

  /**
   * Whether opening moves focus into the panel. Off only where a keystroke means something other
   * than typing — the transfer dialog reads a barcode scanner, and a focused input would swallow it.
   */
  readonly autofocus = input(true);

  /**
   * Drops the header bar and lets the content own the panel edge to edge — what `AlertDialog` is
   * built from, and the only reason this input exists. `title` still has to be given: with no header
   * element to point at, it becomes the panel's accessible name instead of its visible one.
   *
   * Not PrimeNG's `headless`, which is a template slot for replacing the whole panel.
   */
  readonly headerless = input(false, { transform: booleanAttribute });

  /**
   * The `id` of the `<form>` in the body. Setting it renders the standard Cancel + Submit footer, so
   * a form dialog does not write one.
   *
   * Six dialogs had written the identical pair by hand, and it had already drifted: `[outlined]`
   * against `variant="outlined"`, the wrapping `<div class="flex justify-end gap-2">` present in
   * five and missing in the sixth, and the spinner swap
   * (`[class]="busy() ? 'pi-spinner pi-spin' : icon"`) copied out sixteen times. The submit button
   * is projected outside the `<form>` — PrimeNG's footer is a sibling of the content — so `form=`
   * is what associates the two, which is the whole reason this needs the id rather than a callback.
   *
   * A dialog whose body is not a form gives {@link submitLabel} without this and listens to
   * {@link submitAction}; only `<ng-template #dialogFooter>` is left for a footer that is not this shape.
   */
  readonly submitFor = input<string>();
  /** Also the switch that turns the standard footer on for an action dialog — see {@link submitAction}. */
  readonly submitLabel = input<string>();
  readonly submitIcon = input('pi-check');
  readonly submitSeverity = input<ButtonSeverity>();
  /** An extra reason the submit cannot run — a seat limit, an unpicked target. `busy` is separate. */
  readonly submitDisabled = input(false);
  /**
   * The leave button's words; "İptal" when none is given. A dialog whose submit is itself a cancel names it "Vazgeç"
   * (`confirm.keepIt`): "İptal" beside "Siparişi iptal et" asks the jeweler which one cancels.
   */
  readonly cancelLabel = input<string>();

  /**
   * The confirm click on a dialog with no `<form>` — a picker, a destructive confirm. Such a dialog used
   * to be forced onto `<ng-template #dialogFooter>` purely because `submitFor` needs a form id, and each
   * one then hand-wrote the Cancel + Submit pair: three of them do today, one already missing `busy` and
   * so leaving the X, Escape and Back live during a write. Giving the same footer a callback path removes
   * the reason to hand-write it. Fires only when `submitFor` is unset; a form dialog submits its form.
   */
  readonly submitAction = output<void>();

  /**
   * The panel has finished animating out — whatever closed it, and after the animation, not when
   * `visible` flips. That is the moment to drop content the dialog owns; dropping it on `visible`
   * empties the panel in front of the user for the length of the close.
   */
  readonly opened = output<void>();
  readonly closed = output<void>();

  /**
   * The caller's footer, as `<ng-template #dialogFooter>`. Forwarded through an outlet rather than
   * `<ng-content>`: PrimeNG destroys and re-creates its footer slot on every open, and projected
   * nodes are fragile in exactly that case — `AlertDialog`'s spec covers the same forwarding.
   *
   * `dialogFooter` and not `footer`, because a `p-table` inside the dialog body declares its own
   * `<ng-template #footer>` and the query would take whichever came first.
   */
  protected readonly footerTemplate: Signal<TemplateRef<unknown> | undefined> =
    contentChild<TemplateRef<unknown>>('dialogFooter');

  protected readonly closable = computed(() => !this.busy());

  /** What actually gates Escape: `closable` (busy) always blocks it; `dismissable=false` blocks it
   *  too, independent of busy. Passed to {@link DialogEscapeGuard} rather than left for it to infer
   *  from `dialog.closable()`, which has no way to see `dismissable` — that signal is PrimeNG's own,
   *  bound one level up from `[closable]="closable()"`. */
  protected readonly escapable = computed(() => this.closable() && this.dismissable());

  /** Swaps the submit icon for a spinner — the app's one busy-button idiom, in one place. */
  protected readonly submitIconClass = computed(() =>
    this.busy() ? 'pi pi-spinner pi-spin' : `pi ${this.submitIcon()}`,
  );

  /** The standard footer serves both shapes: a form dialog (`submitFor`) and an action dialog, which is
   *  identified by having a label but no form. */
  protected readonly showStandardFooter = computed(
    () => !!this.submitFor() || !!this.submitLabel(),
  );

  /** `submit` only associates with a form; without one the button must not submit an enclosing form. */
  protected readonly submitType = computed(() => (this.submitFor() ? 'submit' : 'button'));

  /** A form dialog's button submits through `form=`; an action dialog has nothing to submit, so the
   *  click is the signal. Kept out of the template so the branch is not a binding expression. */
  protected onSubmit(): void {
    if (!this.submitFor()) this.submitAction.emit();
  }

  /** Whether the footer's submit button can be pressed right now — the one rule the button and the
   *  shortcut share, so the chord never does what the disabled button would refuse. */
  protected readonly canSubmit = computed(
    () => this.showStandardFooter() && !this.busy() && !this.submitDisabled(),
  );

  /** What Ctrl+Enter runs, or `null` while the button is not pressable. A form dialog goes through
   *  `requestSubmit`, not `submit`, so validation and the form's own submit handler both run. */
  protected readonly submitShortcut = computed(() => {
    if (!this.canSubmit()) return null;
    const formId = this.submitFor();
    return formId
      ? () => (this.document.getElementById(formId) as HTMLFormElement | null)?.requestSubmit()
      : () => this.submitAction.emit();
  });

  /** The chord as the user's keyboard names it: ⌘ on a Mac, Ctrl elsewhere. */
  protected readonly shortcutKey = /Mac|iPhone|iPad/.test(globalThis.navigator?.platform ?? '')
    ? '⌘'
    : 'Ctrl';

  /** `overflow-hidden` only when headerless: there the content reaches the panel's rounded corners
   *  and would otherwise square them off. */
  protected readonly panelClass = computed(() =>
    ['w-full', this.width(), this.height(), this.headerless() ? 'overflow-hidden' : undefined]
      .filter(Boolean)
      .join(' '),
  );

  /**
   * Dialog always emits `aria-labelledby`, but the element carrying that id only renders inside its
   * own `@if (showHeader())`. Headerless, it points at nothing and leaves the modal unnamed, and
   * there is no `ariaLabel` input to use instead — so the dead reference is dropped and the name
   * comes from `title` directly.
   */
  protected readonly passThrough = computed(() =>
    this.headerless() ? { root: { 'aria-labelledby': null, 'aria-label': this.title() } } : {},
  );
}
