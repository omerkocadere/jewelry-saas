import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { form, maxLength } from '@angular/forms/signals';
import { CounterpartyTagsService } from '@core/api/counterparty-tags/counterparty-tags.service';
import type { CounterpartyTagDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { SessionStore } from '@core/state';
import { ConfirmDialogHelper, GlobalDialogHelper, ToastHelper } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { AppDialog, EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Card } from 'primeng/card';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Skeleton } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { TAG_SEVERITIES, tagSeverity } from '../tag-severity';

/**
 * The tag vocabulary of the cards — VIP, düzenli, kampanya.
 *
 * <p>The dialog lives in this file rather than its own component: it is three fields with no
 * behaviour of its own and exactly one caller, and a folder for it would be a folder to open every
 * time someone asks where a tag is named.</p>
 *
 * <p>Renaming one changes what every existing chip means, which is why the endpoint is
 * `CanManageStore` and not open to the counter.</p>
 */
@Component({
  selector: 'app-counterparty-tags',
  imports: [
    AppDialog,
    ButtonDirective,
    Card,
    EmptyState,
    FloatLabel,
    InputText,
    LoadError,
    PageHeader,
    Select,
    SIGNAL_FORM,
    Skeleton,
    TableModule,
    Tag,
  ],
  templateUrl: './counterparty-tags.html',
})
export class CounterpartyTags {
  private readonly api = inject(CounterpartyTagsService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly dialog = inject(GlobalDialogHelper);
  private readonly toast = inject(ToastHelper);
  protected readonly session = inject(SessionStore);
  protected readonly t = injectT();

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getCounterpartyTags(suppressErrors()),
  });

  // Typed fallback: a bare `[]` is `never[]`, which `@for` accepts and `p-table`'s `[value]` does not.
  protected readonly tags = valueOr<CounterpartyTagDto[], CounterpartyTagDto[]>(this.resource, []);
  protected readonly isLoading = this.resource.isLoading;
  protected readonly isError = computed(() => this.resource.status() === 'error');

  protected reload(): void {
    this.resource.reload();
  }

  protected readonly severity = tagSeverity;

  /**
   * A plain signal, not a `model()`: a model is an input, and on a routed component
   * `withComponentInputBinding()` writes every input on activation — `undefined` here, or whatever a
   * `?dialogVisible=` in the URL said.
   */
  protected readonly dialogVisible = signal(false);
  protected readonly selected = signal<CounterpartyTagDto | null>(null);

  protected readonly isEditMode = computed(() => this.selected() !== null);
  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('counterpartyTag.editTitle') : this.t('counterpartyTag.createTitle'),
  );

  protected readonly colorOptions = computed(() =>
    TAG_SEVERITIES.map((value) => ({ value, label: this.t(`counterpartyTag.color.${value}`) })),
  );

  private readonly draft = linkedSignal({
    source: this.dialogVisible,
    computation: () => ({
      name: this.selected()?.name ?? '',
      color: this.selected()?.color ?? 'secondary',
    }),
  });

  protected readonly tagForm = form(
    this.draft,
    (path) => {
      // Mirrors Create/UpdateCounterpartyTagCommandValidator: NotEmpty + 50 on the name, 30 on the colour.
      requiredWhenTouched(path.name);
      maxLength(path.name, 50);
      maxLength(path.color, 30);
    },
    {
      submission: {
        action: async (field) => {
          const { name, color } = this.draft();
          const existing = this.selected();

          const failure = await submitToApi(field, (o) =>
            existing
              ? this.api.updateCounterpartyTag(existing.id, { id: existing.id, name, color }, o)
              : this.api.createCounterpartyTag({ name, color }, o),
          );
          if (failure) return failure;

          this.toast.success(
            this.t(existing ? 'counterpartyTag.updated' : 'counterpartyTag.created'),
          );
          this.dialogVisible.set(false);
          this.resource.reload();

          return undefined;
        },
      },
    },
  );

  protected openCreate(): void {
    this.selected.set(null);
    this.dialogVisible.set(true);
  }

  protected openEdit(tag: CounterpartyTagDto): void {
    this.selected.set(tag);
    this.dialogVisible.set(true);
  }

  /**
   * Deletes a tag.
   *
   * <p>The server refuses while a card still carries it, and the count on each row says so before
   * the click — so a tag that is in use is explained here instead of asked about: "delete it?"
   * followed by a refusal sends the reader through two dialogs to learn what the row already knew.
   * The list is read again as the explanation opens, so a count that has since fallen to nought is
   * not held against the reader for long.</p>
   *
   * <p>A tag with no count still goes to the server, which holds the line for the card tagged
   * between the render and the click; the interceptor reports that refusal.</p>
   */
  protected confirmDelete(tag: CounterpartyTagDto): void {
    if (tag.counterpartyCount > 0) {
      this.dialog.show(
        this.t('counterpartyTag.inUseTitle'),
        this.t('counterpartyTag.inUseMessage', { name: tag.name, count: tag.counterpartyCount }),
        'warn',
      );
      this.resource.reload();
      return;
    }

    this.confirm.confirmDelete(() => this.api.deleteCounterpartyTag(tag.id), {
      message: this.t('counterpartyTag.deleteConfirm', { name: tag.name }),
      successMessage: this.t('counterpartyTag.deleted'),
      onSuccess: () => this.resource.reload(),
    });
  }
}
