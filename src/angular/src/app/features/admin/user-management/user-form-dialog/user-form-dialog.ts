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
import { takeUntilDestroyed, toObservable, toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  CreateUserCommand,
  UpdateUserCommand,
  UsageInfoDto,
  UserProfileDto,
  UsersClient,
} from '@core/api/api-client';
import { AppRoles } from '@core/constants';
import { LookupData } from '@core/data/lookup-data';
import { injectT } from '@core/i18n';
import { ToastHelper } from '@core/ui';
import { UsageIndicator } from '@features/admin/subscription/usage-indicator/usage-indicator';
import { FieldErrors } from '@shared/components/field-errors/field-errors';
import { DialogHeader } from '@shared/ui';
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
    DialogHeader,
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
  readonly lookupData = inject(LookupData);

  visible = model.required<boolean>();
  user = input<UserProfileDto | null>(null);
  usage = input<UsageInfoDto | null>(null);
  saved = output<void>();

  readonly loading = signal(false);
  readonly isEditMode = computed(() => !!this.user());
  readonly dialogTitle = computed(() =>
    this.isEditMode() ? this.t('users.formEditTitle') : this.t('users.formCreateTitle'),
  );

  readonly submitEnabled = computed(() => {
    if (this.isEditMode()) return true;
    const usageData = this.usage();
    if (!usageData) return true;
    return usageData.userCount < usageData.limits.seatCount;
  });

  readonly saveDisabled = computed(() => this.loading() || !this.submitEnabled());

  readonly roleOptions = computed(() => [
    { label: this.t('users.roleStoreStaff'), value: AppRoles.StoreStaff },
    { label: this.t('users.roleStockOfficer'), value: AppRoles.StockOfficer },
    { label: this.t('users.roleAdmin'), value: AppRoles.TenantAdmin },
  ]);

  readonly userForm = this.fb.group({
    email: ['', [Validators.required, Validators.email]],
    firstName: ['', [Validators.required, Validators.maxLength(100)]],
    lastName: ['', [Validators.required, Validators.maxLength(100)]],
    phoneNumber: [''],
    role: [AppRoles.StoreStaff as string, Validators.required],
    storeId: [null as number | null],
  });

  private readonly currentRole = toSignal(this.userForm.controls.role.valueChanges, {
    initialValue: AppRoles.StoreStaff,
  });

  /** True when the selected role requires a store assignment. */
  readonly isStoreScoped = computed(() => {
    const role = this.currentRole();
    return role === AppRoles.StoreStaff || role === AppRoles.StockOfficer;
  });

  constructor() {
    // Toggle storeId required validator when role changes
    this.userForm.controls.role.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((role) => {
        const storeCtrl = this.userForm.controls.storeId;
        if (role === AppRoles.StoreStaff || role === AppRoles.StockOfficer) {
          storeCtrl.setValidators([Validators.required]);
        } else {
          storeCtrl.clearValidators();
          storeCtrl.setValue(null);
        }
        storeCtrl.updateValueAndValidity();
      });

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
            role: userData.roles[0] ?? AppRoles.StoreStaff,
            storeId: (userData.storeId as number | null) ?? null,
          });
        } else {
          this.userForm.reset({ role: AppRoles.StoreStaff, storeId: null });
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
      const command: UpdateUserCommand = {
        ...formValue,
        userId,
        storeId: formValue.storeId ?? null,
      };

      this.api
        .updateUser(userId, command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    } else {
      const command: CreateUserCommand = {
        ...formValue,
        password: 'Temp123!',
        storeId: formValue.storeId ?? null,
      };

      this.api
        .createUser(command)
        .pipe(finalize(() => this.loading.set(false)))
        .subscribe({ next: handleSuccess });
    }
  }
}
