import {
  Component,
  computed,
  effect,
  inject,
  input,
  linkedSignal,
  model,
  output,
  signal,
} from '@angular/core';
import { form, maxLength, required } from '@angular/forms/signals';
import { rxResource } from '@angular/core/rxjs-interop';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { CreateVaultCommand, UpdateVaultCommand, VaultDto } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog } from '@shared/ui';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { MultiSelect } from 'primeng/multiselect';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';
import { FormsModule } from '@angular/forms';

/**
 * Open a drawer, or rename, move, close and re-staff one.
 *
 * Staff are edited here rather than behind a second dialog because assigning them <b>is</b> the
 * authorization decision — a drawer with nobody on it is one only an admin can reach, and that has to
 * be visible at the moment the drawer is created rather than discovered later by a seller who cannot
 * open it.
 */
@Component({
  selector: 'app-vault-form-dialog',
  imports: [
    AppDialog,
    FormsModule,
    FloatLabel,
    InputText,
    MultiSelect,
    Select,
    Textarea,
    ToggleSwitch,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-form-dialog.html',
})
export class VaultFormDialog {
  private readonly api = inject(VaultsService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The drawer being edited, or null to open a new one. */
  readonly vault = input<VaultDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEdit = computed(() => this.vault() !== null);

  // Soft-deleted accounts are filtered out here, unlike the filter dropdowns that keep them: this
  // list *acts* on a user, and handing a drawer to someone who has left is not a thing to offer.
  protected readonly userOptions = computed(() =>
    this.lookup
      .users()
      .filter((u) => !u.isDeleted)
      .map((u) => ({ value: u.id, label: u.fullName })),
  );

  protected readonly storeOptions = computed(() =>
    this.lookup.stores().map((s) => ({ value: s.id, label: s.name })),
  );

  /**
   * Who is currently on the drawer. Fetched rather than carried on `VaultDto`, which holds only a
   * count — the list is wanted by exactly this dialog, and putting it on every row of the admin
   * table would be a join per row for a number nobody reads.
   */
  private readonly assignedResource = rxResource({
    // `undefined` is the only way to say "fetch nothing yet" — faking it inside `stream` with an
    // empty observable would report `resolved` for data never fetched, and seed the multiselect
    // empty over a drawer that has staff.
    params: () => {
      const id = this.vault()?.id;

      return id && this.visible() ? { id } : undefined;
    },
    stream: ({ params }) => this.api.getVaultUsers(params.id),
  });

  protected readonly assignedUserIds = signal<number[]>([]);

  constructor() {
    // Seeded from the fetch rather than from `linkedSignal`, because the source is a request that
    // resolves after the dialog is already open — a linked signal would seed once, from empty.
    effect(() => {
      const assigned = this.assignedResource.value();
      this.assignedUserIds.set(assigned?.map((u) => u.userId) ?? []);
    });
  }

  private readonly draft = linkedSignal({
    source: () => ({ vault: this.vault(), open: this.visible() }),
    computation: ({ vault }) => ({
      name: vault?.name ?? '',
      code: vault?.code ?? '',
      description: vault?.description ?? '',
      storeId: vault?.storeId ?? this.lookup.stores()[0]?.id ?? 0,
      isActive: vault?.isActive ?? true,
    }),
  });

  protected readonly vaultForm = form(
    this.draft,
    (path) => {
      requiredWhenTouched(path.name);
      maxLength(path.name, 100);
      maxLength(path.code, 20);
      maxLength(path.description, 500);
      required(path.storeId);
    },
    {
      submission: {
        action: async (field) => {
          const draft = this.draft();
          const existing = this.vault();

          const shared = {
            name: draft.name.trim(),
            code: draft.code.trim() || null,
            description: draft.description.trim() || null,
            storeId: draft.storeId,
            assignedUserIds: this.assignedUserIds(),
          };

          const failure = existing
            ? await submitToApi(field, (o) =>
                this.api.updateVault(
                  existing.id,
                  {
                    ...shared,
                    id: existing.id,
                    isActive: draft.isActive,
                  } satisfies UpdateVaultCommand,
                  o,
                ),
              )
            : await submitToApi(field, (o) =>
                this.api.createVault(shared satisfies CreateVaultCommand, o),
              );

          if (failure) return failure;

          this.toast.success(this.t('vault.saved'));
          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
