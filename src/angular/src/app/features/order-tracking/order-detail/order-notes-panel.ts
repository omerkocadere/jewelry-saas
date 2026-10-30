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
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { listedOptions, NoteChoices, withNote } from '../note-choices';
import { termsBody } from './order-terms-body';

const NOTE_MAX_LENGTH = 1000;

/** One note as the drawer lists it: what it is called, what it says, and whether the tenant wrote it. */
interface Note {
  label: string;
  text: string;
  isTenants: boolean;
}

/**
 * Every note of an order in one place, each under its short name: the tenant's two — how it is paid, picked from
 * its list, and what to do before it ships — the gift note, and the customer's own from the web shop. Always there,
 * said empty when it is, so the first note never pushes the pieces down.
 *
 * <p><b>The tenant's notes are edited in place.</b> The pencil turns them into boxes, each named for what it is for,
 * under the same heading — a WhatsApp order's gift note with them, typed by the tenant. A web order's gift note and the
 * customer's note are what the customer wrote in the web shop, and stay read-only beneath. No dialog over the
 * drawer: it is already an overlay, and on a phone a second one is a screen on top of a screen.</p>
 */
@Component({
  selector: 'app-order-notes-panel',
  imports: [ButtonDirective, NoteChoices, Select, SIGNAL_FORM, Textarea],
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
            <!-- Picked from the tenant's list, never typed: the order list filters by it exactly. -->
            <p-select
              inputId="ot-notes-payment"
              [formField]="notesForm.paymentNote"
              [options]="paymentNoteOptions()"
              optionLabel="name"
              optionValue="name"
              [showClear]="true"
              fluid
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
              #first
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
              (picked)="addNote($event)"
            />
            <app-field-error [field]="notesForm.note" [label]="t('orderTracking.field.note')" />
          </div>
          <!-- A WhatsApp order's gift note is the tenant's, edited here with the others; a web order's is what the
               customer wrote in the web shop, and stays read-only below. -->
          @if (detail().isManual) {
            <div class="flex flex-col gap-1">
              <label for="ot-notes-gift" class="text-sm font-medium">{{
                t('orderTracking.field.giftNote')
              }}</label>
              <textarea
                pTextarea
                id="ot-notes-gift"
                rows="1"
                [autoResize]="true"
                fluid
                [formField]="notesForm.giftNote"
              ></textarea>
              <app-field-error
                [field]="notesForm.giftNote"
                [label]="t('orderTracking.field.giftNote')"
              />
            </div>
          }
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

  /** The tenant's ready-made notes, offered under each box. */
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

  /** The payment note's choices: the tenant's list, alphabetical — and the note the order holds, kept. */
  protected readonly paymentNoteOptions = computed(() =>
    listedOptions(
      this.choices()?.paymentNoteChoices ?? [],
      this.detail().order.paymentNote ?? null,
    ),
  );

  /** Every note that holds something, the tenant's own first. */
  private readonly notes = computed<Note[]>(() => {
    const d = this.detail();
    return [
      {
        label: this.t('orderTracking.field.paymentNote'),
        text: d.order.paymentNote,
        isTenants: true,
      },
      { label: this.t('orderTracking.field.note'), text: d.order.note, isTenants: true },
      { label: this.t('orderTracking.field.customerNote'), text: d.customerNote, isTenants: false },
      {
        label: this.t('orderTracking.field.giftNote'),
        text: d.order.giftNote,
        isTenants: d.isManual,
      },
    ].filter((note): note is Note => !!note.text?.trim());
  });

  /** What the list under the heading holds: all of it, or — while the tenant's two are boxes — the customer's. */
  protected readonly shown = computed(() =>
    this.editing() ? this.notes().filter((note) => !note.isTenants) : this.notes(),
  );

  /**
   * Each opening starts from what the order holds, never from an earlier half-typed draft — and only the
   * opening: the order read again while the boxes are open (a piece moved to a stage) keeps what is typed.
   */
  private readonly draft = linkedSignal({
    source: this.editing,
    computation: () => {
      const order = untracked(() => this.detail().order);
      return {
        paymentNote: order.paymentNote ?? (null as string | null),
        note: order.note ?? '',
        giftNote: order.giftNote ?? '',
      };
    },
  });

  protected readonly notesForm = form(
    this.draft,
    (path) => {
      maxLength(path.note, NOTE_MAX_LENGTH);
      maxLength(path.giftNote, NOTE_MAX_LENGTH);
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
                paymentNote: d.paymentNote || null,
                note: d.note.trim() || null,
                // A web order's gift note is the web shop's: sent as it stands.
                ...(this.detail().isManual ? { giftNote: d.giftNote.trim() || null } : {}),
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
  protected addNote(note: string): void {
    this.draft.update((draft) => ({ ...draft, note: withNote(draft.note, note) }));
  }

  /** Opens the boxes and puts the cursor in the order note — the one typed — so typing can start at once. */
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
