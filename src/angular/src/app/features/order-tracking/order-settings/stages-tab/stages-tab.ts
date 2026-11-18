import { NgTemplateOutlet } from '@angular/common';
import { Component, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { form, maxLength, type FieldTree } from '@angular/forms/signals';
import type { ProductionStageDto, SaveProductionStageCommand } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitForBody } from '@shared/forms';
import { Explain } from '@shared/ui';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { InputGroup } from 'primeng/inputgroup';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { SelectButton } from 'primeng/selectbutton';
import { TableModule } from 'primeng/table';
import { Tag } from 'primeng/tag';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { turkishOrder } from '../../note-choices';
import { STAGE_COLORS, stageTag } from '../../order-labels';

/** The longest name a stage takes — `ProductionStage.NameMaxLength`. */
const NAME_MAX = 100;

/** A name as the search reads it: case and Turkish marks set aside, so "punta" finds "PUNTA" and "cila" finds "Çila". */
const fold = (text: string): string =>
  text
    .toLocaleLowerCase('tr')
    .normalize('NFD')
    .replace(/\p{M}/gu, '')
    .replaceAll('ı', 'i');

/** Which of the two lists the tab shows: the stages in use, or the ones turned off. */
type StageView = 'active' | 'retired';

/** How many stages a page of the table holds. */
const PAGE_SIZE = 25;

/** The first row of the last page a list of `count` rows has. */
const lastPageStart = (count: number): number => Math.max(0, Math.floor((count - 1) / PAGE_SIZE) * PAGE_SIZE);

/**
 * The steps a piece goes through before it ships, named as the tenant names them — "Hazırlanıyor", the
 * workshop "P18", "Sevke hazır". Each has the colour its tag wears in the order list, the owner's to pick — only a
 * colour, nothing reads it. A stage added by mistake is deleted; one a piece stands on is retired instead — the server
 * refuses its delete and says so — so the pieces already on it still read.
 *
 * <p><b>A switch or a colour saves as it is tapped; a name saves when the owner says so.</b> Each is one decision. A name
 * is typed, and a half-typed or mistyped one must not be stored on its way past the box: it waits for "Kaydet"
 * (or Enter), and "İptal" (or Escape) gives the stored one back.</p>
 *
 * <p><b>Nothing is read again.</b> A change is shown at once and sent; if the server refuses it the row goes back
 * to what it was. The answer to a new stage is its id, so it joins the list without a read either.</p>
 */
@Component({
  selector: 'app-stages-tab',
  imports: [
    ButtonDirective,
    Explain,
    FormsModule,
    InputGroup,
    InputText,
    NgTemplateOutlet,
    Select,
    SelectButton,
    SIGNAL_FORM,
    TableModule,
    Tag,
    ToggleSwitch,
  ],
  template: `
    <!-- Narrow, as the variant tab's list is: a name, its colour and its switch read as one line, each under the
         heading that names it instead of a label repeated on every row. -->
    <div class="@container flex max-w-3xl flex-col gap-3">
      <p class="text-muted-color text-sm">{{ t('orderTracking.stages.help') }}</p>
      <!-- A tenant turns stages on and off all the time and soon holds hundreds: the ones in use are the short list, the
           ones turned off wait in the other, and the box finds one by name in either. -->
      <div class="flex flex-wrap items-center gap-2">
        <p-selectbutton
          [options]="viewOptions()"
          optionLabel="label"
          optionValue="value"
          size="small"
          [ngModel]="view()"
          (ngModelChange)="view.set($event)"
          [allowEmpty]="false"
        />
        <input
          pInputText
          type="search"
          autocomplete="off"
          class="min-w-40 flex-1 sm:max-w-64 sm:flex-none"
          [ngModel]="search()"
          (ngModelChange)="search.set($event)"
          [placeholder]="t('orderTracking.stages.search')"
          [attr.aria-label]="t('orderTracking.stages.search')"
        />
      </div>
      <!-- Paged in the browser: every stage is already here, and hundreds in one page are a long scroll on a phone. The
           bar is drawn only once the list is longer than a page. -->
      <p-table
        [value]="shown()"
        dataKey="id"
        size="small"
        [rowHover]="true"
        [rowTrackBy]="byId"
        [paginator]="true"
        [alwaysShowPaginator]="false"
        [rows]="pageSize"
        [(first)]="first"
        [pageLinks]="3"
      >
        <ng-template #header>
          <tr>
            <th scope="col">{{ t('orderTracking.field.stage') }}</th>
            <th scope="col" class="hidden w-40 @lg:table-cell">
              {{ t('orderTracking.stages.color')
              }}<app-explain key="orderTracking.stages.explain.color" />
            </th>
            <th scope="col" class="w-20 text-center sm:w-28">
              {{ t('orderTracking.stages.active')
              }}<app-explain key="orderTracking.stages.explain.active" />
            </th>
            <th scope="col" class="w-px">
              <span class="sr-only">{{ t('orderTracking.stages.delete') }}</span>
            </th>
          </tr>
        </ng-template>
        <ng-template #body let-stage>
          <tr>
            <td>
              <!-- Beside the box where the row has the room, so the row keeps its height; under it where it has
                   not — the two switches take the rest of a phone's width. -->
              <div class="flex flex-col gap-1 @lg:flex-row @lg:items-center @lg:gap-2">
                <input
                  pInputText
                  fluid
                  class="@lg:min-w-0 @lg:flex-1"
                  [class.line-through]="!stage.isActive"
                  [ngModel]="nameOf(stage)"
                  (ngModelChange)="type(stage, $event)"
                  (keydown.enter)="rename(stage)"
                  (keydown.escape)="undo(stage)"
                  [attr.aria-label]="t('orderTracking.field.stage')"
                />
                @if (isTyped(stage)) {
                  <div class="flex justify-end gap-1 @lg:shrink-0">
                    <button
                      pButton
                      type="button"
                      size="small"
                      severity="secondary"
                      [text]="true"
                      (click)="undo(stage)"
                    >
                      {{ t('common.cancel') }}
                    </button>
                    <button
                      pButton
                      type="button"
                      size="small"
                      [disabled]="!nameOf(stage).trim()"
                      (click)="rename(stage)"
                    >
                      {{ t('common.save') }}
                    </button>
                  </div>
                }
                <div class="w-36 @lg:hidden">
                  <ng-container
                    [ngTemplateOutlet]="colorPicker"
                    [ngTemplateOutletContext]="{ $implicit: stage, where: 'under' }"
                  />
                </div>
              </div>
            </td>
            <td class="hidden @lg:table-cell">
              <ng-container
                [ngTemplateOutlet]="colorPicker"
                [ngTemplateOutletContext]="{ $implicit: stage, where: 'beside' }"
              />
            </td>
            <td class="text-center">
              <p-toggleswitch
                [ngModel]="stage.isActive"
                (ngModelChange)="save(stage, { isActive: $event })"
                [inputId]="'ot-active-' + stage.id"
                [ariaLabel]="t('orderTracking.stages.active') + ': ' + stage.name"
              />
            </td>
            <td>
              <button
                pButton
                type="button"
                iconOnly
                text
                severity="danger"
                [attr.aria-label]="t('orderTracking.stages.delete') + ': ' + stage.name"
                (click)="remove(stage)"
              >
                <i class="pi pi-trash" aria-hidden="true"></i>
              </button>
            </td>
          </tr>
        </ng-template>
        <ng-template #emptymessage>
          <tr>
            <td colspan="4" class="text-muted-color">{{ emptyMessage() }}</td>
          </tr>
        </ng-template>
      </p-table>
      <!-- A stage's colour, drawn twice — under the name on a phone, in a column of its own where the row has the
           room — and shown worn, as the order list will draw it, not named in plain text. -->
      <ng-template #colorPicker let-stage let-where="where">
        <p-select
          [ngModel]="stage.color"
          (ngModelChange)="save(stage, { color: $event })"
          [options]="colors"
          scrollHeight="24rem"
          [inputId]="'ot-color-' + where + '-' + stage.id"
          [ariaLabel]="t('orderTracking.stages.color') + ': ' + stage.name"
          [fluid]="true"
        >
          <ng-template #selectedItem let-color>
            <ng-container
              [ngTemplateOutlet]="swatch"
              [ngTemplateOutletContext]="{ $implicit: color }"
            />
          </ng-template>
          <ng-template #item let-color>
            <ng-container
              [ngTemplateOutlet]="swatch"
              [ngTemplateOutletContext]="{ $implicit: color }"
            />
          </ng-template>
        </p-select>
      </ng-template>
      <ng-template #swatch let-color>
        @let look = tag(color);
        <p-tag
          [value]="t('orderTracking.stages.colors.' + color)"
          [severity]="look.severity"
          [pt]="look.pt"
        />
      </ng-template>
      <form class="flex flex-col gap-1" [formRoot]="newStageForm">
        <p-inputgroup>
          <input
            pInputText
            autocomplete="off"
            [formField]="newStageForm.name"
            [placeholder]="t('orderTracking.stages.new')"
            [attr.aria-label]="t('orderTracking.stages.new')"
          />
          <button pButton type="submit" severity="success" [disabled]="newStageForm().submitting()">
            <i class="pi pi-plus" aria-hidden="true"></i>
            {{ t('orderTracking.stages.add') }}
          </button>
        </p-inputgroup>
        <app-field-error [field]="newStageForm.name" [label]="t('orderTracking.field.stage')" />
        <app-field-error [field]="newStageForm" />
      </form>
    </div>
  `,
})
export class StagesTab {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();
  /** `p-select` takes a mutable array. */
  protected readonly colors = [...STAGE_COLORS];
  protected readonly tag = stageTag;

  readonly stages = input.required<readonly ProductionStageDto[]>();

  /**
   * The list as it is shown: the page's, changed in place as the owner changes it. A fresh read of the setup
   * (another tab saved) hands over the server's list again and this follows it.
   */
  protected readonly rows = linkedSignal(() => [...this.stages()]);

  /**
   * A stage was saved, added or deleted. The rows here already show it; the panel's other pages read the stages
   * from their own copy, which this asks to be read again — not the page's, which would hand the rows back mid-edit.
   */
  readonly changed = output();

  /** The list on show, and what is typed in the search box — neither is stored, both start over with the tab. */
  protected readonly view = signal<StageView>('active');
  protected readonly search = signal('');

  /** The two lists, each with how many it holds, so the one that is empty is seen to be. */
  protected readonly viewOptions = computed(() => {
    const retired = this.rows().filter((stage) => !stage.isActive).length;
    return [
      {
        value: 'active' as const,
        label: this.t('orderTracking.stages.viewActive', { count: this.rows().length - retired }),
      },
      {
        value: 'retired' as const,
        label: this.t('orderTracking.stages.viewRetired', { count: retired }),
      },
    ];
  });

  /**
   * The rows of the list on show that the search finds, in Turkish alphabetical order, as every list of stages reads —
   * an added or renamed one takes its place, and one turned off moves to the other list.
   */
  protected readonly shown = computed(() => {
    const retired = this.view() === 'retired';
    const term = fold(this.search().trim());
    return this.rows()
      .filter((stage) => stage.isActive !== retired && fold(stage.name).includes(term))
      .sort((a, b) => turkishOrder.compare(a.name, b.name));
  });

  /** Stages to a page. */
  protected readonly pageSize = PAGE_SIZE;

  /**
   * The first row of the page on show. Another list or another search starts over on the first page; a list that shrinks
   * (a stage turned off or deleted) keeps the page it was on, or the last one there still is.
   */
  protected readonly first = linkedSignal<{ view: StageView; search: string; count: number }, number>({
    source: () => ({ view: this.view(), search: this.search(), count: this.shown().length }),
    computation: (now, previous) =>
      previous && previous.source.view === now.view && previous.source.search === now.search
        ? Math.min(previous.value, lastPageStart(now.count))
        : 0,
  });

  protected readonly emptyMessage = computed(() => {
    if (this.search().trim()) return this.t('orderTracking.stages.noneFound');
    return this.t(
      this.view() === 'retired' ? 'orderTracking.stages.noneRetired' : 'orderTracking.stages.noneActive',
    );
  });

  /** A row keeps its box — and the focus in it — when its stage changes. */
  protected readonly byId = (_: number, stage: ProductionStageDto): number => stage.id;

  private readonly newStage = signal({ name: '' });

  /** The box under the list. Mirrors SaveProductionStageCommandValidator: a name, at most {@link NAME_MAX}. */
  protected readonly newStageForm = form(
    this.newStage,
    (path) => {
      requiredWhenTouched(path.name);
      maxLength(path.name, NAME_MAX);
    },
    { submission: { action: (field) => this.add(field) } },
  );

  /** What is typed in a name box and not saved yet, by stage. */
  private readonly typed = signal<ReadonlyMap<number, string>>(new Map());

  // ── a name ───────────────────────────────────────────────────────────────

  protected nameOf(stage: ProductionStageDto): string {
    return this.typed().get(stage.id) ?? stage.name;
  }

  /** The box holds something other than the stored name — so there is something to save or to give up. */
  protected isTyped(stage: ProductionStageDto): boolean {
    const text = this.typed().get(stage.id);
    return text !== undefined && text.trim() !== stage.name;
  }

  protected type(stage: ProductionStageDto, text: string): void {
    this.typed.update((typed) => new Map(typed).set(stage.id, text));
  }

  /** Gives the stored name back. */
  protected undo(stage: ProductionStageDto): void {
    this.typed.update((typed) => {
      const next = new Map(typed);
      next.delete(stage.id);
      return next;
    });
  }

  protected rename(stage: ProductionStageDto): void {
    const name = this.nameOf(stage).trim();
    if (!name || name === stage.name) return;
    void this.save(stage, { name });
  }

  // ── the changes ──────────────────────────────────────────────────────────

  /** Shows the change at once and sends it; a refusal puts the row back, and a rename keeps what was typed. */
  protected async save(
    stage: ProductionStageDto,
    change: Partial<ProductionStageDto>,
  ): Promise<void> {
    this.replace({ ...stage, ...change });
    if (change.name !== undefined) this.undo(stage);
    try {
      await lastValueFrom(this.api.saveProductionStage(StagesTab.command({ ...stage, ...change })));
      this.changed.emit();
    } catch {
      // The interceptor said why.
      this.replace(stage);
      if (change.name !== undefined) this.type(stage, change.name);
    }
  }

  /** Enter or the button. A refusal leaves the name in the box and says why under it. */
  private async add(field: FieldTree<{ name: string }>) {
    const name = this.newStage().name.trim();
    const stage = {
      name,
      sortOrder: this.rows().length,
      color: 'Orange' as const,
      isActive: true,
    };
    const sent = await submitForBody(field, (o) =>
      this.api.saveProductionStage({ id: null, ...stage }, o),
    );
    if (sent.failure) return sent.failure;

    // The new stage is in use: show it, whichever list or search the owner was on.
    this.view.set('active');
    this.search.set('');
    this.rows.update((rows) => [...rows, { id: sent.body, ...stage }]);
    this.changed.emit();
    this.newStage.set({ name: '' });
    this.newStageForm().reset();
    return undefined;
  }

  /** Asked first; a stage a piece stands on is refused by the server, which says why. */
  protected remove(stage: ProductionStageDto): void {
    this.confirm.confirmDelete(() => this.api.deleteProductionStage(stage.id), {
      header: this.t('orderTracking.stages.deleteTitle'),
      message: this.t('orderTracking.stages.deleteMessage', { name: stage.name }),
      successMessage: this.t('orderTracking.stages.deleted'),
      onSuccess: () => {
        this.rows.update((rows) => rows.filter((row) => row.id !== stage.id));
        this.changed.emit();
      },
    });
  }

  private replace(stage: ProductionStageDto): void {
    this.rows.update((rows) => rows.map((row) => (row.id === stage.id ? stage : row)));
  }

  private static command(stage: ProductionStageDto): SaveProductionStageCommand {
    return { ...stage, name: stage.name.trim() };
  }
}
