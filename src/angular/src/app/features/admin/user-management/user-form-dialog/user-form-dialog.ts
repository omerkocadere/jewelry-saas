import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  UsersClient,
  CreateUserCommand,
  UpdateUserCommand,
  UsageInfoDto,
  UserProfileDto,
} from '@core/api/api-client';
import { ToastHelper } from '@core/services';
import { injectT } from '@core/i18n';
import { AppRoles } from '@core/constants';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { DialogHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { DialogModule } from 'primeng/dialog';
import { FloatLabelModule } from 'primeng/floatlabel';
import { InputMask } from 'primeng/inputmask';
import { InputTextModule } from 'primeng/inputtext';
import { Message } from 'primeng/message';
import { SelectModule } from 'primeng/select';
import { distinctUntilChanged, finalize } from 'rxjs';

@Component({
  selector: 'app-user-form-dialog',
  imports: [
    ReactiveFormsModule,
    DialogModule,
    ButtonModule,
    InputTextModule,
    InputMask,
    SelectModule,
    FloatLabelModule,
    UsageIndicator,
    FieldErrors,
    DialogHeaderComponent,
    Message,
  ],
  templateUrl: './user-form-dialog.html',
})
export class UserFormDialog {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(UsersClient);
  private readonly messageHelper = inject(ToastHelper);
  private readonly destroyRef = inject(DestroyRef);
  protected readonly t = injectT();

  visible = model.required<boolean>();
  user = input<UserProfileDto | null>(null);
  usage = input<UsageInfoDto | null>(null); // Usage prop from parent
  saved = output<void>();

  readonly loading = signal(false);
  readonly isEditMode = computed(() => !!this.user());
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('users.formEditTitle') : this.t('users.formCreateTitle'),
  );

  readonly submitEnabled = computed(() => {
    if (this.isEditMode()) return true; // Edit mode always allowed
    const usageData = this.usage();
    if (!usageData) return true; // Loading state - allow
    if (usageData.limits.maxUsers === -1) return true; // Unlimited
    return usageData.userCount < usageData.limits.maxUsers;
  });

  readonly saveDisabled = computed(() => this.loading() || !this.submitEnabled());

  readonly roleOptions = computed(() => [
    { label: this.t('users.roleStaff'), value: AppRoles.TenantStaff },
    { label: this.t('users.roleAdmin'), value: AppRoles.TenantAdmin },
  ]);

  readonly userForm = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    firstName: ['', [Validators.required, Validators.maxLength(100)]],
    lastName: ['', [Validators.required, Validators.maxLength(100)]],
    phoneNumber: [''],
    role: [AppRoles.TenantStaff as string, Validators.required],
  });

  constructor() {
    // Sync user data to form (signal → form)
    toObservable(this.user)
      .pipe(
        distinctUntilChanged((prev, curr) => prev?.id === curr?.id),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((userData) => {
        if (userData) {
          this.userForm.patchValue({
            email: userData.email,
            firstName: userData.firstName,
            lastName: userData.lastName,
            phoneNumber: userData.phoneNumber ?? undefined,
            role: userData.roles[0] ?? AppRoles.TenantStaff,
          });
        } else {
          this.userForm.reset({ role: AppRoles.TenantStaff });
        }
      });
  }

  onSubmit(): void {
    if (this.userForm.invalid) {
      this.userForm.markAllAsTouched();
      return;
    }

    this.loading.set(true);
    const formValue = this.userForm.getRawValue();

    const successMessage = this.isEditMode()
      ? this.t('users.formUpdateSuccess')
      : this.t('users.formCreateSuccess');

    const handleSuccess = () => {
      this.messageHelper.success(successMessage);
      this.visible.set(false);
      this.saved.emit();
    };

    if (this.isEditMode()) {
      const userId = this.user()!.id.toString();
      const command: UpdateUserCommand = { ...formValue, userId: userId };

      this.api
        .updateUser(userId, command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    } else {
      const command: CreateUserCommand = {
        ...formValue,
        password: 'Temp123!', // temporary password
      };

      this.api
        .createUser(command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    }
  }
}
