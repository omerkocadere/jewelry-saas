import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, signal } from '@angular/core';
import { CounterpartiesService } from '@core/api/counterparties/counterparties.service';
import type {
  CounterpartyNoteDto,
  CounterpartyNoteKind,
  GetCounterpartyNotesParams,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, TableState, ToastHelper, InfiniteScroll } from '@core/ui';
import { EmptyState, InfiniteScrollFooter, UserName } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { FormsModule } from '@angular/forms';

/** The icon each kind of conversation gets, so the feed reads at a glance. */
const KIND_ICONS: Record<CounterpartyNoteKind, string> = {
  Visit: 'pi-user',
  Call: 'pi-phone',
  Whatsapp: 'pi-whatsapp',
  Other: 'pi-comment',
};

/**
 * The conversation feed on a customer card.
 *
 * The box to write in sits at the top, not the bottom: the jeweler opens this tab to record what was
 * just said, and a composer under a year of history is one they have to scroll to.
 *
 * Notes are never edited — a conversation is a fact about the past — so there is no edit control,
 * only a delete for the note left on the wrong card.
 */
@Component({
  selector: 'app-counterparty-notes',
  imports: [
    EmptyState,
    DatePipe,
    FormsModule,
    ButtonDirective,
    Select,
    Textarea,
    UserName,
    InfiniteScroll,
    InfiniteScrollFooter,
  ],
  providers: [TableState],
  templateUrl: './counterparty-notes.html',
})
export class CounterpartyNotes {
  private readonly api = inject(CounterpartiesService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly notes = inject(TableState<CounterpartyNoteDto>);
  protected readonly t = injectT();

  readonly counterpartyId = input.required<number>();

  protected readonly draftKind = signal<CounterpartyNoteKind>('Visit');
  protected readonly draftBody = signal('');
  protected readonly saving = signal(false);

  protected readonly kindOptions = computed(() =>
    (Object.keys(KIND_ICONS) as CounterpartyNoteKind[]).map((value) => ({
      value,
      label: this.t(`counterparty.noteKind.${value}`),
    })),
  );

  protected readonly canSave = computed(() => this.draftBody().trim().length > 0 && !this.saving());

  constructor() {
    // Always accumulating: a conversation feed reads as one list on every screen size — a paginator
    // in the middle of a customer card would page the tab, not the page, which nobody expects.
    this.notes.withInfiniteScroll().connectSource({
      criteria: computed(() => ({ counterpartyId: this.counterpartyId() })),
      params: (_, page): GetCounterpartyNotesParams => ({ ...page }),
      fetch: (params) => this.api.getCounterpartyNotes(this.counterpartyId(), params),
    });
  }

  protected iconFor(kind: CounterpartyNoteKind): string {
    return KIND_ICONS[kind];
  }

  protected async addNote(): Promise<void> {
    const body = this.draftBody().trim();
    if (!body) return;

    this.saving.set(true);

    try {
      // A command, never a resource: this write must not be cancelled by the tab being switched
      // away from mid-save, which is exactly what a resource would do.
      await lastValueFrom(
        this.api.addCounterpartyNote(this.counterpartyId(), {
          counterpartyId: this.counterpartyId(),
          kind: this.draftKind(),
          body,
        }),
      );

      this.draftBody.set('');
      this.notes.reload();
      this.toast.success(this.t('counterparty.noteAdded'));
    } catch {
      // The error interceptor has already said why.
    } finally {
      this.saving.set(false);
    }
  }

  protected deleteNote(note: CounterpartyNoteDto): void {
    this.confirm.confirmDelete(() => this.api.deleteCounterpartyNote(note.id), {
      message: this.t('counterparty.noteDeleteConfirm'),
      successMessage: this.t('counterparty.noteDeleted'),
      onSuccess: () => this.notes.reload(),
    });
  }
}
