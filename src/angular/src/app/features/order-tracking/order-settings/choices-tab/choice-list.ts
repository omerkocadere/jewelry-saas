import type { HttpContext } from '@angular/common/http';
import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form, maxLength, type FieldTree } from '@angular/forms/signals';
import type { OrderChoiceDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { Explain } from '@shared/ui';
import { lastValueFrom, type Observable } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { InputGroup } from 'primeng/inputgroup';
import { InputText } from 'primeng/inputtext';
import { TableModule } from 'primeng/table';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { turkishOrder } from '../../note-choices';

/** The longest an entry's words are — `OrderChoice.NameMaxLength`. */
const NAME_MAX = 200;

/** What a save sends: the entry, or none yet for a new one. */
export interface ChoiceCommand {
  id: number | null;
  name: string;
  isActive: boolean;
}

/** The request options a form submit hands a call (`submitForBody`): the context that says who reports a failure. */
export interface SubmitOptions {
  context?: HttpContext;
}

/**
 * A list the tenant keeps and an order is picked from — the cancel reasons, the payment notes — as the owner edits it.
 * Each entry has its words, a switch ("Kullanımda") and a delete. An order holds an entry by id, so renaming one renames
 * it on every order, and an entry an order holds is turned off, never deleted: the server refuses that delete and says
 * so. Never empty where the server says so: the last cancel reason in use cannot be turned off.
 *
 * <p><b>A switch saves as it is tapped; a name saves when the owner says so</b> — as the stages' tab does: a half-typed
 * name must not be stored on its way past the box. Nothing is read again: a change is shown at once and sent, and put
 * back if the server refuses it.</p>
 */
@Component({
  selector: 'app-choice-list',
  imports: [
    ButtonDirective,
    Explain,
    FormsModule,
    InputGroup,
    InputText,
    SIGNAL_FORM,
    TableModule,
    ToggleSwitch,
  ],
  template: `
    <div class="@container flex max-w-3xl flex-col gap-2">
      <h3 class="font-medium">{{ label() }}</h3>
      <p-table [value]="shown()" dataKey="id" size="small" [rowHover]="true" [rowTrackBy]="byId">
        <ng-template #header>
          <tr>
            <th scope="col">{{ t('orderTracking.choices.list.name') }}</th>
            <th scope="col" class="w-20 text-center sm:w-28">
              {{ t('orderTracking.choices.list.active')
              }}<app-explain key="orderTracking.choices.list.explain.active" />
            </th>
            <th scope="col" class="w-px">
              <span class="sr-only">{{ t('orderTracking.choices.list.delete') }}</span>
            </th>
          </tr>
        </ng-template>
        <ng-template #body let-entry>
          <tr>
            <td>
              <div class="flex flex-col gap-1 @lg:flex-row @lg:items-center @lg:gap-2">
                <input
                  pInputText
                  fluid
                  class="@lg:min-w-0 @lg:flex-1"
                  [class.line-through]="!entry.isActive"
                  [ngModel]="nameOf(entry)"
                  (ngModelChange)="type(entry, $event)"
                  (keydown.enter)="rename(entry)"
                  (keydown.escape)="undo(entry)"
                  [maxlength]="nameMax"
                  [attr.aria-label]="label()"
                />
                @if (isTyped(entry)) {
                  <div class="flex justify-end gap-1 @lg:shrink-0">
                    <button
                      pButton
                      type="button"
                      size="small"
                      severity="secondary"
                      [text]="true"
                      (click)="undo(entry)"
                    >
                      {{ t('common.cancel') }}
                    </button>
                    <button
                      pButton
                      type="button"
                      size="small"
                      [disabled]="!nameOf(entry).trim()"
                      (click)="rename(entry)"
                    >
                      {{ t('common.save') }}
                    </button>
                  </div>
                }
              </div>
            </td>
            <td class="text-center">
              <p-toggleswitch
                [ngModel]="entry.isActive"
                (ngModelChange)="save(entry, { isActive: $event })"
                [inputId]="idPrefix() + '-active-' + entry.id"
                [ariaLabel]="t('orderTracking.choices.list.active') + ': ' + entry.name"
              />
            </td>
            <td>
              <button
                pButton
                type="button"
                iconOnly
                text
                severity="danger"
                [attr.aria-label]="t('orderTracking.choices.list.delete') + ': ' + entry.name"
                (click)="remove(entry)"
              >
                <i class="pi pi-trash" aria-hidden="true"></i>
              </button>
            </td>
          </tr>
        </ng-template>
        <ng-template #emptymessage>
          <tr>
            <td colspan="3" class="text-muted-color">{{ t('orderTracking.choices.list.none') }}</td>
          </tr>
        </ng-template>
      </p-table>
      <form class="flex flex-col gap-1" [formRoot]="newForm">
        <p-inputgroup>
          <input
            pInputText
            autocomplete="off"
            [formField]="newForm.name"
            [placeholder]="placeholder()"
            [attr.aria-label]="placeholder()"
          />
          <button pButton type="submit" severity="success" [disabled]="newForm().submitting()">
            <i class="pi pi-plus" aria-hidden="true"></i>
            {{ t('orderTracking.choices.list.add') }}
          </button>
        </p-inputgroup>
        <app-field-error [field]="newForm.name" [label]="label()" />
        <app-field-error [field]="newForm" />
      </form>
    </div>
  `,
})
export class ChoiceList {
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();
  protected readonly nameMax = NAME_MAX;

  /** The list's name, over the table and on each box. */
  readonly label = input.required<string>();
  /** What the new-entry box says, with an example. */
  readonly placeholder = input.required<string>();
  /** Keeps the ids of two lists on one page apart. */
  readonly idPrefix = input.required<string>();
  readonly entries = input.required<readonly OrderChoiceDto[]>();
  /** Adds an entry, or renames and switches one — the list's own call. */
  readonly saveEntry = input.required<(command: ChoiceCommand, options?: SubmitOptions) => Observable<number>>();
  readonly deleteEntry = input.required<(id: number) => Observable<unknown>>();

  /** An entry was saved, added or deleted: the panel's other pages read the lists again. */
  readonly changed = output();

  /** The list as it is shown: the page's, changed in place as the owner changes it. */
  protected readonly rows = linkedSignal(() => [...this.entries()]);

  /** In use first, the ones turned off after them, each alphabetical — a renamed or added entry takes its place. */
  protected readonly shown = computed(() =>
    [...this.rows()].sort(
      (a, b) => Number(b.isActive) - Number(a.isActive) || turkishOrder.compare(a.name, b.name),
    ),
  );

  /** A row keeps its box — and the focus in it — when its entry changes. */
  protected readonly byId = (_: number, entry: OrderChoiceDto): number => entry.id;

  private readonly newEntry = signal({ name: '' });

  /** The box under the list: a name, at most {@link NAME_MAX}. */
  protected readonly newForm = form(
    this.newEntry,
    (path) => {
      requiredWhenTouched(path.name);
      maxLength(path.name, NAME_MAX);
    },
    { submission: { action: (field) => this.add(field) } },
  );

  /** What is typed in a name box and not saved yet, by entry. */
  private readonly typed = signal<ReadonlyMap<number, string>>(new Map());

  protected nameOf(entry: OrderChoiceDto): string {
    return this.typed().get(entry.id) ?? entry.name;
  }

  protected isTyped(entry: OrderChoiceDto): boolean {
    const text = this.typed().get(entry.id);
    return text !== undefined && text.trim() !== entry.name;
  }

  protected type(entry: OrderChoiceDto, text: string): void {
    this.typed.update((typed) => new Map(typed).set(entry.id, text));
  }

  /** Gives the stored name back. */
  protected undo(entry: OrderChoiceDto): void {
    this.typed.update((typed) => {
      const next = new Map(typed);
      next.delete(entry.id);
      return next;
    });
  }

  protected rename(entry: OrderChoiceDto): void {
    const name = this.nameOf(entry).trim();
    if (!name || name === entry.name) return;
    void this.save(entry, { name });
  }

  /** Shows the change at once and sends it; a refusal puts the row back, and a rename keeps what was typed. */
  protected async save(entry: OrderChoiceDto, change: Partial<OrderChoiceDto>): Promise<void> {
    const next = { ...entry, ...change };
    this.replace(next);
    if (change.name !== undefined) this.undo(entry);
    try {
      await lastValueFrom(
        this.saveEntry()({ id: next.id, name: next.name.trim(), isActive: next.isActive }),
      );
      this.changed.emit();
    } catch {
      // The interceptor said why.
      this.replace(entry);
      if (change.name !== undefined) this.type(entry, change.name);
    }
  }

  /** Enter or the button. A refusal leaves the name in the box and says why under it. */
  private async add(field: FieldTree<{ name: string }>) {
    const name = this.newEntry().name.trim();
    const sent = await submitForBody(field, (o) =>
      this.saveEntry()({ id: null, name, isActive: true }, o),
    );
    if (sent.failure) return sent.failure;

    this.rows.update((rows) => [...rows, { id: sent.body, name, isActive: true }]);
    this.changed.emit();
    this.newEntry.set({ name: '' });
    this.newForm().reset();
    return undefined;
  }

  /** Asked first; an entry an order holds is refused by the server, which says why. */
  protected remove(entry: OrderChoiceDto): void {
    this.confirm.confirmDelete(() => this.deleteEntry()(entry.id), {
      header: this.t('orderTracking.choices.list.deleteTitle'),
      message: this.t('orderTracking.choices.list.deleteMessage', { name: entry.name }),
      successMessage: this.t('orderTracking.choices.list.deleted'),
      onSuccess: () => {
        this.rows.update((rows) => rows.filter((row) => row.id !== entry.id));
        this.changed.emit();
      },
    });
  }

  private replace(entry: OrderChoiceDto): void {
    this.rows.update((rows) => rows.map((row) => (row.id === entry.id ? entry : row)));
  }
}
