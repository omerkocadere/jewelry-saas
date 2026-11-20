import { Component, computed, inject, input, linkedSignal, model, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { OrderTrackingSetupDto, ProductionStageDto } from '@core/api/models';
import { OrderTrackingService } from '@core/api/order-tracking/order-tracking.service';
import { injectT } from '@core/i18n';
import { apiProblem } from '@core/interceptors/error/http-utils';
import { Select } from 'primeng/select';
import { lastValueFrom } from 'rxjs';
import { OrderTrackingLookups } from '../order-tracking-lookups';
import { foldStageName, STAGE_NAME_MAX } from '../stage-names';

/** The picker's value for "Aşama verilmemiş": the piece is on no stage (as against `null`, none picked yet). */
export const NO_STAGE = 0;

/** The add row's id in the select's rows — never a stage's, never a value the picker holds. */
const ADD_ROW = -1;

/** The problem code of the server's answer to a stage name some stage has (`OrderTrackingErrors.DuplicateName`). */
const DUPLICATE_NAME = 'OrderTracking.Lookup.DuplicateName';

/** A row of the select: a stage, "no stage yet", or the offer to add the name typed. */
interface StageOption {
  id: number;
  name: string;
}

/**
 * A box to pick a production stage from, which also adds one: a name typed that no stage has makes the first row
 * "‘P19’ aşamasını ekle", and one tap creates the stage and picks it — the person at the counter need not leave the
 * screen to open the settings. "Aşama verilmemiş" follows it, then every stage.
 *
 * <p><b>Whatever a tenant role may do here.</b> Adding goes through the add-only endpoint every tenant role may call;
 * renaming, recolouring and deleting stay on the settings page.</p>
 *
 * <p><b>A name that exists is never offered.</b> The comparison is the settings search's ({@link foldStageName}): case
 * and Turkish marks aside, so a typed "cilada" is not a new stage when "Çilada" exists. If another tab added the name
 * meanwhile, the server answers that it is taken, and the picker reads the setup again and picks the stage that has it.</p>
 *
 * <p><b>The box shuts while the add is out</b> ({@link adding}), so a second tap cannot send the same name again — the
 * server cannot always answer such a race with a refusal. A refusal puts the box back to what the picker holds, as
 * the interceptor's toast says why.</p>
 */
@Component({
  selector: 'app-stage-picker',
  host: { class: 'block' },
  imports: [FormsModule, Select],
  template: `
    <!-- A standalone control that works as it is picked, so ngModel is split around the handler: an add that fails
         must put the box back. The filter is forgotten when the panel closes, here and in the select alike.
         The select's own filter is PrimeNG's 'contains', which strips accents from both sides before it compares, so a
         name typed without its Turkish marks still finds its stage (and the add row is withheld for it, as the fold
         says it exists). filterLocale 'en' keeps a typed capital I a plain i: in 'tr' it would become the dotless one
         and "ÇILADA" would no longer find "Çilada". The 'typing a name' specs draw the real box and pin both. -->
    <p-select
      [ngModel]="boxValue()"
      (ngModelChange)="pick($event)"
      [options]="options()"
      optionLabel="name"
      optionValue="id"
      [filter]="true"
      filterLocale="en"
      [resetFilterOnHide]="true"
      (onFilter)="filterText.set($event.filter ?? '')"
      (onHide)="hidden()"
      [filterPlaceholder]="t('orderTracking.list.stageSearch')"
      [emptyFilterMessage]="t('orderTracking.list.stageNone')"
      [placeholder]="t('orderTracking.field.stage')"
      [ariaLabel]="t('orderTracking.field.stage')"
      [disabled]="disabled() || adding()"
      [loading]="adding()"
      [fluid]="true"
    >
      <ng-template #item let-option>
        @if (option.id === addRow) {
          <span class="flex items-center gap-2 break-words whitespace-normal">
            <i class="pi pi-plus" aria-hidden="true"></i>
            <span>{{ t('orderTracking.stagePicker.add', { name: option.name }) }}</span>
          </span>
        } @else {
          {{ option.name }}
        }
      </ng-template>
    </p-select>
  `,
})
export class StagePicker {
  private readonly api = inject(OrderTrackingService);
  private readonly lookups = inject(OrderTrackingLookups);
  protected readonly t = injectT();
  protected readonly addRow = ADD_ROW;

  /** The stage picked: an id, {@link NO_STAGE} for "Aşama verilmemiş", null while none is picked. */
  readonly value = model<number | null>(null);

  /** The parent shuts the box (a request of its own is out); it is shut while a stage is added in any case. */
  readonly disabled = input(false);

  private readonly stages = computed(() => this.lookups.setup()?.stages ?? []);

  /** Every stage's name as the add row compares it, folded once per change of the stages, not once per key. */
  private readonly foldedNames = computed(
    () => new Set(this.stages().map((stage) => foldStageName(stage.name))),
  );

  /** What is typed in the select's filter box — forgotten when its panel closes. */
  protected readonly filterText = signal('');

  /**
   * The name the add row offers: what is typed, without the spaces round it, when a stage can have it — at least one
   * letter, at most {@link STAGE_NAME_MAX} — and no stage has it already. Null: no add row.
   */
  protected readonly addName = computed(() => {
    const name = this.filterText().trim();
    if (!name || name.length > STAGE_NAME_MAX) return null;
    return this.foldedNames().has(foldStageName(name)) ? null : name;
  });

  /** The add row first, within reach of the thumb without a scroll; then "no stage yet", then the stages. */
  protected readonly options = computed<StageOption[]>(() => {
    const name = this.addName();
    return [
      ...(name ? [{ id: ADD_ROW, name }] : []),
      { id: NO_STAGE, name: this.t('orderTracking.list.withoutStage') },
      ...this.stages(),
    ];
  });

  /**
   * What the select is told its value is: the held value. The select moves to what was picked before it says so, so a
   * pick the picker does not take as it is — the add row — is written here at once. Putting the box back is then a real
   * change of this signal; written to a held value that never changed, it would be none, and the select would never be
   * told and would keep the add row as its value.
   */
  protected readonly boxValue = linkedSignal(() => this.value());

  /** A stage is being added: the box is shut and shows it is busy. */
  protected readonly adding = signal(false);

  /** The panel closed: the typed name goes with it — but not while the add it started is out, which still draws it. */
  protected hidden(): void {
    if (!this.adding()) this.filterText.set('');
  }

  protected async pick(id: number | null): Promise<void> {
    if (id !== ADD_ROW) {
      this.value.set(id);
      return;
    }
    this.boxValue.set(id);
    await this.add();
  }

  /**
   * One tap on the add row: the server creates the stage, the panel takes it in, the box picks it. A taken name picks
   * the stage that has it; any other refusal puts the box back — the interceptor's toast says why, which for a taken
   * name is also the reason that stage is picked.
   */
  private async add(): Promise<void> {
    // The box is shut while a request is out, so no tap gets here twice; this holds any other caller to one request.
    if (this.adding()) return;
    const name = this.addName();
    if (!name) {
      this.boxValue.set(this.value());
      return;
    }
    this.adding.set(true);
    try {
      const stage = await this.send(name);
      if (stage) {
        // The panel first: the box must hold an id a row has.
        this.lookups.addStage(stage);
        this.value.set(stage.id);
      }
    } finally {
      this.adding.set(false);
      this.filterText.set('');
      // Whatever came of it, the box shows what the picker holds. A refusal, or a taken name that turned out to be the
      // stage already held (so `value` did not change), would leave it on the add row it moved to.
      this.boxValue.set(this.value());
    }
  }

  /**
   * The stage the server created, or null when it refused. The `try` is the request alone: a failure of the code that
   * takes the answer in is not a refusal, and must not be taken for one after the server has made the stage.
   */
  private async send(name: string): Promise<ProductionStageDto | null> {
    try {
      return await lastValueFrom(this.api.addProductionStage({ name }));
    } catch (error) {
      if (apiProblem(error)?.code === DUPLICATE_NAME) await this.pickExisting(name);
      return null;
    }
  }

  /** The name was taken meanwhile: read the setup again, so the panel has the stage too, and pick it. */
  private async pickExisting(name: string): Promise<void> {
    let setup: OrderTrackingSetupDto;
    try {
      setup = await lastValueFrom(this.api.getOrderTrackingSetup());
    } catch {
      // The interceptor said why.
      return;
    }
    this.lookups.put(setup);
    const folded = foldStageName(name);
    const existing = setup.stages.find((stage) => foldStageName(stage.name) === folded);
    if (existing) this.value.set(existing.id);
  }
}
