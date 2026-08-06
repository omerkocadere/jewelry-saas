import { Component, computed, inject, input, linkedSignal, model, output } from '@angular/core';
import { email, form, hidden, maxLength } from '@angular/forms/signals';
import type {
  CreateUserCommand,
  UpdateUserCommand,
  UsageInfoDto,
  UserProfileDto,
} from '@core/api/models';
import { UsersService } from '@core/api/users/users.service';
import { AppRoles } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { SIGNAL_FORM, requiredWhenTouched, submitToApi } from '@shared/forms';
import { DialogHeader } from '@shared/ui';
import { phoneDigits } from '@shared/utils/phone';
import { ButtonDirective } from 'primeng/button';
import { Dialog } from 'primeng/dialog';
import { FloatLabel } from 'primeng/floatlabel';
import { InputMaskDirective } from 'primeng/inputmask';
import { InputText } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { Select } from 'primeng/select';

/**
 * The two roles that belong to one store. `TenantAdmin` is the tenant-wide one, and both command
 * validators say so the same way — a `When(role is StoreStaff or StockOfficer)` around a
 * `NotNull()` on `StoreId`.
 */
const isStoreScoped = (role: string): boolean =>
  role === AppRoles.StoreStaff || role === AppRoles.StockOfficer;

/**
 * No `O/0` or `I/l/1`, and no character with meaning in HTML — an admin reads this off the screen
 * and types it into a message, and the dialog renders it through `innerHTML`.
 */
const STARTER_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789!#%*+-=?@';

/**
 * A fresh starter password per account, from the platform CSPRNG.
 *
 * It replaces a single hardcoded `Temp123!` that every user in every tenant was created with. That
 * value shipped in the bundle *and* in all three translation files, so anyone who had ever seen one
 * account created could sign into any newly provisioned account, in any tenant, before its owner
 * first signed in. Generating here needs no backend change — `CreateUserCommand` already carries
 * the password.
 *
 * What this does *not* fix: nothing still forces a change at first sign-in. That one is a backend
 * change, and until it lands the window is only as short as the admin is prompt.
 */
function generateStarterPassword(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(14));
  return Array.from(bytes, (b) => STARTER_ALPHABET[b % STARTER_ALPHABET.length]).join('');
}

@Component({
  selector: 'app-user-form-dialog',
  imports: [
    Dialog,
    ButtonDirective,
    InputText,
    InputMaskDirective,
    Select,
    FloatLabel,
    Message,
    UsageIndicator,
    DialogHeader,
    SIGNAL_FORM,
  ],
  templateUrl: './user-form-dialog.html',
})
export class UserFormDialog {
  private readonly api = inject(UsersService);
  private readonly toast = inject(ToastHelper);
  protected readonly lookup = inject(LookupData);
  protected readonly t = injectT();

  readonly visible = model.required<boolean>();
  /** The user being edited, or `null` to create one. */
  readonly user = input<UserProfileDto | null>(null);
  readonly usage = input<UsageInfoDto | null>(null);
  readonly saved = output<void>();

  protected readonly isEditMode = computed(() => this.user() !== null);

  protected readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('users.formEditTitle') : this.t('users.formCreateTitle'),
  );

  /**
   * One more user would exceed the plan's seats, so the save is blocked before it is attempted —
   * `CreateUserCommandHandler` rejects it anyway. Editing an existing user adds no seat.
   */
  protected readonly seatLimitReached = computed(() => {
    const usage = this.usage();
    return !this.isEditMode() && usage !== null && usage.userCount >= usage.limits.seatCount;
  });

  protected readonly roleOptions = computed<{ label: string; value: string }[]>(() => [
    { label: this.t('users.roleStoreStaff'), value: AppRoles.StoreStaff },
    { label: this.t('users.roleStockOfficer'), value: AppRoles.StockOfficer },
    { label: this.t('users.roleAdmin'), value: AppRoles.TenantAdmin },
  ]);

  /**
   * Re-rolled each time the dialog opens, so the value the admin is shown is the value submitted,
   * and it stays put while they type. Only create mode uses it.
   */
  protected readonly starterPassword = linkedSignal({
    source: this.visible,
    computation: () => generateStarterPassword(),
  });

  /**
   * Re-seeded from `user()` every time the dialog opens. The component stays mounted between users,
   * so without this the next admin to open it would find the previous one's details still typed in.
   *
   * `linkedSignal` and not an `effect` that patches the form: Angular asks outright to *"avoid using
   * effects for propagation of state changes"*. `user()` is read inside `computation`, which runs in
   * a reactive context, so it is a dependency just like `source`.
   */
  private readonly draft = linkedSignal({
    source: this.visible,
    computation: () => {
      const user = this.user();
      return {
        email: user?.email ?? '',
        firstName: user?.firstName ?? '',
        lastName: user?.lastName ?? '',
        // The mask formats the bare digits the API returns back into "(555) 123-4567".
        phoneNumber: user?.phoneNumber ?? '',
        // One role per user by contract — both commands take a single `role` string.
        role: user?.roles[0] ?? (AppRoles.StoreStaff as string),
        storeId: user?.storeId ?? null,
      };
    },
  });

  protected readonly userForm = form(
    this.draft,
    (path) => {
      // Mirrors `CreateUserCommandValidator` and `UpdateUserCommandValidator`, which agree field for
      // field. The 50-character ceilings are theirs — the old reactive form allowed 100 on the
      // names, so a 60-character surname passed the UI and came back rejected.
      requiredWhenTouched(path.email);
      email(path.email);
      maxLength(path.email, 50);

      requiredWhenTouched(path.firstName);
      maxLength(path.firstName, 50);

      requiredWhenTouched(path.lastName);
      maxLength(path.lastName, 50);

      // No rule on the phone. The server's only constraint is `MaximumLength(15)` on the digits and
      // the `(999) 999-9999` mask cannot produce more than ten, so the rule could never fire.

      // No rule on the role either: `p-select` has no clear button here and the field is seeded, so
      // it cannot be emptied.

      // A tenant-wide admin has no store. `hidden` rather than a second condition on `required`,
      // because a hidden field is skipped by validation outright (`shouldSkipValidation` is
      // `hidden() || disabled() || readonly() || isOrphaned()`) — and the template reads the same
      // flag, so one rule decides both whether the row shows and whether it has to be filled.
      hidden(path.storeId, { when: ({ valueOf }) => !isStoreScoped(valueOf(path.role)) });
      requiredWhenTouched(path.storeId);
    },
    {
      submission: {
        action: async (field) => {
          const { email, firstName, lastName, phoneNumber, role, storeId } = this.draft();

          const shared = {
            email,
            firstName,
            lastName,
            // The masked input hands back "(555) 123-4567"; the API stores bare digits.
            phoneNumber: phoneDigits(phoneNumber),
            role,
            // The store box is hidden for a tenant-wide role, so whatever was picked before the
            // role changed must not ride along. The handler forces the same thing server-side.
            storeId: isStoreScoped(role) ? storeId : null,
          };

          const user = this.user();

          if (user) {
            const userId = String(user.id);
            const command: UpdateUserCommand = { ...shared, userId };

            const failure = await submitToApi(field, (o) =>
              this.api.updateUser(userId, command, o),
            );
            if (failure) return failure;

            this.toast.success(this.t('users.formUpdateSuccess'));
          } else {
            const password = this.starterPassword();
            const command: CreateUserCommand = { ...shared, password };

            const failure = await submitToApi(field, (o) => this.api.createUser(command, o));
            if (failure) return failure;

            // Repeated in the toast because the dialog closes on the next line and takes the
            // message that showed it with it — this is the admin's last chance to read it.
            this.toast.success(this.t('users.formCreateSuccess', { password }));
          }

          this.visible.set(false);
          this.saved.emit();
          return undefined;
        },
      },
    },
  );
}
