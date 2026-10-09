import { booleanAttribute, Component, DestroyRef, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { injectT } from '@core/i18n';
import { NavigationStore } from '@core/state';
import { FileDownloadHelper, ToastHelper } from '@core/ui';
import { format } from 'date-fns';
import { ButtonDirective } from 'primeng/button';
import { Observable } from 'rxjs';

/**
 * A timestamped workbook name, resolved at click time: `Satışlar-2026-08-24_18-42.xlsx`.
 *
 * <p>Returns a factory rather than a string on purpose — {@link ExportButton.fileName} calls it when
 * the button is pressed, and a tab left open for hours would otherwise download with the timestamp
 * it was rendered at. Four screens wrote this line themselves, each importing `date-fns` to do it,
 * which is four places the stamp granularity or the extension can drift apart.</p>
 */
export const timestampedFileName =
  (prefix: string): (() => string) =>
  () =>
    `${prefix}-${format(new Date(), 'yyyy-MM-dd_HH-mm')}.xlsx`;

/**
 * Downloads what the screen currently shows.
 *
 * <p>Owns the in-flight lock, the row-count refusal and the save-to-disk — the three things every
 * caller got subtly wrong when each screen wrote its own: a second click firing a second request, a
 * 40,000-row export served as a truncated file with no word about it, and an object URL revoked on
 * the same tick as the click.</p>
 *
 * <p>It is a button and nothing else: fetching the blob is the caller's, because only the caller
 * knows which filters are in play.</p>
 */
@Component({
  selector: 'app-export-button',
  imports: [ButtonDirective],
  templateUrl: './export-button.html',
})
export class ExportButton {
  private readonly destroyRef = inject(DestroyRef);
  private readonly toast = inject(ToastHelper);
  private readonly fileDownload = inject(FileDownloadHelper);

  protected readonly isMobile = inject(NavigationStore).isMobile;
  protected readonly t = injectT();
  protected readonly exporting = signal(false);

  readonly exportFn = input.required<() => Observable<Blob>>();

  /** For a screen whose export needs a choice the reader has not made yet. */
  readonly disabled = input(false, { transform: booleanAttribute });

  /**
   * Accepts a factory so callers can stamp a fresh timestamp at click time — a plain string (or a
   * `computed`) freezes the value at first render.
   */
  readonly fileName = input.required<string | (() => string)>();

  /**
   * How many rows the export would carry, when the screen knows. Left undefined the button does not
   * refuse — a screen that cannot count its rows must not guess, and the server caps the file
   * anyway; what it cannot do is tell the reader the file is short.
   */
  readonly rowCount = input<number | undefined>(undefined);

  /**
   * How the button is dressed, which is a question about where it sits and not about what it does.
   *
   * <p>`icon` — the default — is the borderless rounded glyph an icon strip is made of: the filter
   * panel's header, a dialog's totals row. `button` is the outlined pill a page header's action row is
   * made of, and it keeps its word at every width, because the row it stands in has the space and a
   * lone glyph beside a labelled sibling is the inconsistency this input exists to end.</p>
   */
  readonly variant = input<'icon' | 'button'>('icon');

  /** Matches the server-side export cap. Past this the file is truncated, so it is refused instead. */
  private static readonly RowLimit = 10_000;

  protected onClick(e: MouseEvent): void {
    e.stopPropagation();
    if (this.exporting()) return;

    const count = this.rowCount();
    if (count !== undefined && count > ExportButton.RowLimit) {
      this.toast.warn(this.t('export.limitExceeded', { limit: '10.000' }));
      return;
    }

    this.exporting.set(true);
    // Twice: the signal getter hands back the function, the second call runs it.
    this.exportFn()()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (blob) => {
          const name = this.fileName();
          this.fileDownload.saveAs(blob, typeof name === 'function' ? name() : name);
          this.exporting.set(false);
        },
        error: () => this.exporting.set(false),
      });
  }
}
