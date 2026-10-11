import {
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  model,
  output,
  untracked,
} from '@angular/core';
import { disabled, form, maxLength } from '@angular/forms/signals';
import { rxResource } from '@angular/core/rxjs-interop';
import { valueOr } from '@core/utils/resource-value';
import { VaultsService } from '@core/api/vaults/vaults.service';
import type { CreateVaultCommand, UpdateVaultCommand, VaultDto } from '@core/api/models';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { requiredWhenTouched, SIGNAL_FORM, submitToApi } from '@shared/forms';
import { AppDialog, UserName } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Chip } from 'primeng/chip';
import { FloatLabel } from 'primeng/floatlabel';
import { InputText } from 'primeng/inputtext';
import { Select } from 'primeng/select';
import { Textarea } from 'primeng/textarea';
import { ToggleSwitch } from 'primeng/toggleswitch';

/**
 * Open a drawer, or rename, move, close, re-staff and — while nothing refers to it — delete one.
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
    ButtonDirective,
    Chip,
    FloatLabel,
    InputText,
    Select,
    Textarea,
    ToggleSwitch,
    UserName,
    SIGNAL_FORM,
  ],
  templateUrl: './vault-form-dialog.html',
})
export class VaultFormDialog {
  private readonly api = inject(VaultsService);
  private readonly lookup = inject(LookupData);
  private readonly toast = inject(ToastHelper);
  private readonly confirm = inject(ConfirmDialogHelper);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The drawer being edited, or null to open a new one. */
  readonly vault = input<VaultDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEdit = computed(() => this.vault() !== null);

  /**
   * Its store's own kasa: it stays in that store — the server refuses the move — and everyone in the
   * store already works it, so the staff list only adds people from elsewhere.
   */
  protected readonly isStoreDefault = computed(() => this.vault()?.isStoreDefault ?? false);

  /**
   * Nothing refers to it, so it can still be removed — the server's answer on the row, not a guess
   * made here, because "nothing refers to it" is eight tables the browser cannot see. A drawer with a
   * history can only be closed, and the form says so beside the switch that closes it.
   */
  protected readonly canDelete = computed(() => this.vault()?.canDelete ?? false);

  /**
   * Asks first, then deletes and hands the list back its row. The server re-asks the same question
   * (`VaultHistory`): a movement may have landed since the list was read, and then it refuses with the
   * reason, which the global interceptor reports.
   */
  protected confirmDelete(): void {
    const existing = this.vault();
    if (!existing) return;

    this.confirm.confirmDelete(() => this.api.deleteVault(existing.id), {
      message: this.t('vault.confirmDelete', { name: existing.name }),
      successMessage: this.t('vault.deleted'),
      onSuccess: () => {
        this.visible.set(false);
        this.saved.emit();
      },
    });
  }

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
    // empty observable would report `resolved` for data never fetched, and seed the staff picker
    // empty over a drawer that has staff.
    params: () => {
      const id = this.vault()?.id;

      return id && this.visible() ? { id } : undefined;
    },
    stream: ({ params }) => this.api.getVaultUsers(params.id),
  });

  /** Who is on the drawer as the server last said — `undefined` while loading, and after a failed
   *  fetch. `valueOr`, never a bare `value()`: reading an errored resource throws. */
  private readonly assignedFromServer = valueOr(this.assignedResource, undefined);

  /**
   * Seeded from the fetch, writable by the staff picker in between. A linked signal recomputes with
   * its source, so the request resolving after the dialog is already open reseeds it — and closing
   * the dialog (params back to `undefined`) resets it to empty for the next open.
   */
  protected readonly assignedUserIds = linkedSignal(
    () => this.assignedFromServer()?.map((u) => u.userId) ?? [],
  );

  /**
   * The staff picker's field — a Signal Form of its own over {@link assignedUserIds}, because the
   * picker sits inside `<form [formRoot]>`, where `ngModel` would put a second form directive on the
   * same element. Not a member of {@link draft}: that model reseeds with the dialog, this one with
   * a fetch that can land after it opens. The submit reads the signal.
   */
  protected readonly staffForm = form(this.assignedUserIds);

  /**
   * The picker's chips. An account deleted since has no option to pick, so its name comes from the
   * server's list, marked — it stays on the drawer until someone unticks it, and they can only untick
   * what they can see. Dropping it here left it on every save, invisible and unremovable.
   */
  protected readonly assignedUsers = computed(() => {
    const live = new Map(this.userOptions().map((u) => [u.value, u.label]));
    const held = new Map((this.assignedFromServer() ?? []).map((u) => [u.userId, u]));

    return this.assignedUserIds().map((id) => ({
      value: id,
      label: held.get(id)?.fullName ?? live.get(id) ?? '',
      deleted: held.get(id)?.isDeleted ?? false,
    }));
  });

  /** A chip's remove button sits inside the picker's box, so the click must not open the list. */
  protected unassign(event: Event, userId: number): void {
    event.stopPropagation();
    this.assignedUserIds.update((ids) => ids.filter((id) => id !== userId));
  }

  /**
   * Editing an existing drawer before its staff list has landed — or after that fetch failed.
   * Saving then would write an empty list over whoever is on the drawer, so the footer's submit
   * waits on it. The failure itself is the global toast's to report: this dialog shows no inline
   * error, and reopening retries the fetch.
   */
  protected readonly staffPending = computed(
    () => this.isEdit() && !this.assignedResource.hasValue(),
  );

  // The default store is read untracked, as in `ProductFormDialog`: a linkedSignal's computation
  // tracks what it reads, and the store list landing while "Yeni kasa" is open — a cold session —
  // would re-seed the draft and wipe what had been typed. Reopening picks up the list.
  private readonly draft = linkedSignal({
    source: () => ({ vault: this.vault(), open: this.visible() }),
    computation: ({ vault }) => ({
      name: vault?.name ?? '',
      code: vault?.code ?? '',
      description: vault?.description ?? '',
      storeId: vault?.storeId ?? untracked(this.lookup.stores)[0]?.id ?? 0,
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
      requiredWhenTouched(path.storeId);
      disabled(path.storeId, { when: () => this.isStoreDefault() });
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
