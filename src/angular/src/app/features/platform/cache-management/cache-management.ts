import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { rxResource } from '@angular/core/rxjs-interop';
import { CacheManagementClient, CacheTagInfo } from '@core/api/api-client';
import { ConfirmDialogHelper, ToastHelper } from '@core/services';
import { PageHeaderComponent } from '@shared/ui';
import { ButtonModule } from 'primeng/button';
import { CardModule } from 'primeng/card';
import { DialogModule } from 'primeng/dialog';
import { InputNumberModule } from 'primeng/inputnumber';
import { MessageModule } from 'primeng/message';
import { SkeletonModule } from 'primeng/skeleton';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { TooltipModule } from 'primeng/tooltip';
import { finalize } from 'rxjs';

@Component({
  selector: 'app-cache-management',
  templateUrl: './cache-management.html',
  imports: [
    FormsModule,
    PageHeaderComponent,
    ButtonModule,
    CardModule,
    DialogModule,
    InputNumberModule,
    MessageModule,
    SkeletonModule,
    TableModule,
    TagModule,
    TooltipModule,
  ],
})
export class CacheManagement {
  private readonly api = inject(CacheManagementClient);
  private readonly confirmation = inject(ConfirmDialogHelper);
  private readonly toastHelper = inject(ToastHelper);

  /** Cache tags loaded via rxResource — signal-based with loading/error states. */
  readonly tagsResource = rxResource({
    stream: () => this.api.getTags(),
  });

  /** Summary counts — computed from loaded tags for template binding. */
  readonly tenantScopedCount = computed(
    () => this.tagsResource.value()?.filter((t) => t.isTenantScoped).length ?? 0,
  );
  readonly globalCount = computed(
    () => this.tagsResource.value()?.filter((t) => !t.isTenantScoped).length ?? 0,
  );

  // ===== Tenant-Scoped Tag Clear Dialog =====

  readonly selectedTenantTag = signal<CacheTagInfo | null>(null);
  readonly tenantIdInput = signal<number | null>(null);
  readonly tenantTagClearing = signal(false);

  /** Full formatted tag: t:{tenantId}:{tag}. */
  readonly resolvedTag = computed(() => {
    const tag = this.selectedTenantTag();
    const id = this.tenantIdInput();
    return tag && id != null ? `t:${id}:${tag.tag}` : null;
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
  submitTenantTagClear(): void {
    const fullTag = this.resolvedTag();
    if (!fullTag) return;

    this.tenantTagClearing.set(true);
    this.api
      .clearByTag(fullTag)
      .pipe(finalize(() => this.tenantTagClearing.set(false)))
      .subscribe({
        next: () => {
          this.closeTenantTagDialog();
          this.toastHelper.success(`"${fullTag}" önbelleği başarıyla temizlendi`, 'Önbellek');
        },
        error: () => {
          this.toastHelper.error(`"${fullTag}" temizlenirken hata oluştu. Lütfen tekrar deneyin.`);
        },
      });
  }

  /** Clears the entire cache after SuperAdmin confirmation. */
  clearAll(): void {
    this.confirmation.confirmAction(() => this.api.clearAll(), {
      header: 'Tüm Önbelleği Temizle',
      message:
        'Tüm önbellek temizlenecek. Bu işlem veritabanı yükünde geçici bir artışa neden olabilir. Devam etmek istiyor musunuz?',
      severity: 'warn',
      acceptLabel: 'Temizle',
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: 'Tüm önbellek başarıyla temizlendi',
    });
  }

  /** Clears cache for a global (non-tenant-scoped) tag. */
  clearGlobalTag(tagInfo: CacheTagInfo): void {
    this.confirmation.confirmAction(() => this.api.clearByTag(tagInfo.tag), {
      header: 'Tag Önbelleğini Temizle',
      message: `"${tagInfo.tag}" tag'ine ait tüm önbellek girdileri temizlenecek. Devam etmek istiyor musunuz?`,
      icon: 'pi pi-exclamation-triangle',
      severity: 'warn',
      acceptLabel: 'Temizle',
      acceptIcon: 'pi pi-trash',
      acceptSeverity: 'danger',
      successMessage: `"${tagInfo.tag}" önbelleği başarıyla temizlendi`,
    });
  }
}
