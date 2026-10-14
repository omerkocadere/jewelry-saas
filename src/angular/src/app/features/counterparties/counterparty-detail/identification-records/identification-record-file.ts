import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { IdentificationService } from '@core/api/identification/identification.service';
import type { VerificationFile } from '@core/api/models';
import { injectT } from '@core/i18n';
import { suppressErrors } from '@core/interceptors';
import { FileDownloadHelper, runBusy } from '@core/ui';
import { valueOr } from '@core/utils/resource-value';
import { LoadError } from '@shared/ui';
import { ButtonDirective } from 'primeng/button';
import { Skeleton } from 'primeng/skeleton';
import { lastValueFrom } from 'rxjs';

/** What a kept type is called on disk — the server names its own download the same way. */
const EXTENSIONS: Record<string, string> = {
  'image/jpeg': 'jpg',
  'image/png': 'png',
  'application/pdf': 'pdf',
};

/** The part of the file name that says which of the record's files this is. */
const NAMES: Record<VerificationFile, string> = {
  Evidence: 'form',
  DocumentFront: 'on-yuz',
  DocumentBack: 'arka-yuz',
};

/**
 * One file an identification kept — the signature or the signed form's photo, or a photo of the ID document's front or
 * back — shown and handed over. A picture is the downloaded file behind an object URL (the endpoint answers with bytes,
 * behind a session — an `<img>` could not ask it), let go of when the file goes away: the dialog closing, or the screen's
 * end. A PDF has no picture to draw: it is only the button, and is fetched when it is pressed.
 */
@Component({
  selector: 'app-identification-record-file',
  imports: [ButtonDirective, LoadError, Skeleton],
  template: `
    <div class="flex flex-col gap-2">
      @if (isImage()) {
        @if (url(); as src) {
          <img [src]="src" [alt]="alt()" class="rounded-border border-surface w-full border" />
        } @else if (failed()) {
          <app-load-error [message]="t('identification.loadError')" (retry)="reload()" />
        } @else {
          <p-skeleton height="12rem" />
        }
      }
      <button
        pButton
        type="button"
        severity="secondary"
        [disabled]="downloading() || (isImage() && !url())"
        (click)="download()"
      >
        <i class="pi" [class]="icon()" aria-hidden="true"></i>
        {{ t(label()) }}
      </button>
    </div>
  `,
})
export class IdentificationRecordFile {
  private readonly api = inject(IdentificationService);
  private readonly fileDownload = inject(FileDownloadHelper);
  protected readonly t = injectT();

  readonly verificationId = input.required<number>();
  readonly file = input.required<VerificationFile>();
  readonly contentType = input.required<string>();

  /** What the picture is, for a screen reader. */
  readonly alt = input.required<string>();

  protected readonly isImage = computed(() => this.contentType().startsWith('image/'));

  // Toast suppressed: the file says its own failure, with its retry.
  private readonly resource = rxResource({
    params: () => (this.isImage() ? { id: this.verificationId(), file: this.file() } : undefined),
    stream: ({ params }) =>
      this.api.downloadVerificationFile(params.id, params.file, suppressErrors()),
  });

  // `valueOr`, not `value()`: reading an errored resource throws, and the template binds these.
  private readonly blob = valueOr(this.resource, undefined);
  protected readonly failed = computed(() => this.resource.status() === 'error');

  /** The picture's object URL: made when the bytes arrive, let go of when they go. */
  protected readonly url = signal<string | null>(null);

  protected readonly downloading = signal(false);

  protected readonly label = computed(() =>
    this.isImage() || this.file() !== 'Evidence'
      ? 'identification.record.download'
      : 'identification.record.downloadPdf',
  );

  protected readonly icon = computed(() =>
    this.downloading() ? 'pi-spin pi-spinner' : this.isImage() ? 'pi-download' : 'pi-file-pdf',
  );

  constructor() {
    effect((onCleanup) => {
      const blob = this.blob();
      if (!blob) {
        this.url.set(null);
        return;
      }

      const url = URL.createObjectURL(blob);
      this.url.set(url);
      onCleanup(() => URL.revokeObjectURL(url));
    });
  }

  protected reload(): void {
    this.resource.reload();
  }

  /** The file as it was kept, for whoever has to be handed it: the picture's own bytes, or — a PDF — fetched now. */
  protected async download(): Promise<void> {
    if (this.downloading()) return;

    const id = this.verificationId();
    const file = this.file();
    await runBusy(this.downloading, async () => {
      const blob =
        this.blob() ?? (await lastValueFrom(this.api.downloadVerificationFile(id, file)));
      this.fileDownload.saveAs(
        blob,
        `kimlik-${id}-${NAMES[file]}.${EXTENSIONS[this.contentType()]}`,
      );
    });
  }
}
