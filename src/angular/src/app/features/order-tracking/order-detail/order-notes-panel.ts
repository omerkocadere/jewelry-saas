import {
  afterNextRender,
  Component,
  computed,
  ElementRef,
  inject,
  Injector,
  input,
  linkedSignal,
  model,
  output,
  untracked,
  viewChild,
} from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import type { OrderChoicesDto, TrackedOrderDetailDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { SIGNAL_FORM, submitToApi } from '@shared/forms';
import { ButtonDirective } from 'primeng/button';
import { Textarea } from 'primeng/textarea';
import { NoteChoices, withNote } from '../note-choices';
import { termsBody } from './order-terms-body';

const NOTE_MAX_LENGTH = 1000;

/** One note as the drawer lists it: what it is called, what it says, and whether the shop wrote it. */
interface Note {
  label: string;
  text: string;
  isShops: boolean;
}

/**
 * Every note of an order in one place, each under its short name: the shop's two — how it is paid, what
 * to do before it ships — and the two the customer wrote in the web shop. Always there, said empty when
 * it is, so the first note never pushes the pieces down.
 *
 * <p><b>The shop's two are edited in place.</b> The pencil turns them into two boxes, each named for what
 * it is for, under the same heading; the customer's two stay read-only beneath. No dialog over the
 * drawer: it is already an overlay, and on a phone a second one is a screen on top of a screen.</p>
 */
@Component({
  selector: 'app-order-notes-panel',
  imports: [ButtonDirective, NoteChoices, SIGNAL_FORM, Textarea],
  template: `
    <section class="flex flex-col gap-2" aria-labelledby="order-notes">
      <div class="flex min-h-8 items-center justify-between gap-2">
        <h3 id="order-notes" class="font-semibold">{{ t('orderTracking.detail.notes') }}</h3>
        @if (!editing() && detail().order.status !== 'Cancelled') {
          <button
            pButton
            type="button"
            size="small"
            severity="secondary"
            [text]="true"
            [iconOnly]="true"
            [disabled]="busy() || saving()"
            [attr.aria-label]="t('orderTracking.notes.edit')"
            (click)="edit()"
          >
            <i class="pi pi-pencil" aria-hidden="true"></i>
          </button>
        }
      </div>

      @if (editing()) {
        <form [formRoot]="notesForm" class="flex flex-col gap-3" (keydown.escape)="cancel($event)">
          <div class="flex flex-col gap-1">
            <label for="ot-notes-payment" class="text-sm font-medium">{{
              t('orderTracking.field.paymentNote')
            }}</label>
            <textarea
              #first
              pTextarea
              id="ot-notes-payment"
              rows="2"
              [autoResize]="true"
              fluid
              [formField]="notesForm.paymentNote"
              [placeholder]="t('orderTracking.notes.paymentHint')"
            ></textarea>
            <app-note-choices
              [choices]="choices()?.paymentNoteChoices ?? []"
              (picked)="addNote('paymentNote', $event)"
            />
            <app-field-error
              [field]="notesForm.paymentNote"
              [label]="t('orderTracking.field.paymentNote')"
            />
          </div>
          <div class="flex flex-col gap-1">
            <label for="ot-notes-order" class="text-sm font-medium">{{
              t('orderTracking.field.note')
            }}</label>
            <textarea
              pTextarea
              id="ot-notes-order"
              rows="2"
              [autoResize]="true"
              fluid
              [formField]="notesForm.note"
              [placeholder]="t('orderTracking.notes.orderHint')"
            ></textarea>
            <app-note-choices
              [choices]="choices()?.orderNoteChoices ?? []"
              (picked)="addNote('note', $event)"
            />
            <app-field-error [field]="notesForm.note" [label]="t('orderTracking.field.note')" />
          </div>
          <app-field-error [field]="notesForm" />
          <div class="flex justify-end gap-2">
            <button
              pButton
              type="button"
              severity="secondary"
              [text]="true"
              [disabled]="saving()"
              (click)="editing.set(false)"
            >
              {{ t('common.cancel') }}
            </button>
            <button pButton type="submit" [disabled]="saving() || busy()">
              <i
                [class]="notesForm().submitting() ? 'pi pi-spin pi-spinner' : 'pi pi-check'"
                aria-hidden="true"
              ></i>
              {{ t('common.save') }}
            </button>
          </div>
        </form>
      }

      @if (shown().length) {
        <dl class="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 text-sm">
          @for (note of shown(); track note.label) {
            <dt class="text-muted-color">{{ note.label }}</dt>
            <dd class="whitespace-pre-line">{{ note.text }}</dd>
          }
        </dl>
      } @else if (!editing()) {
        <p class="text-muted-color text-sm">{{ t('orderTracking.detail.noNotes') }}</p>
      }
    </section>
  `,
})
export class OrderNotesPanel {
  private readonly api = inject(OrderTrackingService);
  private readonly injector = inject(Injector);
  protected readonly t = injectT();

  readonly detail = input.required<TrackedOrderDetailDto>();

  /** The shop's ready-made notes, offered under each box. */
  readonly choices = input<OrderChoicesDto>();

  /** The order is being read again — a save is still on its way back. */
  readonly busy = input(false);

  /** The notes were saved: the drawer reads the order again and tells the list. */
  readonly saved = output<void>();

  /**
   * A change to the order's terms is on its way — these notes or the controls above them. Both send all
   * five values (`termsBody`), so neither sends again until the other's has landed and been read back.
   */
  readonly saving = model(false);

  /**
   * Which order the drawer shows — a `computed`, so the same order read again (a new object after any
   * save in the drawer) is no change to what reads it. A source written as a function would be: a
   * `linkedSignal` re-runs whenever a signal its source reads changes, whatever the source returns.
   */
  private readonly orderId = computed(() => this.detail().order.id);

  /** Another order opened in the drawer closes an edit left open on this one. */
  protected readonly editing = linkedSignal({
    source: this.orderId,
    computation: () => false,
  });

  private readonly firstBox = viewChild<ElementRef<HTMLTextAreaElement>>('first');

  /** Every note that holds something, the shop's own two first. */
  private readonly notes = computed<Note[]>(() => {
    const d = this.detail();
    return [
      {
        label: this.t('orderTracking.field.paymentNote'),
        text: d.order.paymentNote,
        isShops: true,
      },
      { label: this.t('orderTracking.field.note'), text: d.order.note, isShops: true },
      { label: this.t('orderTracking.field.customerNote'), text: d.customerNote, isShops: false },
      { label: this.t('orderTracking.field.giftNote'), text: d.giftNote, isShops: false },
    ].filter((note): note is Note => !!note.text?.trim());
  });

  /** What the list under the heading holds: all of it, or — while the shop's two are boxes — the customer's. */
  protected readonly shown = computed(() =>
    this.editing() ? this.notes().filter((note) => !note.isShops) : this.notes(),
  );

  /**
   * Each opening starts from what the order holds, never from an earlier half-typed draft — and only the
   * opening: the order read again while the boxes are open (a piece moved to a stage) keeps what is typed.
   */
  private readonly draft = linkedSignal({
    source: this.editing,
    computation: () => {
      const order = untracked(() => this.detail().order);
      return { paymentNote: order.paymentNote ?? '', note: order.note ?? '' };
    },
  });

  protected readonly notesForm = form(
    this.draft,
    (path) => {
      maxLength(path.paymentNote, NOTE_MAX_LENGTH);
      maxLength(path.note, NOTE_MAX_LENGTH);
    },
    {
      submission: {
        action: async (field) => {
          const order = this.detail().order;
          const d = this.draft();
          this.saving.set(true);
          const failure = await submitToApi(field, (o) =>
            this.api.updateTrackedOrderTerms(
              order.id,
              termsBody(order, {
                paymentNote: d.paymentNote.trim() || null,
                note: d.note.trim() || null,
              }),
              o,
            ),
          ).finally(() => this.saving.set(false));
          if (failure) return failure;
          this.editing.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );

  /** A ready-made note tapped under its box: added to what the box holds. */
  protected addNote(box: 'paymentNote' | 'note', note: string): void {
    this.draft.update((draft) => ({ ...draft, [box]: withNote(draft[box], note) }));
  }

  /** Opens the boxes and puts the cursor in the first, so typing can start at once. */
  protected edit(): void {
    this.editing.set(true);
    afterNextRender(() => this.firstBox()?.nativeElement.focus(), { injector: this.injector });
  }

  /** Escape lets go of the edit only: the drawer's own Escape would close the whole order. */
  protected cancel(event: Event): void {
    event.stopPropagation();
    this.editing.set(false);
  }
}
