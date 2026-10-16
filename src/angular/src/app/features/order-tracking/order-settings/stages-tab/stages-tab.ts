import { Component, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { ProductionStageDto, SaveProductionStageCommand } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { lastValueFrom } from 'rxjs';
import { ButtonDirective } from 'primeng/button';
import { InputGroup } from 'primeng/inputgroup';
import { InputText } from 'primeng/inputtext';
import { ToggleSwitch } from 'primeng/toggleswitch';

/**
 * The steps a piece goes through before it ships, named as the shop names them — "Hazırlanıyor", the
 * workshop "P18", "Sevke hazır". One marked "ready to ship" tells the list the piece waits only for the
 * carrier. A stage is retired rather than removed, so the pieces already on it still read.
 */
@Component({
  selector: 'app-stages-tab',
  imports: [ButtonDirective, FormsModule, InputGroup, InputText, ToggleSwitch],
  template: `
    <div class="flex flex-col gap-3">
      <p class="text-muted-color text-sm">{{ t('orderTracking.stages.help') }}</p>
      <ul class="divide-surface border-surface rounded-border divide-y border">
        @for (stage of stages(); track stage.id) {
          <li class="flex flex-col gap-2 p-3 sm:flex-row sm:items-center">
            <input
              pInputText
              class="sm:flex-1"
              [class.line-through]="!stage.isActive"
              [ngModel]="stage.name"
              (change)="save(stage, { name: $any($event.target).value })"
              [attr.aria-label]="t('orderTracking.field.stage')"
            />
            <div class="flex items-center gap-2 text-sm">
              <p-toggleswitch
                [ngModel]="stage.isReadyToShip"
                (ngModelChange)="save(stage, { isReadyToShip: $event })"
                [inputId]="'ot-ready-' + stage.id"
              />
              <label [for]="'ot-ready-' + stage.id">{{
                t('orderTracking.stages.readyToShip')
              }}</label>
            </div>
            <div class="flex items-center gap-2 text-sm">
              <p-toggleswitch
                [ngModel]="stage.isActive"
                (ngModelChange)="save(stage, { isActive: $event })"
                [inputId]="'ot-active-' + stage.id"
              />
              <label [for]="'ot-active-' + stage.id">{{ t('orderTracking.stages.active') }}</label>
            </div>
          </li>
        }
      </ul>
      <p-inputgroup>
        <input
          #newStage
          pInputText
          [placeholder]="t('orderTracking.stages.new')"
          [attr.aria-label]="t('orderTracking.stages.new')"
          (keydown.enter)="$event.preventDefault(); add(newStage)"
        />
        <button
          pButton
          type="button"
          severity="success"
          [disabled]="busy()"
          (click)="add(newStage)"
        >
          <i class="pi pi-plus" aria-hidden="true"></i>
          {{ t('orderTracking.stages.add') }}
        </button>
      </p-inputgroup>
    </div>
  `,
})
export class StagesTab {
  private readonly api = inject(OrderTrackingService);
  protected readonly t = injectT();

  readonly stages = input.required<readonly ProductionStageDto[]>();
  readonly changed = output<void>();

  protected readonly busy = signal(false);

  protected async add(box: HTMLInputElement): Promise<void> {
    const name = box.value.trim();
    if (!name) return;
    const sent = await this.send({
      id: null,
      name,
      sortOrder: this.stages().length,
      isReadyToShip: false,
      isActive: true,
    });
    if (sent) box.value = '';
  }

  protected save(stage: ProductionStageDto, change: Partial<ProductionStageDto>): void {
    const next = { ...stage, ...change };
    if (!next.name.trim()) return;
    void this.send({ ...next, name: next.name.trim() });
  }

  private async send(command: SaveProductionStageCommand): Promise<boolean> {
    this.busy.set(true);
    try {
      await lastValueFrom(this.api.saveProductionStage(command));
      return true;
    } catch {
      return false;
    } finally {
      this.busy.set(false);
      this.changed.emit();
    }
  }
}
