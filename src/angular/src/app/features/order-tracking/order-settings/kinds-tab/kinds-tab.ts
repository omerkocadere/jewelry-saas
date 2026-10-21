import { Component, computed, inject, input, output, signal, viewChild } from '@angular/core';
import type { ProductGroupDto, ProductKindDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { lastValueFrom, type Observable } from 'rxjs';
import { AutoFocus } from 'primeng/autofocus';
import { ButtonDirective } from 'primeng/button';
import { Chip } from 'primeng/chip';
import { InputText } from 'primeng/inputtext';
import { Popover } from 'primeng/popover';

/** What the popover is typing: a name already there (`item`), a new group of `kind`, or a new kind. */
interface Editing {
  readonly item: ProductKindDto | ProductGroupDto | null;
  readonly kind: ProductKindDto | null;
}

/**
 * The kinds of piece (Kolye, Yüzük …) and the groups within each (Tasma, Aile …) — the two taps the staff
 * find a piece by. One card per kind, its groups as chips: the whole setup reads at a glance. A name is
 * tapped to rename or remove it, and the box for that opens in a popover under it — the cards never
 * reflow while one is typed. A kind or a group still in use cannot be removed.
 */
@Component({
  selector: 'app-kinds-tab',
  imports: [AutoFocus, ButtonDirective, Chip, InputText, Popover],
  template: `
    <div class="flex flex-col gap-3">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <p class="text-muted-color text-sm">{{ t('orderTracking.kinds.help') }}</p>
        <button
          pButton
          type="button"
          size="small"
          severity="success"
          [outlined]="true"
          (click)="open($event, { item: null, kind: null })"
        >
          <i class="pi pi-plus" aria-hidden="true"></i>
          {{ t('orderTracking.kinds.addKind') }}
        </button>
      </div>

      <div class="grid gap-3 sm:grid-cols-2 xl:grid-cols-3 2xl:grid-cols-4">
        @for (kind of kinds(); track kind.id) {
          <section class="border-surface rounded-border flex flex-col gap-3 border p-4">
            <button
              type="button"
              class="rounded-border -m-1 flex items-center gap-2 self-start p-1 text-start"
              [class.bg-emphasis]="isEditing(kind)"
              [attr.aria-label]="t('common.edit') + ': ' + kind.name"
              (click)="open($event, { item: kind, kind: null })"
            >
              <span class="font-semibold">{{ kind.name }}</span>
              <i class="pi pi-pencil text-muted-color text-xs" aria-hidden="true"></i>
            </button>

            <div class="flex flex-wrap items-center gap-2">
              @for (group of kind.groups; track group.id) {
                <button
                  type="button"
                  class="rounded-full"
                  [attr.aria-label]="t('common.edit') + ': ' + group.name"
                  (click)="open($event, { item: group, kind: null })"
                >
                  <p-chip
                    [label]="group.name"
                    [pt]="{ root: { class: isEditing(group) ? 'ring-2 ring-primary' : '' } }"
                  />
                </button>
              }
              <button
                type="button"
                class="rounded-full"
                (click)="open($event, { item: null, kind })"
              >
                <p-chip
                  icon="pi pi-plus"
                  [label]="t('orderTracking.kinds.newGroup')"
                  [pt]="{
                    root: {
                      class: 'border-surface text-muted-color border border-dashed bg-transparent',
                    },
                  }"
                />
              </button>
            </div>
          </section>
        }
      </div>
    </div>

    <p-popover #editor (onShow)="shown.set(true)" (onHide)="shown.set(false)">
      @if (editing(); as editing) {
        <form class="flex w-64 flex-col gap-3" (submit)="$event.preventDefault(); save(box)">
          <label class="text-sm font-medium" for="ot-kind-name">{{ title() }}</label>
          <input
            #box
            pInputText
            id="ot-kind-name"
            class="w-full"
            autocomplete="off"
            [value]="editing.item?.name ?? ''"
            [pAutoFocus]="true"
          />
          <div class="flex items-center gap-2">
            @if (editing.item; as item) {
              <button
                pButton
                type="button"
                size="small"
                severity="danger"
                [text]="true"
                [disabled]="busy()"
                (click)="remove(item)"
              >
                <i class="pi pi-trash" aria-hidden="true"></i>
                {{ t('common.delete') }}
              </button>
            }
            <button
              pButton
              type="button"
              size="small"
              severity="secondary"
              [text]="true"
              class="ms-auto"
              (click)="popover().hide()"
            >
              {{ t('common.cancel') }}
            </button>
            <button pButton type="submit" size="small" [disabled]="busy()">
              {{ editing.item ? t('common.save') : t('common.add') }}
            </button>
          </div>
        </form>
      }
    </p-popover>
  `,
})
export class KindsTab {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly kinds = input.required<readonly ProductKindDto[]>();
  readonly changed = output<void>();

  protected readonly popover = viewChild.required<Popover>('editor');
  protected readonly busy = signal(false);
  protected readonly editing = signal<Editing | null>(null);
  protected readonly shown = signal(false);

  protected readonly title = computed(() => {
    const editing = this.editing();
    if (editing?.item)
      return this.t(
        'groups' in editing.item
          ? 'orderTracking.field.productKind'
          : 'orderTracking.field.productGroup',
      );
    return this.t(editing?.kind ? 'orderTracking.kinds.newGroup' : 'orderTracking.kinds.newKind');
  });

  protected isEditing(item: ProductKindDto | ProductGroupDto): boolean {
    return this.shown() && this.editing()?.item === item;
  }

  /** A tap on a name opens the popover under it; a tap while one is open closes it. */
  protected open(event: Event, editing: Editing): void {
    if (this.shown()) return this.popover().hide();
    this.editing.set(editing);
    this.popover().show(event);
  }

  /**
   * Enter or the button. A name already there is renamed and the popover closes; a new one is added and the
   * box empties for the next, so a kind's groups are typed one after another.
   */
  protected async save(box: HTMLInputElement): Promise<void> {
    const editing = this.editing();
    const name = box.value.trim();
    if (!editing || !name) return;
    const { item, kind } = editing;
    if (item) {
      this.popover().hide();
      if (name !== item.name)
        await this.run(() =>
          'groups' in item
            ? this.api.saveProductKind({ id: item.id, name, sortOrder: item.sortOrder })
            : this.api.saveProductGroup({ ...item, name }),
        );
      return;
    }
    box.value = '';
    // Counted from the latest read, not the kind the popover opened on: the groups typed since are in it.
    const groups = this.kinds().find((k) => k.id === kind?.id)?.groups.length ?? 0;
    const sent = await this.run(() =>
      kind
        ? this.api.saveProductGroup({ id: null, kindId: kind.id, name, sortOrder: groups })
        : this.api.saveProductKind({ id: null, name, sortOrder: this.kinds().length }),
    );
    if (!sent) box.value = name;
  }

  protected remove(item: ProductKindDto | ProductGroupDto): void {
    this.popover().hide();
    this.confirm.confirmAction(
      () =>
        'groups' in item
          ? this.api.deleteProductKind(item.id)
          : this.api.deleteProductGroup(item.id),
      {
        header: this.t('orderTracking.kinds.deleteTitle'),
        message: this.t('orderTracking.kinds.deleteMessage', { name: item.name }),
        successMessage: this.t('orderTracking.kinds.deleted'),
        severity: 'error',
        acceptSeverity: 'danger',
        onSuccess: () => this.changed.emit(),
      },
    );
  }

  /** One save, then the setup read again. False when it was refused — the interceptor said why. */
  private async run(save: () => Observable<unknown>): Promise<boolean> {
    this.busy.set(true);
    try {
      await lastValueFrom(save());
      return true;
    } catch {
      return false;
    } finally {
      this.busy.set(false);
      this.changed.emit();
    }
  }
}
