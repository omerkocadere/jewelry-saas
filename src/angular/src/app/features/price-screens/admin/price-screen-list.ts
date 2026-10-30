import { DOCUMENT } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import type { PriceScreenSummaryDto } from '@core/api/models';
import { PriceScreensService } from '@core/api/price-screens/price-screens.service';
import { injectT, LanguageManager } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { ConfirmDialogHelper } from '@core/ui';
import { reloadWhile } from '@core/utils/reload-while';
import { formatRelativeTime, injectMinuteTick } from '@core/utils/relative-time';
import { valueOr } from '@core/utils/resource-value';
import { EmptyState, LoadError, PageHeader } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { Tag } from 'primeng/tag';
import { PriceScreenEditDialog } from './price-screen-edit-dialog';
import { PriceScreenPairDialog } from './price-screen-pair-dialog';
import { PriceScreenSettings } from './price-screen-settings';

/** How often the online badges are re-read, so a TV paired a moment ago shows as connected soon after. */
const STATUS_REFRESH_MS = 30_000;

interface ScreenStatus {
  readonly label: string;
  readonly severity: 'success' | 'secondary';
}

/**
 * `/admin/price-screens` — the tenant's TVs: add one by the code it shows, say what each one shows, see
 * which are on; and below them, what every screen shares (the logo, and whether kurlar are shown).
 *
 * <p>Whether a TV is on is the server's call (`isOnline`) — it knows how often an open screen checks
 * in; this page only words it, and re-reads the list while there is a screen to report on.</p>
 */
@Component({
  selector: 'app-price-screen-list',
  imports: [
    ButtonDirective,
    EmptyState,
    LoadError,
    PageHeader,
    PriceScreenEditDialog,
    PriceScreenPairDialog,
    PriceScreenSettings,
    Skeleton,
    Tag,
  ],
  templateUrl: './price-screen-list.html',
})
export class PriceScreenList {
  private readonly api = inject(PriceScreensService);
  private readonly confirm = inject(ConfirmDialogHelper);
  private readonly language = inject(LanguageManager);
  protected readonly t = injectT();

  // Toast suppressed: the template shows a failure inline, and without this the same failure would
  // hit the user twice.
  private readonly resource = rxResource({
    params: () => ({}),
    stream: () => this.api.getPriceScreens(suppressErrors()),
  });

  private readonly list = valueOr(this.resource, null);
  protected readonly screens = computed(() => this.list()?.screens ?? []);
  protected readonly assets = computed(() => this.list()?.assets ?? []);
  protected readonly logoUrl = computed(() => this.list()?.logoUrl ?? null);
  protected readonly loaded = computed(() => this.resource.hasValue());
  protected readonly isError = computed(() => this.resource.status() === 'error');

  /** What a TV's browser opens: this app's own address, so a test site's TVs pair with the test site. */
  protected readonly tvAddress = `${inject(DOCUMENT).location.host}/tv`;

  // "5 dakika önce" keeps counting while the page sits open — see `injectMinuteTick`.
  private readonly tick = injectMinuteTick();
  protected readonly statuses = computed(() => {
    this.tick();
    const locale = this.language.currentDateFnsLocale();

    return new Map(
      this.screens().map((screen): [number, ScreenStatus] => [
        screen.id,
        screen.isOnline
          ? { label: this.t('priceScreens.status.online'), severity: 'success' }
          : {
              label: screen.lastSeenAt
                ? this.t('priceScreens.status.lastSeen', {
                    time: formatRelativeTime(screen.lastSeenAt, locale),
                  })
                : this.t('priceScreens.status.never'),
              severity: 'secondary',
            },
      ]),
    );
  });

  protected readonly pairVisible = signal(false);
  protected readonly editVisible = signal(false);
  protected readonly editing = signal<PriceScreenSummaryDto | null>(null);

  constructor() {
    // Only while there is a screen to report on: a tenant with none has no badge to keep fresh.
    reloadWhile(
      computed(() => this.screens().length > 0),
      this.resource,
      STATUS_REFRESH_MS,
    );
  }

  protected reload(): void {
    this.resource.reload();
  }

  protected openPair(): void {
    this.pairVisible.set(true);
  }

  protected openEdit(screen: PriceScreenSummaryDto): void {
    this.editing.set(screen);
    this.editVisible.set(true);
  }

  /** The TV goes back to its pairing code on its next tick; the server clears its cookie. */
  protected confirmDelete(screen: PriceScreenSummaryDto): void {
    this.confirm.confirmDelete(() => this.api.deletePriceScreen(screen.id), {
      message: this.t('priceScreens.deleteConfirm', { name: screen.name }),
      successMessage: this.t('priceScreens.deleted'),
      onSuccess: () => this.resource.reload(),
    });
  }
}
