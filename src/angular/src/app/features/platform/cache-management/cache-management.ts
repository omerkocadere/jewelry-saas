import { Component, computed, inject, LOCALE_ID, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { CacheManagementService } from '@core/api/cache-management/cache-management.service';
import type { CacheTagInfo } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper, ToastHelper } from '@core/ui';
import { injectBoundRefusal } from '@shared/forms';
import { AppDialog, EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { Tooltip } from 'primeng/tooltip';
import { lastValueFrom } from 'rxjs';

/** The smallest id a tenant has. */
const MIN_TENANT_ID = 1;

@Component({
  selector: 'app-cache-management',
  templateUrl: './cache-management.html',
  imports: [
    AppDialog,
    ButtonDirective,
    CardModule,
    EmptyState,
    FormsModule,
    InputNumberModule,
    LoadError,
    MessageModule,
    PageHeader,
    SkeletonModule,
    TableModule,
    TagModule,
    Tooltip,
  ],
})
export class CacheManagement {
  /** Feeds p-inputnumber so number parsing follows the app locale, not the browser's. */
  protected readonly locale = inject(LOCALE_ID);

  private readonly api = inject(CacheManagementService);
  private readonly confirmation = inject(ConfirmDialogHelper);
  private readonly toastHelper = inject(ToastHelper);
  private readonly boundRefusal = injectBoundRefusal();
  protected readonly t = injectT();

  /**
   * Cache tags. Toast suppressed because the template surfaces a failure inline off `error()` —
   * without it the same failure would hit the user twice, as a global toast and as the inline message.
   */
  readonly tagsResource = rxResource({
    stream: () => this.api.getTags(suppressErrors()),
  });

  /**
   * The one guarded read of the resource — reading `value()` of an errored resource THROWS
   * (ResourceValueError), and the counts below plus the table all read it while rendering, so an
   * unguarded read takes the page down before the error banner beside it can paint.
   */
  readonly tags = computed(() => (this.tagsResource.hasValue() ? this.tagsResource.value() : []));

  /** Summary counts — computed from loaded tags for template binding. */
  readonly tenantScopedCount = computed(() => this.tags().filter((t) => t.isTenantScoped).length);
  readonly globalCount = computed(() => this.tags().filter((t) => !t.isTenantScoped).length);

  // ===== Tenant-Scoped Tag Clear Dialog =====

  readonly selectedTenantTag = signal<CacheTagInfo | null>(null);
  readonly tenantIdInput = signal<number | null>(null);
  readonly tenantTagClearing = signal(false);

  /** Why the id in the box is not taken, in the sentence a form's own bound would use; else null. */
  protected readonly tenantIdRefusal = computed(() =>
    this.boundRefusal(this.tenantIdInput(), { least: MIN_TENANT_ID }, () =>
      this.t('cache.dialogTenantIdLabel'),
    ),
  );

  /**
   * Full formatted tag: t:{tenantId}:{tag} — or nothing while the box holds no tenant's id.
   *
   * <p><b>A typed 0 is no id, read here rather than prevented in the box.</b> The box used to be told
   * a least of 1, and PrimeNG's number box enforces a bound by moving the figure: as focus left it a
   * typed 0 became 1, and the button then cleared the cache of tenant 1. The box now keeps what was
   * typed, and {@link tenantIdRefusal} says why nothing is offered for it.</p>
   */
  readonly resolvedTag = computed(() => {
    const tag = this.selectedTenantTag();
    const id = this.tenantIdInput();
    // A whole number, not merely "not empty": the bound check says nothing about a box that holds
    // no figure, and a tag is built from this one — `t:NaN:products` must not be a tag to clear.
    return tag && id !== null && Number.isInteger(id) && this.tenantIdRefusal() === null
      ? `t:${id}:${tag.tag}`
      : null;
  });

  /** Opens the tenant ID selection dialog for a tenant-scoped tag. */
  openTenantTagDialog(tagInfo: CacheTagInfo): void {
    this.tenantIdInput.set(null);
    this.selectedTenantTag.set(tagInfo);
  }

  /** Closes the dialog without action. */
  closeTenantTagDialog(): void {
    this.selectedTenantTag.set(null);
  }

  /** Submits the tenant-scoped tag clear after validation. */
  async submitTenantTagClear(): Promise<void> {
    const fullTag = this.resolvedTag();
    if (!fullTag) return;

    this.tenantTagClearing.set(true);
    try {
      await lastValueFrom(this.api.clearByTag(fullTag));
      this.closeTenantTagDialog();
      this.toastHelper.success(this.t('cache.clearSuccess', { tag: fullTag }));
    } catch {
      this.toastHelper.error(this.t('cache.clearError', { tag: fullTag }));
    } finally {
      this.tenantTagClearing.set(false);
    }
  }

  /** Clears the entire cache after SuperAdmin confirmation. */
  clearAll(): void {
    this.confirmation.confirmAction(() => this.api.clearAll(), {
      header: this.t('cache.clearAllHeader'),
      message: this.t('cache.clearAllMessage'),
      severity: 'warn',
      acceptLabel: this.t('cache.dialogClear'),
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: this.t('cache.clearAllSuccess'),
    });
  }

  /** Clears cache for a global (non-tenant-scoped) tag. */
  clearGlobalTag(tagInfo: CacheTagInfo): void {
    this.confirmation.confirmAction(() => this.api.clearByTag(tagInfo.tag), {
      header: this.t('cache.clearGlobalHeader'),
      message: this.t('cache.clearGlobalMessage', { tag: tagInfo.tag }),
      icon: 'pi pi-exclamation-triangle',
      severity: 'warn',
      acceptLabel: this.t('cache.dialogClear'),
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: this.t('cache.clearGlobalSuccess', { tag: tagInfo.tag }),
    });
  }
}
