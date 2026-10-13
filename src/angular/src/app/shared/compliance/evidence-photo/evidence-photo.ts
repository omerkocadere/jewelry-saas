import { DOCUMENT } from '@angular/common';
import { Component, inject, model, signal } from '@angular/core';
import { injectT } from '@core/i18n';
import { ButtonDirective } from 'primeng/button';

/** A photo of the signed form, or a scanned PDF of it, as base64 without the data-URL prefix. */
export interface Evidence {
  readonly data: string;
  readonly contentType: string;
}

/** The long side of a scaled photo, in pixels. */
const MAX_SIDE = 2000;

/** What the server takes (`IdentificationOptions.MaxEvidenceBytes`). A scaled photo is far below it; a PDF is passed as it is. */
const MAX_BYTES = 5_000_000;

/**
 * Takes the signed form's photo with the phone's camera, or a file — a scanned PDF as well. A photo is scaled down to
 * 2000 px on its long side as a JPEG: a phone photo is several megabytes, and the form stays legible at this size. A PDF
 * is passed as it is, up to 5 MB.
 */
@Component({
  selector: 'app-evidence-photo',
  imports: [ButtonDirective],
  template: `
    <div class="flex flex-col gap-2">
      <input
        #file
        type="file"
        accept="image/*,application/pdf"
        capture="environment"
        class="hidden"
        (change)="pick(file)"
      />
      <button pButton type="button" severity="secondary" (click)="file.click()">
        <i class="pi pi-camera" aria-hidden="true"></i>
        {{ t(value() ? 'identification.evidence.retake' : 'identification.evidence.take') }}
      </button>
      @if (value(); as taken) {
        @if (taken.contentType === 'application/pdf') {
          <span class="text-sm"
            ><i class="pi pi-file-pdf" aria-hidden="true"></i>
            {{ t('identification.evidence.pdf') }}</span
          >
        } @else {
          <img
            [src]="'data:' + taken.contentType + ';base64,' + taken.data"
            class="rounded-border border-surface max-h-48 w-auto self-start border"
            alt=""
          />
        }
      }
      @if (error(); as key) {
        <small class="text-accent-error">{{ t(key) }}</small>
      }
    </div>
  `,
})
export class EvidencePhoto {
  private readonly document = inject(DOCUMENT);
  protected readonly t = injectT();

  readonly value = model<Evidence | null>(null);
  protected readonly error = signal<string | null>(null);

  protected async pick(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    // Cleared so the same file can be taken again — a retake of the identical frame fires no `change` otherwise.
    input.value = '';
    if (!file) return;

    this.error.set(null);
    try {
      this.value.set(
        file.type === 'application/pdf' ? await asIs(file) : await scaled(this.document, file),
      );
    } catch {
      this.error.set('identification.evidence.unreadable');
    }
  }
}

async function asIs(file: File): Promise<Evidence> {
  if (file.size > MAX_BYTES) throw new Error('too large');

  return { data: await base64Of(file), contentType: 'application/pdf' };
}

async function scaled(doc: Document, file: File): Promise<Evidence> {
  const bitmap = await createImageBitmap(file);
  const ratio = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));

  const canvas = doc.createElement('canvas');
  canvas.width = Math.round(bitmap.width * ratio);
  canvas.height = Math.round(bitmap.height * ratio);

  try {
    const context = canvas.getContext('2d');
    if (!context) throw new Error('no canvas');
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  } finally {
    // A 12 MP bitmap is held until it is closed, not until the next collection.
    bitmap.close();
  }

  const blob = await new Promise<Blob>((resolve, reject) =>
    canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('encode'))), 'image/jpeg', 0.85),
  );

  return { data: await base64Of(blob), contentType: 'image/jpeg' };
}

function base64Of(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1] ?? '');
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}
