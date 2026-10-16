import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ProductKindDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper } from '@core/ui';
import { lastValueFrom, type Observable } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { InputGroup } from 'primeng/inputgroup';
import { InputText } from 'primeng/inputtext';

/**
 * The kinds of piece (Kolye, Yüzük …) and the groups within each (Tasma, Aile …) — the two taps the staff
 * find a piece by. Names are edited in place and saved as they are left; a kind or a group still in use
 * cannot be removed.
 */
@Component({
  selector: 'app-kinds-tab',
  imports: [ButtonDirective, FormsModule, InputGroup, InputText],
  template: `
    <div class="flex flex-col gap-4">
      <p class="text-muted-color text-sm">{{ t('orderTracking.kinds.help') }}</p>

      @for (kind of kinds(); track kind.id) {
        <section class="border-surface rounded-border flex flex-col gap-2 border p-3">
          <p-inputgroup>
            <input
              pInputText
              class="font-medium"
              [ngModel]="kind.name"
              (change)="renameKind(kind, $any($event.target).value)"
              [attr.aria-label]="t('orderTracking.field.productKind')"
            />
            <button
              pButton
              type="button"
              severity="danger"
              [text]="true"
              [iconOnly]="true"
              [attr.aria-label]="t('common.delete')"
              (click)="deleteKind(kind)"
            >
              <i class="pi pi-trash" aria-hidden="true"></i>
            </button>
          </p-inputgroup>

          <ul class="ms-4 flex flex-col gap-2">
            @for (group of kind.groups; track group.id) {
              <li>
                <p-inputgroup>
                  <input
                    pInputText
                    [ngModel]="group.name"
                    (change)="
                      renameGroup(kind.id, group.id, $any($event.target).value, group.sortOrder)
                    "
                    [attr.aria-label]="t('orderTracking.field.productGroup')"
                  />
                  <button
                    pButton
                    type="button"
                    severity="danger"
                    [text]="true"
                    [iconOnly]="true"
                    [attr.aria-label]="t('common.delete')"
                    (click)="deleteGroup(group.id, group.name)"
                  >
                    <i class="pi pi-trash" aria-hidden="true"></i>
                  </button>
                </p-inputgroup>
              </li>
            }
            <li>
              <p-inputgroup>
                <input
                  #newGroup
                  pInputText
                  [placeholder]="t('orderTracking.kinds.newGroup')"
                  [attr.aria-label]="t('orderTracking.kinds.newGroup')"
                  (keydown.enter)="$event.preventDefault(); addGroup(kind.id, newGroup)"
                />
                <button
                  pButton
                  type="button"
                  severity="success"
                  [text]="true"
                  [iconOnly]="true"
                  [attr.aria-label]="t('orderTracking.kinds.newGroup')"
                  (click)="addGroup(kind.id, newGroup)"
                >
                  <i class="pi pi-plus" aria-hidden="true"></i>
                </button>
              </p-inputgroup>
            </li>
          </ul>
        </section>
      }

      <p-inputgroup>
        <input
          #newKind
          pInputText
          [placeholder]="t('orderTracking.kinds.newKind')"
          [attr.aria-label]="t('orderTracking.kinds.newKind')"
          (keydown.enter)="$event.preventDefault(); addKind(newKind)"
        />
        <button
          pButton
          type="button"
          severity="success"
          [disabled]="busy()"
          (click)="addKind(newKind)"
        >
          <i class="pi pi-plus" aria-hidden="true"></i>
          {{ t('orderTracking.kinds.addKind') }}
        </button>
      </p-inputgroup>
    </div>
  `,
})
export class KindsTab {
  private readonly api = inject(OrderTrackingService);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly kinds = input.required<readonly ProductKindDto[]>();
  readonly changed = output<void>();

  protected readonly busy = signal(false);

  protected async addKind(box: HTMLInputElement): Promise<void> {
    const name = box.value.trim();
    if (!name) return;
    if (
      await this.run(() =>
        this.api.saveProductKind({ id: null, name, sortOrder: this.kinds().length }),
      )
    )
      box.value = '';
  }

  protected renameKind(kind: ProductKindDto, value: string): void {
    const name = value.trim();
    if (name && name !== kind.name)
      void this.run(() =>
        this.api.saveProductKind({ id: kind.id, name, sortOrder: kind.sortOrder }),
      );
  }

  protected async addGroup(kindId: number, box: HTMLInputElement): Promise<void> {
    const name = box.value.trim();
    if (!name) return;
    const sortOrder = this.kinds().find((k) => k.id === kindId)?.groups.length ?? 0;
    if (await this.run(() => this.api.saveProductGroup({ id: null, kindId, name, sortOrder })))
      box.value = '';
  }

  protected renameGroup(kindId: number, id: number, value: string, sortOrder: number): void {
    const name = value.trim();
    if (name) void this.run(() => this.api.saveProductGroup({ id, kindId, name, sortOrder }));
  }

  protected deleteKind(kind: ProductKindDto): void {
    this.confirm.confirmAction(() => this.api.deleteProductKind(kind.id), {
      header: this.t('orderTracking.kinds.deleteTitle'),
      message: this.t('orderTracking.kinds.deleteMessage', { name: kind.name }),
      successMessage: this.t('orderTracking.kinds.deleted'),
      severity: 'error',
      acceptSeverity: 'danger',
      onSuccess: () => this.changed.emit(),
    });
  }

  protected deleteGroup(id: number, name: string): void {
    this.confirm.confirmAction(() => this.api.deleteProductGroup(id), {
      header: this.t('orderTracking.kinds.deleteTitle'),
      message: this.t('orderTracking.kinds.deleteMessage', { name }),
      successMessage: this.t('orderTracking.kinds.deleted'),
      severity: 'error',
      acceptSeverity: 'danger',
      onSuccess: () => this.changed.emit(),
    });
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
