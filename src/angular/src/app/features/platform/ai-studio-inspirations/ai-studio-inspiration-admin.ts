import {
  computed,
  ElementRef,
  inject,
  linkedSignal,
  signal,
  Component,
  LOCALE_ID,
} from '@angular/core';
import { form, maxLength } from '@angular/forms/signals';
import { AiStudioInspirationsService } from '@core/api/ai-studio-inspirations/ai-studio-inspirations.service';
import type {
  AiStudioInspirationAdminDto,
  GetInspirationsForCurationParams,
} from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import {
  ConfirmDialogHelper,
  TableState,
  TableStateDirective,
  ToastHelper,
  ViewportFit,
} from '@core/ui';
import { SIGNAL_FORM, atLeast, submitToApi } from '@shared/forms';
import {
  AppDialog,
  EmptyState,
  FilterPanel,
  ImagePreview,
  LoadError,
  PageHeader,
} from '@shared/ui';
import { createBusyTracker } from '@shared/utils/busy-tracker';
import { ButtonDirective } from 'primeng/button';
import { InputNumberModule } from 'primeng/inputnumber';
import { InputTextModule } from 'primeng/inputtext';
import { MessageModule } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TextareaModule } from 'primeng/textarea';
import { Tooltip } from 'primeng/tooltip';
import { lastValueFrom } from 'rxjs';

/**
 * SuperAdmin curation for the inspiration gallery (/platform/ai-studio-inspirations).
 *
 * A table, not the tenant page's grid, because the job here is different: a curator scans provenance
 * and usage across rows — which tenant a look came from, which asset, how many jewelers have rendered
 * from it — and acts on one at a time. That is a column layout, and it is also the only screen in the
 * app permitted to name a source tenant: it reads {@link AiStudioInspirationAdminDto}, the one DTO
 * that carries those fields. The tenant-facing type has no such field to leak.
 *
 * Rows are added from the AI Studio library's "add to gallery" action, never from here — promotion
 * needs a source variation to copy.
 */
@Component({
  selector: 'app-ai-studio-inspiration-admin',
  templateUrl: './ai-studio-inspiration-admin.html',
  imports: [
    AppDialog,
    ButtonDirective,
    EmptyState,
    FilterPanel,
    ImagePreview,
    InputNumberModule,
    InputTextModule,
    LoadError,
    MessageModule,
    PageHeader,
    SelectModule,
    SIGNAL_FORM,
    TableModule,
    TableStateDirective,
    TagModule,
    TextareaModule,
    Tooltip,
    ViewportFit,
  ],
  providers: [TableState],
  host: { class: 'block' },
})
export class AiStudioInspirationAdmin {
  /** The end of what the page draws: the table is fitted to the screen up to here ({@link ViewportFit}). */
  protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

  protected readonly locale = inject(LOCALE_ID);
  private readonly api = inject(AiStudioInspirationsService);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  protected readonly table = inject(TableState<AiStudioInspirationAdminDto>);

  private static filterDefaults() {
    return { isActive: null as boolean | null };
  }

  private readonly criteria = signal(AiStudioInspirationAdmin.filterDefaults());
  protected readonly filterForm = form(this.criteria);

  /** Listing-state filter options. Built here rather than in the template so the labels resolve once.
   *  Their own keys, not the row toggle's tooltips — those end in "click to hide" / "click to publish",
   *  which reads as an instruction when it is sitting in a filter dropdown. */
  protected readonly activeOptions = computed(() => [
    { label: this.t('aiStudioInspirations.filterActive'), value: true },
    { label: this.t('aiStudioInspirations.filterInactive'), value: false },
  ]);

  constructor() {
    this.table.withPageSize(20).connectSource({
      criteria: this.criteria,
      clear: () => this.criteria.set(AiStudioInspirationAdmin.filterDefaults()),
      params: (f, page): GetInspirationsForCurationParams => ({ ...page, IsActive: f.isActive }),
      // Suppressed because the template renders the failure inline — otherwise one failed page
      // reaches the curator twice.
      fetch: (params) => this.api.getInspirationsForCuration(params, suppressErrors()),
    });
  }

  /** Id with an in-flight write — drives its row spinner and disables that row's controls. */
  private readonly toggleTracker = createBusyTracker<number>();
  protected readonly busyId = this.toggleTracker.busyId;

  /** Publish or hide. Not a confirm dialog: it is reversible with the same click. */
  protected toggleActive(row: AiStudioInspirationAdminDto): Promise<void> {
    const next = !row.isActive;
    return this.toggleTracker.run(row.id, async () => {
      try {
        await lastValueFrom(this.api.setInspirationActive(row.id, { isActive: next }));
        this.toast.success(
          this.t(next ? 'aiStudioInspirations.activated' : 'aiStudioInspirations.deactivated'),
        );
        this.table.refresh();
      } catch {
        // Toasted by the global interceptor.
      }
    });
  }

  protected confirmDelete(row: AiStudioInspirationAdminDto): void {
    this.confirm.confirmDelete(() => this.api.deleteInspiration(row.id), {
      message: this.t('aiStudioInspirations.deleteMessage'),
      // reload(), not refresh(): the grid is lazy + paginated, so removing a row shrinks the result set.
      // refresh() would re-request the same offset, and deleting the last row of the last page would land
      // the curator on an empty page with no way back. TableState draws exactly this line.
      successMessage: this.t('aiStudioInspirations.deleted'),
      onSuccess: () => this.table.reload(),
    });
  }

  // ── Edit dialog (title / note / ordering) ──────────────────────────────────
  protected readonly editVisible = signal(false);
  protected readonly editTarget = signal<AiStudioInspirationAdminDto | null>(null);

  /** Re-seeded on every open, so neither the previous row's values nor this row's discarded edits greet
   *  the next one. Sourcing on `editTarget` alone was not enough: reopening the SAME row hands back the
   *  identical object reference, `Object.is` holds, and the computation never re-runs. */
  private readonly editModel = linkedSignal({
    source: () => ({ open: this.editVisible(), row: this.editTarget() }),
    computation: ({ row }) => ({
      title: row?.title ?? '',
      note: row?.note ?? '',
      sortOrder: row?.sortOrder ?? 1,
      userDirection: row?.userDirection ?? '',
    }),
  });

  protected readonly editForm = form(
    this.editModel,
    (path) => {
      // Caption and note are both optional: a curated image carries its own meaning, so clearing the
      // title here is a deliberate edit, not an incomplete form.
      maxLength(path.title, 128);
      maxLength(path.note, 512);
      // Lower bound only, matching the backend validator. A number past the end of the gallery is not an
      // error — the server clamps it and the row parks last, which is how "put this last" gets typed.
      //
      // `atLeast`, not `min`: `min` also hands the bound to the box, which turns a typed 0 into 1 as
      // focus leaves it and saves the row as the first. The box keeps `[min]="0"`, which only keeps the
      // minus sign out.
      atLeast(path.sortOrder, 1);
      // Same cap as AiStudioJob.UserDirection — this text is folded into every prompt rendered from the row.
      maxLength(path.userDirection, 500);
    },
    {
      submission: {
        action: async (field) => {
          const row = this.editTarget();
          if (!row) return undefined;

          const { title, note, sortOrder, userDirection } = this.editModel();
          const failure = await submitToApi(field, (o) =>
            this.api.updateInspiration(
              row.id,
              // `null`, not `undefined`: the generated command types both as `string | null`, and
              // the backend reads a blank value as "cleared".
              {
                id: row.id,
                title: title.trim() || null,
                note: note.trim() || null,
                sortOrder,
                userDirection: userDirection.trim() || null,
              },
              o,
            ),
          );
          if (failure) return failure;

          this.toast.success(this.t('aiStudioInspirations.saved'));
          this.editVisible.set(false);
          // reload(), not refresh(): sortOrder is now editable here, and moving a row shifts every row
          // between its old and new position — the same page offset can land on different rows entirely.
          // refresh() would re-request that offset and silently show the wrong page.
          this.table.reload();
          return undefined;
        },
      },
    },
  );

  protected openEdit(row: AiStudioInspirationAdminDto): void {
    this.editTarget.set(row);
    this.editVisible.set(true);
  }
}
